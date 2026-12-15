using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TravelCompanion.Api.Services;

public sealed record YukuExport(string SourceKey, DateTimeOffset UpdatedAtUtc, YukuPlan Plan, bool HasAlternativeHotels);
public sealed record YukuPlan(string Title, YukuDay[] Days);
public sealed record YukuDay(int Number, DateOnly Date, string City, string Introduction, string Hotel,
    decimal? Latitude, decimal? Longitude, TimeOnly? CheckIn, TimeOnly? CheckOut, bool Departure, YukuVisit[] Visits);
public sealed record YukuVisit(string Key, string Period, string Name, string? PlaceId, string? MapsUrl,
    decimal? Latitude, decimal? Longitude, TimeOnly[] Times, int? Pax, string Code)
{
    public bool Booked => Times.Length > 0;
    public string Windows => string.Join(" / ", Times.Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture)));
}

// Deliberate allowlist. PIN, operator notes, group names and draft stories never enter the plan.
public static class YukuTripJson
{
    public const int MaxBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        MaxDepth = 32
    };

    private sealed record Export(string? Slug, string? Title, string? UpdatedAt, Day?[]? Days, PreTrip? PreTrip);
    private sealed record PreTrip(Story?[]? Days);
    private sealed record Story(string? DayId, bool Confirmed, string? Body);
    private sealed record Day(string? Id, int DayNumber, DateOnly Date, string? City, string? CityEs, string? Mode,
        string? Hotel, decimal? HotelLat, decimal? HotelLng, string? HotelCheckIn, string? HotelCheckOut,
        JsonElement[]? AltHotels, JsonElement[]? Fixed, Moment?[]? Moments);
    private sealed record Moment(string? Key, Slot? Food, Slot? Places);
    private sealed record Slot(Selection?[]? Selections, Place?[]? SelectedSnapshot);
    private sealed record Selection(string? Id, string? OccurrenceId, Booking? Reservation);
    private sealed record Booking(string? Mode, bool? Confirmed, string? Time, int? Pax, string? Code);
    private sealed record Place(string? Id, string? Name, string? GooglePlaceId, string? MapsUrl, decimal? Lat, decimal? Lng);

    public static YukuExport Parse(ReadOnlySpan<byte> bytes, bool includeCodes = false)
    {
        if (bytes.Length is 0 or > MaxBytes)
            throw new ValidationException("Seleccioná un JSON de hasta 2 MB.");
        Export? source;
        try
        {
            if (bytes.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[Encoding.UTF8.Preamble.Length..];
            source = JsonSerializer.Deserialize<Export>(bytes, Options);
        }
        catch (JsonException)
        {
            throw new ValidationException("JSON de Yuku inválido. Revisá las fechas, los tipos de datos y los campos repetidos.");
        }

        if (source?.Days is not { Length: > 0 and <= 366 } days ||
            source.Slug is not { Length: > 0 and <= 140 } slug || !Regex.IsMatch(slug, @"\A[a-z0-9][a-z0-9_-]*\z") ||
            source.UpdatedAt is not { Length: <= 40 } stamp || !Regex.IsMatch(stamp, @"(Z|[+-]\d\d:\d\d)\z") ||
            !DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var updated))
            throw new ValidationException("Se necesitan slug, updatedAt con zona horaria y los días del viaje completo.");
        // PostgreSQL timestamps have microsecond precision.
        updated = updated.AddTicks(-(updated.Ticks % 10));

        var stories = new Dictionary<string, string>();
        foreach (var story in source.PreTrip?.Days ?? [])
            if (story is { Confirmed: true } && !stories.TryAdd(Field(story.DayId, 160), Optional(story.Body, 2000) ?? ""))
                throw new ValidationException("Hay más de una introducción confirmada para el mismo día.");

        var result = new List<YukuDay>();
        var ids = new HashSet<string>();
        var visits = new HashSet<string>();
        var hasAlternatives = false;
        foreach (var day in days.OrderBy(d => d?.DayNumber))
        {
            if (day is null || day.DayNumber != result.Count + 1 || day.Date.Year is < 1900 or >= 9999 ||
                (result.Count > 0 && day.Date.DayNumber != result[^1].Date.DayNumber + 1) || !ids.Add(Field(day.Id, 160)))
                throw new ValidationException("Los días deben tener ID único, números desde 1 y fechas consecutivas.");
            if (day.Fixed is { Length: > 0 })
                throw new ValidationException($"Día {day.DayNumber}. Hay actividades fijas que esta versión no puede interpretar.");
            if (day.Moments is not { Length: 4 } moments)
                throw new ValidationException($"Día {day.DayNumber}. Faltan franjas del itinerario.");
            var items = new List<YukuVisit>();
            foreach (var period in TripPlanPeriods.All)
            {
                var key = period.Key == "night" ? "evening" : period.Key;
                var moment = moments.FirstOrDefault(m => m?.Key == key)
                    ?? throw new ValidationException($"Día {day.DayNumber}. Falta la franja {period.Label}.");
                ReadSlot(moment.Places, "places");
                ReadSlot(moment.Food, "food");

                void ReadSlot(Slot? slot, string type)
                {
                    if (slot?.Selections is null || slot.SelectedSnapshot is null)
                        throw new ValidationException($"Día {day.DayNumber}. La sección {period.Label} está incompleta.");
                    var places = new Dictionary<string, Place>();
                    foreach (var place in slot.SelectedSnapshot)
                        if (place is null || !places.TryAdd(Field(place.Id, 256), place))
                            throw new ValidationException($"Día {day.DayNumber}. Hay lugares sin identificar o repetidos.");
                    foreach (var selected in slot.Selections)
                    {
                        if (selected is null || !places.TryGetValue(Field(selected.Id, 256), out var place))
                            throw new ValidationException($"Día {day.DayNumber}. Falta la ficha de un lugar seleccionado.");
                        // A time change must never change identity. Future Yuku exports can carry occurrenceId.
                        var identity = selected.OccurrenceId is not null
                            ? "occ:" + Hash(Field(selected.OccurrenceId, 256))
                            : $"place:{Hash(place.Id!)}:{Hash($"{day.Id}\n{key}\n{type}")}";
                        if (!visits.Add(identity))
                            throw new ValidationException($"Día {day.DayNumber}. Dos visitas tienen la misma identidad.");
                        var (lat, lng) = Coordinates(place.Lat, place.Lng);
                        var booking = selected.Reservation;
                        var booked = booking is { Mode: "booked", Confirmed: true };
                        if (booking is not null && !booked && booking.Mode != "none")
                            throw new ValidationException($"Día {day.DayNumber}. Revisá el estado de una reserva sin confirmar.");
                        var times = booked ? ReadTimes(booking!.Time) : [];
                        if (booked && booking!.Pax is <= 0)
                            throw new ValidationException($"Día {day.DayNumber}. Cantidad de personas inválida.");
                        items.Add(new(identity, period.Key, Field(place.Name, 160), Optional(place.GooglePlaceId, 160),
                            MapsUrl(place.MapsUrl), lat, lng, times, booked ? booking!.Pax : null,
                            booked && includeCodes ? Optional(booking!.Code, 80) ?? "" : ""));
                    }
                }
            }

            hasAlternatives |= day.AltHotels is { Length: > 0 };
            var (latitude, longitude) = Coordinates(day.HotelLat, day.HotelLng);
            result.Add(new(day.DayNumber, day.Date, Optional(day.CityEs, 120) ?? Field(day.City, 120),
                stories.GetValueOrDefault(day.Id!, ""), Optional(day.Hotel, 160) ?? "", latitude, longitude,
                Time(day.HotelCheckIn), Time(day.HotelCheckOut), day.Mode == "depart", items.ToArray()));
        }
        if (visits.Count == 0) throw new ValidationException("El viaje no contiene selecciones. Revisá la exportación.");
        return new(slug, updated, new(Field(source.Title, 140), result.ToArray()), hasAlternatives);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Field(string? value, int length) =>
        Optional(value, length) ?? throw new ValidationException("Falta un identificador, nombre o ciudad del viaje.");

    private static string? Optional(string? value, int length)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > length || value.Contains('\0'))
            throw new ValidationException($"El archivo tiene un campo de texto inválido o de más de {length} caracteres.");
        return value.Trim();
    }

    private static (decimal?, decimal?) Coordinates(decimal? lat, decimal? lng)
    {
        if (lat.HasValue != lng.HasValue || lat is < -90 or > 90 || lng is < -180 or > 180)
            throw new ValidationException("Revisá las coordenadas del lugar o del hotel.");
        return lat.HasValue ? (decimal.Round(lat.Value, 6), decimal.Round(lng!.Value, 6)) : (null, null);
    }

    private static string? MapsUrl(string? value)
    {
        if (Optional(value, 512) is not { } link) return null;
        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.UserInfo.Length > 0 || !uri.IsDefaultPort ||
            !(uri.Host is "maps.app.goo.gl" or "maps.google.com" ||
              uri.Host is "www.google.com" or "google.com" && uri.AbsolutePath.StartsWith("/maps", StringComparison.Ordinal)))
            throw new ValidationException("Se encontró un enlace que no pertenece a Google Maps.");
        return link;
    }

    private static TimeOnly? Time(string? value) => string.IsNullOrWhiteSpace(value) ? null :
        TimeOnly.TryParseExact(value.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time : throw new ValidationException("Revisá los horarios. Usá el formato HH:mm.");

    private static TimeOnly[] ReadTimes(string? value) => Field(value, 160)
        .Split(["/", " y "], StringSplitOptions.TrimEntries)
        .Select(t => Time(t) ?? throw new ValidationException("Una reserva confirmada necesita horario."))
        .ToArray();
}
