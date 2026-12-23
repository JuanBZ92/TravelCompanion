using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

public sealed record RouteWaypoint(string? PlaceId, decimal? Latitude, decimal? Longitude)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(PlaceId)
        || Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
    public object ToGoogle() => !string.IsNullOrWhiteSpace(PlaceId) ? new { placeId = PlaceId } :
        (object)new { location = new { latLng = new { latitude = Latitude, longitude = Longitude } } };
}

public sealed record RouteEstimate(int Minutes, DateTimeOffset? LeaveAt,
    IReadOnlyList<ItineraryRoutePointDto>? Geometry = null);

public interface IGoogleRoutesService
{
    Task<RouteEstimate?> EstimateAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset arrival, CancellationToken cancellationToken);
    Task<RouteEstimate?> EstimateWithGeometryAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset? arrival, CancellationToken cancellationToken);
}

public sealed class GoogleRoutesService(IHttpClientFactory clients, IOptions<GoogleRoutesOptions> options,
    IOptions<GooglePlacesOptions> placesOptions,
    ILogger<GoogleRoutesService> logger) : IGoogleRoutesService
{
    private readonly SemaphoreSlim _gate = new(3);
    private readonly ConcurrentDictionary<string, Lazy<Task<RouteEstimate?>>> _pending = new();

    public Task<RouteEstimate?> EstimateAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset arrival, CancellationToken cancellationToken) =>
        EstimateCoreAsync(origin, destination, mode, arrival, false, cancellationToken);

    public Task<RouteEstimate?> EstimateWithGeometryAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset? arrival, CancellationToken cancellationToken) =>
        EstimateCoreAsync(origin, destination, mode, arrival, true, cancellationToken);

    private async Task<RouteEstimate?> EstimateCoreAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset? arrival, bool includeGeometry, CancellationToken cancellationToken)
    {
        var apiKey = ApiKey();
        if (!options.Value.Enabled || string.IsNullOrWhiteSpace(apiKey) || !origin.IsValid || !destination.IsValid) return null;
        cancellationToken.ThrowIfCancellationRequested();
        var key = JsonSerializer.Serialize(new { origin, destination, mode, arrival, includeGeometry });
        var work = _pending.GetOrAdd(key, _ => new(() => ComputeAsync(origin, destination, mode, arrival, includeGeometry)));
        var task = work.Value;
        // The shared computation owns its timeout, even if every caller stops waiting.
        _ = task.ContinueWith(completed =>
        {
            _ = completed.Exception;
            _pending.TryRemove(new KeyValuePair<string, Lazy<Task<RouteEstimate?>>>(key, work));
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return await task.WaitAsync(cancellationToken);
    }

    private async Task<RouteEstimate?> ComputeAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset? arrival, bool includeGeometry)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var entered = false;
        try
        {
            await _gate.WaitAsync(timeout.Token);
            entered = true;
            return await QueryAsync(origin, destination, mode, arrival, includeGeometry, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or FormatException or InvalidOperationException or KeyNotFoundException or ArgumentOutOfRangeException or IOException)
        {
            logger.LogWarning("Route estimate unavailable ({ErrorType}).", ex.GetType().Name);
            return null;
        }
        finally { if (entered) _gate.Release(); }
    }

    private async Task<RouteEstimate?> QueryAsync(RouteWaypoint origin, RouteWaypoint destination, string mode,
        DateTimeOffset? arrival, bool includeGeometry, CancellationToken ct)
    {
        var body = new Dictionary<string, object>
        {
            ["origin"] = origin.ToGoogle(), ["destination"] = destination.ToGoogle(), ["travelMode"] = mode
        };
        if (mode == "TRANSIT" && arrival.HasValue) body["arrivalTime"] = arrival.Value.ToUniversalTime().ToString("O");
        if (mode == "DRIVE")
        {
            body["routingPreference"] = "TRAFFIC_AWARE";
            if (arrival.HasValue)
                body["departureTime"] = (arrival > DateTimeOffset.UtcNow ? arrival.Value : DateTimeOffset.UtcNow).ToUniversalTime().ToString("O");
        }
        var fields = "routes.duration";
        if (mode == "TRANSIT" && arrival.HasValue)
            fields += ",routes.legs.steps.staticDuration,routes.legs.steps.transitDetails.stopDetails.departureTime";
        if (includeGeometry)
        {
            fields += ",routes.polyline.encodedPolyline";
            body["polylineEncoding"] = "ENCODED_POLYLINE";
            body["polylineQuality"] = "HIGH_QUALITY";
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://routes.googleapis.com/directions/v2:computeRoutes");
        request.Headers.Add("X-Goog-Api-Key", ApiKey());
        request.Headers.Add("X-Goog-FieldMask", fields);
        request.Content = JsonContent.Create(body);
        using var response = await clients.CreateClient("GoogleRoutes").SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Google Routes returned {StatusCode}.", (int)response.StatusCode);
            return null;
        }
        await response.Content.LoadIntoBufferAsync(1024 * 1024, ct);
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        if (!json.RootElement.TryGetProperty("routes", out var routes) || routes.GetArrayLength() == 0) return null;
        var route = routes[0];
        var seconds = Seconds(route.GetProperty("duration").GetString());
        if (seconds <= 0) return null;
        var minutes = (int)Math.Ceiling(seconds / 60);
        var geometry = includeGeometry ? DecodeGeometry(route.GetProperty("polyline").GetProperty("encodedPolyline").GetString()) : null;
        if (includeGeometry && geometry is null) return null;
        var leave = arrival?.AddSeconds(-seconds);
        // The first transit departure minus access walking is the actual time to leave the origin.
        if (mode == "TRANSIT" && arrival.HasValue && route.TryGetProperty("legs", out var legs))
        {
            double accessSeconds = 0;
            foreach (var leg in legs.EnumerateArray())
            {
                if (!leg.TryGetProperty("steps", out var steps)) continue;
                foreach (var step in steps.EnumerateArray())
                {
                    if (step.TryGetProperty("transitDetails", out var transit))
                    {
                        var departure = transit.GetProperty("stopDetails").GetProperty("departureTime").GetDateTimeOffset();
                        return new(minutes, departure.AddSeconds(-accessSeconds), geometry);
                    }
                    if (step.TryGetProperty("staticDuration", out var duration)) accessSeconds += Seconds(duration.GetString());
                }
            }
        }
        return new(minutes, leave, geometry);
    }

    private static double Seconds(string? value)
    {
        if (value is not { Length: > 1 } || value[^1] != 's'
            || !double.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
            || !double.IsFinite(seconds) || seconds is < 0 or > int.MaxValue) throw new FormatException();
        return seconds;
    }

    // Google encoded polyline uses signed coordinate deltas in units of 1e-5 degrees.
    // Never return a partial path: an invalid segment would change proximity rankings.
    private static IReadOnlyList<ItineraryRoutePointDto>? DecodeGeometry(string? encoded)
    {
        const int maxPoints = 16_384;
        if (encoded is null || encoded.Length > maxPoints * 12) return null;
        var points = new List<ItineraryRoutePointDto>();
        int index = 0, latitude = 0, longitude = 0;
        while (index < encoded.Length)
        {
            latitude += ReadDelta(encoded, ref index);
            longitude += ReadDelta(encoded, ref index);
            if (latitude is < -9_000_000 or > 9_000_000 || longitude is < -18_000_000 or > 18_000_000
                || points.Count >= maxPoints) return null;
            var point = new ItineraryRoutePointDto(latitude / 100_000d, longitude / 100_000d);
            if (points.Count == 0 || points[^1] != point) points.Add(point);
        }
        return points.Count >= 2 ? points : null;
    }

    private static int ReadDelta(string encoded, ref int index)
    {
        var value = 0;
        // Even a full 360-degree longitude change fits in six 5-bit groups.
        for (var shift = 0; shift < 30 && index < encoded.Length; shift += 5)
        {
            var group = encoded[index++] - 63;
            if (group is < 0 or > 63) throw new FormatException();
            value |= (group & 31) << shift;
            if (group < 32) return (value >> 1) ^ -(value & 1);
        }
        throw new FormatException();
    }
    private string ApiKey() => string.IsNullOrWhiteSpace(options.Value.ApiKey) ? placesOptions.Value.ApiKey : options.Value.ApiKey;
}
