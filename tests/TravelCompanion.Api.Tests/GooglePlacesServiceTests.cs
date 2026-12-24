using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class GooglePlacesServiceTests
{
    [Theory]
    [InlineData("  tokyo   hotel  ", "Tokyo", "tokyo hotel, Japan")]
    [InlineData("Park Hyatt", "Tokyo", "Park Hyatt, Tokyo, Japan")]
    public async Task Autocomplete_normalizes_words_and_does_not_duplicate_city(
        string query,
        string city,
        string expectedInput)
    {
        var handler = new Handler();
        var service = new GooglePlacesService(
            new Factory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);

        var results = await service.AutocompleteAsync(
            new PlaceAutocompleteRequest(query, city, Guid.NewGuid().ToString(), "es-ES"),
            CancellationToken.None);

        Assert.Single(results);
        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        Assert.Equal(expectedInput, body.RootElement.GetProperty("input").GetString());
        Assert.Equal("lodging", body.RootElement.GetProperty("includedPrimaryTypes")[0].GetString());
    }

    [Theory]
    [InlineData(false, "Tonkatsu, Kyoto, Japan")]
    [InlineData(true, "Tonkatsu, Japan")]
    public async Task Autocomplete_place_mode_keeps_japan_scope_without_lodging_filter(bool allJapan, string expected)
    {
        var handler = new Handler();
        var service = new GooglePlacesService(
            new Factory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);

        var results = await service.AutocompleteAsync(
            new PlaceAutocompleteRequest(
                "Tonkatsu",
                "Kyoto",
                Guid.NewGuid().ToString(),
                "es-ES",
                PlaceAutocompleteMode.Place) { AllJapan = allJapan },
            CancellationToken.None);

        Assert.Single(results);
        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        Assert.Equal(expected, body.RootElement.GetProperty("input").GetString());
        Assert.Equal("jp", body.RootElement.GetProperty("includedRegionCodes")[0].GetString());
        Assert.False(body.RootElement.TryGetProperty("includedPrimaryTypes", out _));
    }

    [Fact]
    public async Task Text_search_restricts_google_to_japan_and_rejects_foreign_results()
    {
        const string response = """
            {
              "places": [
                {
                  "id": "japan-1",
                  "displayName": { "text": "Starbucks Shibuya" },
                  "formattedAddress": "Tokyo, Japan",
                  "addressComponents": [{ "shortText": "JP", "types": ["country"] }],
                  "location": { "latitude": 35.6595, "longitude": 139.7005 },
                  "primaryType": "cafe",
                  "rating": 4.2
                },
                {
                  "id": "usa-1",
                  "displayName": { "text": "Starbucks Seattle" },
                  "formattedAddress": "Seattle, WA, USA",
                  "addressComponents": [{ "shortText": "US", "types": ["country"] }],
                  "location": { "latitude": 47.6062, "longitude": -122.3321 },
                  "primaryType": "cafe",
                  "rating": 4.4
                }
              ]
            }
            """;
        var handler = new Handler(response);
        var service = new GooglePlacesService(
            new Factory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);

        var results = await service.SearchAsync(
            Guid.NewGuid(),
            new PlaceSearchRequest("Starbucks"),
            CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal("japan-1", result.ProviderPlaceId);
        using var body = JsonDocument.Parse(Assert.Single(handler.Bodies));
        Assert.Equal("Starbucks, Japan", body.RootElement.GetProperty("textQuery").GetString());
        Assert.False(body.RootElement.TryGetProperty("locationBias", out _));
        var rectangle = body.RootElement.GetProperty("locationRestriction").GetProperty("rectangle");
        Assert.Equal(20.0, rectangle.GetProperty("low").GetProperty("latitude").GetDouble());
        Assert.Equal(154.5, rectangle.GetProperty("high").GetProperty("longitude").GetDouble());
        Assert.Contains("places.addressComponents", Assert.Single(handler.FieldMasks));
    }

    [Fact]
    public async Task Activity_details_uses_the_locality_of_the_selected_place()
    {
        const string response = """
            {
              "id": "test-place",
              "displayName": { "text": "Test" },
              "formattedAddress": "Street, Japan",
              "addressComponents": [
                { "shortText": "JP", "types": ["country"] },
                { "shortText": "Osaka Prefecture", "types": ["administrative_area_level_1"] },
                { "shortText": "Sakai", "types": ["locality"] }
              ],
              "location": { "latitude": 34.57, "longitude": 135.48 },
              "primaryType": "restaurant"
            }
            """;
        var service = new GooglePlacesService(
            new Factory(new Handler(response)),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);
        var result = await service.DetailsAsync(Guid.NewGuid(),
            new PlaceDetailsRequest("test-place", Guid.NewGuid().ToString(), "es-ES") { ForActivity = true },
            CancellationToken.None);
        Assert.Equal("Sakai", result?.Locality);
    }

    [Fact]
    public async Task Details_rejects_a_place_outside_japan()
    {
        const string response = """
            {
              "id": "france-1",
              "displayName": { "text": "Eiffel Tower" },
              "formattedAddress": "Paris, France",
              "addressComponents": [{ "shortText": "FR", "types": ["country"] }],
              "location": { "latitude": 48.8584, "longitude": 2.2945 },
              "primaryType": "tourist_attraction"
            }
            """;
        var handler = new Handler(response);
        var service = new GooglePlacesService(
            new Factory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);

        var result = await service.DetailsAsync(
            Guid.NewGuid(),
            new PlaceDetailsRequest("france-1", Guid.NewGuid().ToString(), "es-ES"),
            CancellationToken.None);

        Assert.Null(result);
        Assert.Contains("addressComponents", Assert.Single(handler.FieldMasks));
    }

    [Fact]
    public async Task Details_accepts_a_place_inside_japan_when_country_component_is_missing()
    {
        const string response = """
            {
              "id": "hotel-kyoto-1",
              "displayName": { "text": "Hotel Kyoto" },
              "formattedAddress": "Kyoto, Japan",
              "location": { "latitude": 35.0116, "longitude": 135.7681 },
              "primaryType": "hotel"
            }
            """;
        var service = new GooglePlacesService(
            new Factory(new Handler(response)),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);

        var result = await service.DetailsAsync(
            Guid.NewGuid(),
            new PlaceDetailsRequest("hotel-kyoto-1", string.Empty, "es-ES"),
            CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Hotel Kyoto", result.Title);
        Assert.Equal("hotel-kyoto-1", result.ProviderPlaceId);
    }

    [Fact]
    public async Task Equivalent_searches_share_one_google_request()
    {
        var handler = new BlockingHandler();
        var service = new GooglePlacesService(
            new BlockingFactory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);
        var destinationId = Guid.NewGuid();
        var request = new PlaceSearchRequest("ramen");

        var first = service.SearchAsync(destinationId, request, CancellationToken.None);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var second = service.SearchAsync(destinationId, request, CancellationToken.None);
        handler.Release.TrySetResult();

        await Task.WhenAll(first, second);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Search_cancellation_reaches_the_google_http_request()
    {
        var handler = new BlockingHandler();
        var service = new GooglePlacesService(
            new BlockingFactory(handler),
            Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
            NullLogger<GooglePlacesService>.Instance);
        using var cancellation = new CancellationTokenSource();

        var search = service.SearchAsync(Guid.NewGuid(), new PlaceSearchRequest("ramen"), cancellation.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search);
        await handler.Canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Theory]
    [InlineData("search")]
    [InlineData("autocomplete")]
    [InlineData("details")]
    public async Task Cancelling_first_waiter_keeps_the_shared_transport_alive(string operation)
    {
        using var handler = new BlockingHandler();
        var service = CreateService(handler);
        var destination = Guid.NewGuid();
        var session = Guid.NewGuid().ToString();
        Task Request(CancellationToken token) => operation switch
        {
            "autocomplete" => service.AutocompleteAsync(new("synthetic", null, session), token),
            "details" => service.DetailsAsync(destination, new("synthetic-id", session), token),
            _ => service.SearchAsync(destination, new("synthetic"), token)
        };
        using var stop = new CancellationTokenSource();
        var first = Request(stop.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var second = Request(CancellationToken.None);

        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.False(handler.TransportToken.IsCancellationRequested);
        Assert.False(second.IsCompleted);
        handler.Release.SetResult();
        await second.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Cancelling_all_waiters_stops_transport_only_after_the_last_leaves()
    {
        using var handler = new BlockingHandler();
        var service = CreateService(handler);
        var destination = Guid.NewGuid();
        using var firstStop = new CancellationTokenSource();
        using var lastStop = new CancellationTokenSource();
        var first = service.SearchAsync(destination, new("synthetic"), firstStop.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var last = service.SearchAsync(destination, new("synthetic"), lastStop.Token);

        firstStop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.False(handler.TransportToken.IsCancellationRequested);
        lastStop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => last.WaitAsync(TimeSpan.FromSeconds(2)));
        await handler.Canceled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Late_failure_of_abandoned_search_does_not_remove_its_replacement()
    {
        using var handler = new DelayedHandler();
        var service = CreateService(handler);
        var destination = Guid.NewGuid();
        var request = new PlaceSearchRequest("synthetic");
        using var stop = new CancellationTokenSource();
        var abandoned = service.SearchAsync(destination, request, stop.Token);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(TimeSpan.FromSeconds(2)));

        var replacement = service.SearchAsync(destination, request, CancellationToken.None);
        Assert.Equal(2, handler.CallCount);
        handler.First.SetException(new HttpRequestException("Late transport failure"));
        var follower = service.SearchAsync(destination, request, CancellationToken.None);
        handler.Next.SetResult(EmptyResponse());
        await Task.WhenAll(replacement, follower).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(2, handler.CallCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Timeout_or_transport_error_releases_the_key_for_a_fresh_request(bool timeout)
    {
        using var handler = new DelayedHandler();
        var service = CreateService(handler);
        var destination = Guid.NewGuid();
        var request = new PlaceSearchRequest("synthetic");
        var initial = service.SearchAsync(destination, request, CancellationToken.None);
        handler.First.SetException(timeout ? new TaskCanceledException("Timeout") : new HttpRequestException("Unavailable"));
        Assert.Empty(await initial.WaitAsync(TimeSpan.FromSeconds(2)));

        var retry = service.SearchAsync(destination, request, CancellationToken.None);
        handler.Next.SetResult(EmptyResponse());
        Assert.Empty(await retry.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(2, handler.CallCount);
    }

    private static GooglePlacesService CreateService(HttpMessageHandler handler) => new(
        new Factory(handler),
        Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions { Enabled = true, ApiKey = "test" }),
        NullLogger<GooglePlacesService>.Instance);

    private static HttpResponseMessage EmptyResponse() => new(HttpStatusCode.OK)
    {
        Content = new StringContent("""{"places":[]}""")
    };

    private sealed class DelayedHandler : HttpMessageHandler
    {
        private int _calls;
        public int CallCount => Volatile.Read(ref _calls);
        // Delay completion even after cancellation to reproduce an old response racing a new request.
        public TaskCompletionSource<HttpResponseMessage> First { get; } = new();
        public TaskCompletionSource<HttpResponseMessage> Next { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Interlocked.Increment(ref _calls) == 1 ? First.Task : Next.Task;
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class BlockingFactory(BlockingHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class BlockingHandler : HttpMessageHandler
    {
        private int _callCount;
        public int CallCount => Volatile.Read(ref _callCount);
        public CancellationToken TransportToken { get; private set; }
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Canceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            TransportToken = cancellationToken;
            Started.TrySetResult();
            try
            {
                await Release.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Canceled.TrySetResult();
                throw;
            }

            return EmptyResponse();
        }
    }

    private sealed class Handler(string? responseContent = null) : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        public List<string> FieldMasks { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                Bodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }
            FieldMasks.Add(request.Headers.GetValues("X-Goog-FieldMask").Single());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    responseContent
                    ?? """{"suggestions":[{"placePrediction":{"placeId":"hotel-1","structuredFormat":{"mainText":{"text":"Tokyo Hotel"},"secondaryText":{"text":"Tokyo, Japan"}}}}]}""")
            };
        }
    }
}
