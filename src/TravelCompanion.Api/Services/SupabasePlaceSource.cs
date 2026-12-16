using Npgsql;

namespace TravelCompanion.Api.Services;

public sealed class PlaceDataSource(IConfiguration configuration) : IAsyncDisposable
{
    private readonly Lazy<NpgsqlDataSource> pool = new(() =>
    {
        var connection = configuration.GetConnectionString("YukuPlaces");
        if (string.IsNullOrWhiteSpace(connection)) throw new PlaceSourceUnavailableException();
        var options = new NpgsqlConnectionStringBuilder(connection)
        {
            ApplicationName = "TravelCompanion.Places", Timeout = 5, CommandTimeout = 8,
            MaxPoolSize = 10, IncludeErrorDetail = false, PersistSecurityInfo = false
        };
        if (options.Host is not ("localhost" or "127.0.0.1" or "::1")
            && options.SslMode is not (SslMode.VerifyCA or SslMode.VerifyFull))
            options.SslMode = SslMode.Require;
        return NpgsqlDataSource.Create(options.ConnectionString);
    });

    internal NpgsqlDataSource Pool => pool.Value;
    public ValueTask DisposeAsync() => pool.IsValueCreated ? pool.Value.DisposeAsync() : ValueTask.CompletedTask;
}

// One snapshot per request. A new request observes the current committed selection.
public sealed class SupabasePlaceSource(PlaceDataSource dataSource, ILogger<SupabasePlaceSource> logger) : IPlaceSource
{
    private readonly Lock gate = new();
    private Task<PlaceSelection>? current;
    public Task<PlaceSelection> ReadAsync(CancellationToken cancellationToken)
    {
        lock (gate) return current ??= LoadAsync(cancellationToken);
    }

    // Non-published IDs suppress external autocomplete. Never fetch their names or editorial content.
    private const string Sql = """
        SELECT place_id, en_app IS TRUE, free IS TRUE,
               CASE WHEN en_app THEN nombre END,
               CASE WHEN en_app THEN ciudad END,
               CASE WHEN en_app THEN tipo END,
               CASE WHEN en_app THEN tipo_en END,
               CASE WHEN en_app THEN kind END,
               CASE WHEN en_app THEN lat::double precision END,
               CASE WHEN en_app THEN lng::double precision END,
               CASE WHEN en_app THEN comentario END,
               CASE WHEN en_app THEN comentario_en END,
               CASE WHEN en_app THEN extra END,
               CASE WHEN en_app THEN extra_en END,
               CASE WHEN en_app THEN reserva END,
               CASE WHEN en_app THEN reserva_en END,
               CASE WHEN en_app THEN precio::text END,
               CASE WHEN en_app THEN tabelog::double precision END,
               CASE WHEN en_app THEN confianza::int END,
               CASE WHEN en_app THEN grupo END
          FROM public.yj_lugares
         WHERE place_id IS NOT NULL AND btrim(place_id) <> ''
         ORDER BY place_id
        """;

    private async Task<PlaceSelection> LoadAsync(CancellationToken ct)
    {
        try
        {
            await using var connection = await dataSource.Pool.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction))
                await readOnly.ExecuteNonQueryAsync(ct);
            await using var command = new NpgsqlCommand(Sql, connection, transaction);
            var items = new List<YukuCatalogItem>();
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    var id = reader.GetString(0);
                    if (!reader.GetBoolean(1) || id.Length is < 1 or > 160 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')
                        || Map(reader, id) is not { } item)
                    {
                        excluded.Add(id);
                        continue;
                    }
                    items.Add(item);
                }
            }
            await transaction.CommitAsync(ct);
            return new PlaceSelection(items, excluded);
        }
        catch (Exception ex) when (ex is NpgsqlException or TimeoutException or InvalidCastException
            or ArgumentException or InvalidOperationException or FormatException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Place catalog unavailable ({FailureType}).", ex.GetType().Name);
            throw new PlaceSourceUnavailableException();
        }
    }

    private static YukuCatalogItem? Map(NpgsqlDataReader row, string id)
    {
        string? Read(int index) => !row.IsDBNull(index) && row.GetString(index).Trim() is { Length: > 0 } value ? value : null;
        string? Note(int comment, int extra) => string.Join(" ", new[] { Read(comment), Read(extra) }
            .Where(s => s is not null)) is { Length: > 0 } note ? note : null;
        if (Read(3) is not { Length: <= 160 } name || row.IsDBNull(8) || row.IsDBNull(9)) return null;
        var latitude = row.GetDouble(8);
        var longitude = row.GetDouble(9);
        if (!(latitude is >= 20 and <= 46 && longitude is >= 122 and <= 154)) return null;
        var city = Read(4)?.Split('(')[0].Trim();
        city = city?.StartsWith("Kanazawa, Ishikawa", StringComparison.OrdinalIgnoreCase) == true
            ? "Kanazawa" : city?.Split(',').Last().Trim();
        if (string.IsNullOrEmpty(city))
            city = Read(19) switch { "Kyushu" => "Fukuoka", "Hokuriku" => "Kanazawa", "THT" => "Tokyo",
                "Resto" => null, var group => group };
        if (string.IsNullOrWhiteSpace(city) || city.Length > 80 || !city.Any(char.IsLetterOrDigit)) return null;
        city = city.ToLowerInvariant() switch { "tokio" or "tokyo" => "Tokyo", "kioto" or "kyoto" => "Kyoto",
            "osaka" => "Osaka", _ => city };
        var type = Read(5) ?? "Otro";
        var kind = Kind(Read(7), type);
        var reservation = Read(14);
        var needsBooking = reservation?.StartsWith("reserva", StringComparison.OrdinalIgnoreCase) == true
            || reservation?.StartsWith("solo reserva", StringComparison.OrdinalIgnoreCase) == true;
        return new YukuCatalogItem(id, name, city, kind, (decimal)latitude, (decimal)longitude,
            [kind, type.ToLowerInvariant()], type, Read(6), Note(10, 12), Note(11, 13),
            reservation, Read(15), Read(16), needsBooking,
            !row.IsDBNull(17) && row.GetDouble(17) is >= 0 and <= 5 ? row.GetDouble(17) : null,
            !row.IsDBNull(18) && row.GetInt32(18) is >= 1 and <= 5 ? row.GetInt32(18) : null,
            Free: row.GetBoolean(2));
    }

    private static string Kind(string? raw, string type)
    {
        var text = type.ToLowerInvariant();
        if (new[] { "hotel", "ryokan", "hostel", "alojamiento" }.Any(text.StartsWith)) return "hotel";
        if (text == "barrio") return "place";
        if (raw?.Trim().ToLowerInvariant() is "restaurant" or "cafe" or "market" or "bar" or "shop" or "place" or "hotel")
            return raw.Trim().ToLowerInvariant();
        if (text.Contains("mercado")) return "market";
        if (text.Contains("caf") || text.Contains("coffee")) return "cafe";
        if (text.Contains("bar") || text.Contains("izakaya")) return "bar";
        return YukuJapanRecommendationImportService.InferCategory(type) switch
        {
            "Nature" or "Culture" => "place", "Shopping" => "shop", _ => "restaurant"
        };
    }
}
