using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal sealed class HotelProviderUnavailableException : Exception { }

public interface IGooglePlacesService
{
    Task<IReadOnlyList<RecommendationDto>> SearchAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteAsync(PlaceAutocompleteRequest request, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([]);
    Task<RecommendationDto?> DetailsAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken cancellationToken) => Task.FromResult<RecommendationDto?>(null);
}

public sealed class GooglePlacesService(
    IHttpClientFactory httpClientFactory,
    IOptions<GooglePlacesOptions> options,
    ILogger<GooglePlacesService> logger) : IGooglePlacesService
{
    private const double JapanSouthLatitude = 20.0;
    private const double JapanWestLongitude = 122.0;
    private const double JapanNorthLatitude = 46.5;
    private const double JapanEastLongitude = 154.5;
    private long _backoffUntilUtcTicks;
    private readonly Dictionary<string, PendingRequest<IReadOnlyList<RecommendationDto>>> _pendingSearches = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingRequest<IReadOnlyList<PlaceSuggestionDto>>> _pendingAutocomplete = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PendingRequest<RecommendationDto?>> _pendingDetails = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteAsync(PlaceAutocompleteRequest request, CancellationToken cancellationToken)
    {
        var key = $"{request.Mode}:{request.AllJapan}:{Language(request.Locale)}:{NormalizeSearchText(request.Query)}:{NormalizeSearchText(request.City ?? string.Empty)}:{request.SessionToken}";
        return await AwaitSharedAsync(_pendingAutocomplete, key, ct => AutocompleteCoreAsync(request, ct), cancellationToken);
    }

    private async Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteCoreAsync(PlaceAutocompleteRequest request, CancellationToken cancellationToken)
    {
        IReadOnlyList<PlaceSuggestionDto> Unavailable() => request.Mode == PlaceAutocompleteMode.Hotel || request.AllJapan
            ? throw new HotelProviderUnavailableException() : [];
        if (!options.Value.Enabled || string.IsNullOrWhiteSpace(options.Value.ApiKey) || IsBackedOff()) return Unavailable();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var message = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:autocomplete");
        message.Headers.Add("X-Goog-Api-Key", options.Value.ApiKey);
        message.Headers.Add("X-Goog-FieldMask", "suggestions.placePrediction.placeId,suggestions.placePrediction.structuredFormat");
        var requestPayload = new Dictionary<string, object?>
        {
            ["input"] = BuildAutocompleteInput(request.Query, request.AllJapan ? null : request.City),
            ["includedRegionCodes"] = new[] { "jp" },
            ["sessionToken"] = request.SessionToken,
            ["languageCode"] = Language(request.Locale)
        };
        if (request.Mode == PlaceAutocompleteMode.Hotel)
        {
            requestPayload["includedPrimaryTypes"] = new[] { "lodging" };
        }
        message.Content = JsonContent.Create(requestPayload);
        try
        {
            using var response = await httpClientFactory.CreateClient().SendAsync(message, timeout.Token);
            if (!response.IsSuccessStatusCode) { RegisterBackoff(response); logger.LogWarning("Places autocomplete returned {StatusCode}.", (int)response.StatusCode); return Unavailable(); }
            var payload = await response.Content.ReadFromJsonAsync<AutocompleteResponse>(cancellationToken: timeout.Token);
            if (payload is null) return Unavailable();
            return payload.Suggestions?.Where(s => !string.IsNullOrWhiteSpace(s.PlacePrediction?.PlaceId))
                .Take(5).Select(s => new PlaceSuggestionDto(s.PlacePrediction!.PlaceId,
                    s.PlacePrediction.StructuredFormat?.MainText?.Text
                        ?? (request.Mode == PlaceAutocompleteMode.Hotel ? "Hotel" : "Lugar"),
                    s.PlacePrediction.StructuredFormat?.SecondaryText?.Text ?? string.Empty)).ToList() ?? [];
        }
        catch (HttpRequestException) { logger.LogWarning("Places autocomplete unavailable."); return Unavailable(); }
        catch (System.Text.Json.JsonException) { logger.LogWarning("Invalid autocomplete response."); return Unavailable(); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { logger.LogWarning("Places autocomplete timed out."); return Unavailable(); }
    }

    public async Task<RecommendationDto?> DetailsAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken cancellationToken)
    {
        var key = $"{destinationId:N}:{request.ForActivity}:{Language(request.Locale)}:{request.PlaceId}:{request.SessionToken}";
        return await AwaitSharedAsync(_pendingDetails, key, ct => DetailsCoreAsync(destinationId, request, ct), cancellationToken);
    }

    private async Task<RecommendationDto?> DetailsCoreAsync(Guid destinationId, PlaceDetailsRequest request, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled || string.IsNullOrWhiteSpace(options.Value.ApiKey) || IsBackedOff()) return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var message = new HttpRequestMessage(HttpMethod.Get,
            $"https://places.googleapis.com/v1/places/{Uri.EscapeDataString(request.PlaceId)}?languageCode={Language(request.Locale)}"
            + (string.IsNullOrWhiteSpace(request.SessionToken) ? string.Empty : $"&sessionToken={Uri.EscapeDataString(request.SessionToken)}"));
        message.Headers.Add("X-Goog-Api-Key", options.Value.ApiKey);
        message.Headers.Add("X-Goog-FieldMask", "id,displayName,formattedAddress,addressComponents,location,primaryType");
        try
        {
            using var response = await httpClientFactory.CreateClient().SendAsync(message, timeout.Token);
            if (!response.IsSuccessStatusCode) { RegisterBackoff(response); logger.LogWarning("Places details returned {StatusCode}.", (int)response.StatusCode); return null; }
            var place = await response.Content.ReadFromJsonAsync<GooglePlace>(cancellationToken: timeout.Token);
            return place?.Location is null || !(request.ForActivity ? IsInJapan(place) : IsPlaceDetailsInJapan(place)) ? null : new RecommendationDto(Guid.Empty, destinationId,
                place.DisplayName?.Text ?? "Hotel", place.PrimaryType ?? "lodging", place.FormattedAddress ?? string.Empty,
                string.Empty, [], "medium", (decimal)place.Location.Latitude, (decimal)place.Location.Longitude,
                60, null, null, ContentAccessLevel.Free, [], null)
            {
                Provider = "Google", ProviderPlaceId = place.Id, Attribution = "Google Maps", IsPriceKnown = false,
                Locality = new[] { "locality", "sublocality_level_1", "administrative_area_level_2", "administrative_area_level_1" }
                    .Select(type => place.AddressComponents?.FirstOrDefault(c => c.Types?.Contains(type) == true)?.ShortText)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
            };
        }
        catch (HttpRequestException) { logger.LogWarning("Places details unavailable."); return null; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { logger.LogWarning("Places details timed out."); return null; }
    }

    private static string Language(string? locale) => (locale ?? System.Globalization.CultureInfo.CurrentUICulture.Name).StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "es";
    private static string BuildAutocompleteInput(string query, string? city)
    {
        var input = NormalizeSearchText(query);
        var normalizedCity = NormalizeSearchText(city ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(normalizedCity) && !ContainsSearchTerm(input, normalizedCity))
        {
            input = $"{input}, {normalizedCity}";
        }

        if (!ContainsSearchTerm(input, "Japan") && !ContainsSearchTerm(input, "Japon"))
        {
            input = $"{input}, Japan";
        }

        return input;
    }

    private static string NormalizeSearchText(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool ContainsSearchTerm(string input, string term) =>
        CultureInfo.InvariantCulture.CompareInfo.IndexOf(
            input,
            term,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private sealed record AutocompleteResponse(List<AutocompleteSuggestion>? Suggestions);
    private sealed record AutocompleteSuggestion(PlacePrediction? PlacePrediction);
    private sealed record PlacePrediction(string PlaceId, StructuredFormat? StructuredFormat);
    private sealed record StructuredFormat(GoogleDisplayName? MainText, GoogleDisplayName? SecondaryText);

    public async Task<IReadOnlyList<RecommendationDto>> SearchAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken cancellationToken)
    {
        var configuration = options.Value;
        if (!configuration.Enabled || string.IsNullOrWhiteSpace(configuration.ApiKey) || request.Query.Trim().Length < 3 || IsBackedOff())
        {
            return [];
        }

        var key = $"{destinationId:N}:{Language(null)}:{NormalizeSearchText(request.Query)}:{NormalizeSearchText(request.City ?? string.Empty)}";
        return await AwaitSharedAsync(_pendingSearches, key, ct => SearchCoreAsync(destinationId, request, ct), cancellationToken);
    }

    private async Task<IReadOnlyList<RecommendationDto>> SearchCoreAsync(Guid destinationId, PlaceSearchRequest request, CancellationToken cancellationToken)
    {
        var configuration = options.Value;

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://places.googleapis.com/v1/places:searchText");
            message.Headers.Add("X-Goog-Api-Key", configuration.ApiKey);
            message.Headers.Add("X-Goog-FieldMask", "places.id,places.displayName,places.formattedAddress,places.addressComponents,places.location,places.primaryType,places.rating");
            message.Content = JsonContent.Create(new
            {
                textQuery = BuildAutocompleteInput(request.Query, request.City),
                maxResultCount = Math.Clamp(configuration.MaxResults, 1, 20),
                locationRestriction = new
                {
                    rectangle = new
                    {
                        low = new { latitude = JapanSouthLatitude, longitude = JapanWestLongitude },
                        high = new { latitude = JapanNorthLatitude, longitude = JapanEastLongitude }
                    }
                }
            });
            using var response = await httpClientFactory.CreateClient().SendAsync(message, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                RegisterBackoff(response);
                logger.LogWarning("Google Places search returned {StatusCode}.", (int)response.StatusCode);
                return [];
            }

            var payload = await response.Content.ReadFromJsonAsync<GooglePlacesResponse>(cancellationToken: timeout.Token);
            return payload?.Places?.Where(place =>
                    place.Location is not null
                    && !string.IsNullOrWhiteSpace(place.Id)
                    && IsInJapan(place))
                .Select(place => new RecommendationDto(
                    Guid.Empty, destinationId, place.DisplayName?.Text ?? "Lugar", place.PrimaryType ?? "place",
                    place.FormattedAddress ?? string.Empty, string.Empty, [], "medium",
                    (decimal)place.Location!.Latitude, (decimal)place.Location.Longitude, 60, place.Rating,
                    null, ContentAccessLevel.Free, [], null)
                {
                    Provider = "Google",
                    ProviderPlaceId = place.Id,
                    Attribution = "Google Maps",
                    IsPriceKnown = false
                }).ToList() ?? [];
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Google Places search timed out.");
            return [];
        }
        catch (HttpRequestException)
        {
            logger.LogWarning("Google Places is temporarily unavailable.");
            return [];
        }
    }

    private bool IsBackedOff() => DateTimeOffset.UtcNow.UtcTicks < Interlocked.Read(ref _backoffUntilUtcTicks);

    private sealed class PendingRequest<T>
    {
        public readonly CancellationTokenSource Transport = new();
        public readonly Lazy<Task<T>> Work;
        public int Waiters;

        public PendingRequest(Func<CancellationToken, Task<T>> start) => Work = new(() => start(Transport.Token));
    }

    private static async Task<T> AwaitSharedAsync<T>(Dictionary<string, PendingRequest<T>> requests,
        string key, Func<CancellationToken, Task<T>> start, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PendingRequest<T> pending;
        lock (requests)
        {
            if (!requests.TryGetValue(key, out pending!) || pending.Work.IsValueCreated && pending.Work.Value.IsCompleted)
                requests[key] = pending = new(start);
            pending.Waiters++;
        }

        try
        {
            return await pending.Work.Value.WaitAsync(cancellationToken);
        }
        finally
        {
            bool last;
            lock (requests)
            {
                last = --pending.Waiters == 0;
                if (last && ReferenceEquals(requests.GetValueOrDefault(key), pending)) requests.Remove(key);
            }
            // Detach before cancellation. A new caller can start a replacement immediately.
            if (last)
            {
                using var transport = pending.Transport;
                if (pending.Work.IsValueCreated && !pending.Work.Value.IsCompleted) transport.Cancel();
            }
        }
    }

    private void RegisterBackoff(HttpResponseMessage response)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.TooManyRequests) return;
        var retryAt = response.Headers.RetryAfter?.Date
            ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
        Interlocked.Exchange(ref _backoffUntilUtcTicks, retryAt.UtcTicks);
        logger.LogWarning("Google Places throttled requests until {RetryAtUtc}.", retryAt);
    }

    private sealed record GooglePlacesResponse([property: JsonPropertyName("places")] List<GooglePlace>? Places);
    private sealed record GooglePlace(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("displayName")] GoogleDisplayName? DisplayName,
        [property: JsonPropertyName("formattedAddress")] string? FormattedAddress,
        [property: JsonPropertyName("addressComponents")] List<GoogleAddressComponent>? AddressComponents,
        [property: JsonPropertyName("location")] GoogleLocation? Location,
        [property: JsonPropertyName("primaryType")] string? PrimaryType,
        [property: JsonPropertyName("rating")] double? Rating);
    private sealed record GoogleDisplayName([property: JsonPropertyName("text")] string Text);
    private sealed record GoogleLocation([property: JsonPropertyName("latitude")] double Latitude, [property: JsonPropertyName("longitude")] double Longitude);
    private sealed record GoogleAddressComponent(
        [property: JsonPropertyName("shortText")] string? ShortText,
        [property: JsonPropertyName("types")] List<string>? Types);

    private static bool IsInJapan(GooglePlace place)
    {
        if (!IsWithinJapanBounds(place))
        {
            return false;
        }

        return place.AddressComponents?.Any(component =>
            component.Types?.Contains("country", StringComparer.Ordinal) == true
            && string.Equals(component.ShortText, "JP", StringComparison.OrdinalIgnoreCase)) == true;
    }

    private static bool IsPlaceDetailsInJapan(GooglePlace place)
    {
        if (!IsWithinJapanBounds(place))
        {
            return false;
        }

        var country = place.AddressComponents?.FirstOrDefault(component =>
            component.Types?.Contains("country", StringComparer.Ordinal) == true);
        if (country is not null)
        {
            return string.Equals(country.ShortText, "JP", StringComparison.OrdinalIgnoreCase);
        }

        return place.FormattedAddress?.Contains("Japan", StringComparison.OrdinalIgnoreCase) == true
            || place.FormattedAddress?.Contains("Japón", StringComparison.OrdinalIgnoreCase) == true
            || place.FormattedAddress?.Contains("日本", StringComparison.Ordinal) == true;
    }

    private static bool IsWithinJapanBounds(GooglePlace place) =>
        place.Location is not null
        && place.Location.Latitude >= JapanSouthLatitude
        && place.Location.Latitude <= JapanNorthLatitude
        && place.Location.Longitude >= JapanWestLongitude
        && place.Location.Longitude <= JapanEastLongitude;
}
