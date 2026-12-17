using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class GoogleRoutesServiceTests
{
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
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"routes":[{"duration":"600s"}]}""") };
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }
    private static GoogleRoutesService Create(HttpMessageHandler handler, GoogleRoutesOptions options) => new(
        new Factory(handler), Microsoft.Extensions.Options.Options.Create(options),
        Microsoft.Extensions.Options.Options.Create(new GooglePlacesOptions()), NullLogger<GoogleRoutesService>.Instance);
    private sealed class Handler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"routes":[{"duration":"600s"}]}""") };
        }
    }
}
