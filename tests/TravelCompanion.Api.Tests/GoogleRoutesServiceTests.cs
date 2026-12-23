using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class GoogleRoutesServiceTests
{
    internal const string StreetRoute = """
        {"routes":[{"duration":"602.25s","polyline":{"encodedPolyline":"o{ttEokmoYo}@ozDozDn}@"},
          "legs":[{"steps":[{"staticDuration":"90s"},
          {"transitDetails":{"stopDetails":{"departureTime":"2027-01-01T04:05:00Z"}}}]}]}]}
        """;

    [Theory]
    [InlineData("WALK", true)]
    [InlineData("DRIVE", true)]
    [InlineData("TRANSIT", true)]
    [InlineData("WALK", false)]
    [InlineData("DRIVE", false)]
    [InlineData("TRANSIT", false)]
    public async Task One_request_for_the_active_leg_returns_its_geometry_and_duration(string mode, bool timed)
    {
        var handler = new Handler { Payload = StreetRoute };
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "synthetic" });
        DateTimeOffset? target = timed ? new DateTimeOffset(2027, 1, 1, 4, 15, 0, TimeSpan.Zero) : null;
        var estimate = await service.EstimateWithGeometryAsync(new(null, 35.01m, 139.01m), new("museum", null, null), mode, target, default);
        Assert.NotNull(estimate);
        Assert.Equal(11, estimate.Minutes);
        Assert.Equal(timed && mode == "TRANSIT" ? new DateTimeOffset(2027, 1, 1, 4, 3, 30, TimeSpan.Zero)
            : target?.AddSeconds(-602.25), estimate.LeaveAt);
        Assert.Equal(new ItineraryRoutePointDto[] { new(35.01, 139.01), new(35.02, 139.04), new(35.05, 139.03) }, estimate.Geometry);
        var mask = Assert.Single(handler.Masks);
        Assert.Contains("routes.polyline.encodedPolyline", mask); Assert.Contains("routes.duration", mask);
        var body = Assert.Single(handler.Bodies);
        Assert.DoesNotContain("synthetic", body);
        using var json = JsonDocument.Parse(body);
        var request = json.RootElement;
        Assert.Equal("HIGH_QUALITY", request.GetProperty("polylineQuality").GetString());
        Assert.Equal("ENCODED_POLYLINE", request.GetProperty("polylineEncoding").GetString());
        Assert.Equal(mode, request.GetProperty("travelMode").GetString());
        Assert.Equal("museum", request.GetProperty("destination").GetProperty("placeId").GetString());
        var origin = request.GetProperty("origin").GetProperty("location").GetProperty("latLng");
        Assert.Equal(35.01m, origin.GetProperty("latitude").GetDecimal());
        Assert.Equal(139.01m, origin.GetProperty("longitude").GetDecimal());
        Assert.Equal(timed && mode == "TRANSIT", request.TryGetProperty("arrivalTime", out _));
        Assert.Equal(timed && mode == "DRIVE", request.TryGetProperty("departureTime", out _));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"routes":[]}""")]
    [InlineData("""{"routes":[{"duration":"600s"}]}""")]
    [InlineData("""{"routes":[{"duration":"600s","polyline":{"encodedPolyline":"_}rtE_mkoY??"}}]}""")]
    [InlineData("""{"routes":[{"duration":"600s","polyline":{"encodedPolyline":"_uybQ_e~vX~vemJ_glW"}}]}""")]
    [InlineData("""{"routes":[{"duration":"600s","polyline":{"encodedPolyline":"o{ttEokmoYo}@ozDozDn}@_"}}]}""")]
    [InlineData("""{"routes":[{"duration":"NaNs","polyline":{"encodedPolyline":"o{ttEokmoYo}@ozDozDn}@"}}]}""")]
    [InlineData("""{"routes":[{"duration":"0s","polyline":{"encodedPolyline":"o{ttEokmoYo}@ozDozDn}@"}}]}""")]
    [InlineData("""{"routes":[{"polyline":{"encodedPolyline":"o{ttEokmoYo}@ozDozDn}@"}}]}""")]
    public async Task Incomplete_invalid_or_degenerate_path_cannot_be_used_as_a_route(string payload)
    {
        var handler = new Handler { Payload = payload };
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        Assert.Null(await MapAsync(service));
        Assert.Single(handler.Bodies);
    }

    [Fact]
    public async Task Quota_and_large_payloads_fall_back_without_caching_failures_or_success()
    {
        var handler = new Handler { Status = HttpStatusCode.TooManyRequests };
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        Assert.Null(await MapAsync(service));
        handler.Status = HttpStatusCode.OK;
        handler.Payload = new string(' ', 1024 * 1024) + StreetRoute;
        Assert.Null(await MapAsync(service));
        handler.Payload = StreetRoute;
        Assert.NotNull(await MapAsync(service));
        handler.Payload = "{}";
        Assert.Null(await MapAsync(service));
        Assert.Equal(4, handler.Bodies.Count);
    }

    private static Task<RouteEstimate?> MapAsync(GoogleRoutesService service) =>
        service.EstimateWithGeometryAsync(new("temple", null, null), new("museum", null, null), "WALK", null, default);

    [Fact]
    public async Task Concurrent_map_requests_share_the_same_leg_but_never_mix_modes()
    {
        var handler = new BlockingHandler { Payload = StreetRoute };
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        var first = MapAsync(service);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var sheet = MapAsync(service);
        try
        {
            Assert.Equal(1, handler.CallCount);
            var transit = await service.EstimateWithGeometryAsync(new("temple", null, null), new("museum", null, null),
                "TRANSIT", null, default);
            Assert.NotNull(transit?.Geometry);
            Assert.Equal(2, handler.CallCount);
            Assert.False(sheet.IsCompleted);
        }
        finally { handler.Release.TrySetResult(); }
        var result = await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(result?.Geometry);
        Assert.Same(result, await sheet.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Theory]
    [InlineData("WALK", 1)]
    [InlineData("DRIVE", 1)]
    [InlineData("TRANSIT", 1)]
    public async Task Uses_place_id_and_correct_time_parameter(string mode, int calls)
    {
        var handler = new Handler();
        var service = Create(handler, new GoogleRoutesOptions { Enabled = true, ApiKey = "test" });
        var arrival = DateTimeOffset.UtcNow.AddDays(1);
        var result = await service.EstimateAsync(new(null, 35m, 139m), new("verified-place", 35.1m, 139.1m), mode, arrival, default);
        Assert.NotNull(result);
        Assert.Equal(10, result.Minutes);
        Assert.Equal(arrival.AddMinutes(-10), result.LeaveAt);
        Assert.Equal(calls, handler.Bodies.Count);
        Assert.DoesNotContain("polyline", Assert.Single(handler.Masks));
        using var json = JsonDocument.Parse(handler.Bodies[0]);
        Assert.Equal("verified-place", json.RootElement.GetProperty("destination").GetProperty("placeId").GetString());
        Assert.Equal(mode == "TRANSIT", json.RootElement.TryGetProperty("arrivalTime", out _));
        Assert.Equal(mode == "DRIVE", json.RootElement.TryGetProperty("departureTime", out _));
    }

    [Fact]
    public async Task Disabled_routes_do_not_call_google()
    {
        var handler = new Handler();
        var service = Create(handler, new GoogleRoutesOptions());
        Assert.Null(await service.EstimateAsync(new("hotel", null, null), new("place", null, null), "WALK", DateTimeOffset.UtcNow, default));
        Assert.Null(await MapAsync(service));
        Assert.Null(await MapAsync(Create(handler, new GoogleRoutesOptions { Enabled = false, ApiKey = "test" })));
        Assert.Empty(handler.Bodies);
    }

    [Fact]
    public async Task Canceling_the_first_waiter_preserves_the_shared_route_for_the_second()
    {
        var handler = new BlockingHandler();
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        using var cancellation = new CancellationTokenSource();

        var first = EstimateAsync(service, cancellation.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = EstimateAsync(service);
        cancellation.Cancel();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.False(second.IsCompleted);
        }
        finally { handler.Release.TrySetResult(); }

        Assert.Equal(10, (await second.WaitAsync(TimeSpan.FromSeconds(5)))?.Minutes);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task Completed_route_is_removed_after_all_waiters_leave_without_another_lookup()
    {
        var handler = new BlockingHandler();
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        using var cancellation = new CancellationTokenSource();
        var first = EstimateAsync(service, cancellation.Token);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = EstimateAsync(service, cancellation.Token);
        // A new call could itself evict the stale entry, masking the leak.
        var pending = Assert.IsAssignableFrom<System.Collections.ICollection>(
            typeof(GoogleRoutesService).GetField("_pending", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(service));
        cancellation.Cancel();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(TimeSpan.FromSeconds(5)));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Single(pending);
        }
        finally { handler.Release.TrySetResult(); }

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (pending.Count != 0 && !deadline.IsCancellationRequested) await Task.Delay(10);
        Assert.Empty(pending);
        Assert.Equal(1, handler.CallCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Shared_transport_failure_allows_a_fresh_request_for_the_same_route(bool timeout)
    {
        var handler = new BlockingHandler();
        var service = Create(handler, new GoogleRoutesOptions { ApiKey = "test" });
        var first = EstimateAsync(service);
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = EstimateAsync(service);
        handler.Release.TrySetException(timeout
            ? new TaskCanceledException("Synthetic transport timeout")
            : new HttpRequestException("Synthetic transport failure"));

        Assert.Null(await first.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(await second.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(10, (await EstimateAsync(service).WaitAsync(TimeSpan.FromSeconds(5)))?.Minutes);
        Assert.Equal(2, handler.CallCount);
    }

    private static Task<RouteEstimate?> EstimateAsync(GoogleRoutesService service, CancellationToken ct = default) =>
        service.EstimateAsync(new("synthetic-origin", null, null), new("synthetic-destination", null, null),
            "WALK", DateTimeOffset.UnixEpoch, ct);

    private sealed class BlockingHandler : HttpMessageHandler
    {
        private int _calls;
        public string Payload { get; init; } = """{"routes":[{"duration":"600s"}]}""";
        public int CallCount => Volatile.Read(ref _calls);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                Started.TrySetResult();
                await Release.Task.WaitAsync(ct);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(Payload) };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }
    internal static GoogleRoutesService Create(HttpMessageHandler handler, GoogleRoutesOptions options) => new(
        new Factory(handler), Microsoft.Extensions.Options.Options.Create(options),
        Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions()), NullLogger<GoogleRoutesService>.Instance);
    internal sealed class Handler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        public List<string> Masks { get; } = [];
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Payload { get; set; } = """{"routes":[{"duration":"600s"}]}""";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            Masks.Add(request.Headers.GetValues("X-Goog-FieldMask").Single());
            return new(Status) { Content = new StringContent(Payload) };
        }
    }
}
