using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class OfflinePreparationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unavailable_catalog_stays_pending_until_a_verified_even_empty_catalog_arrives(bool previousCopy)
    {
        using var fixture = new Preparation();
        var snapshot = await fixture.OpenAsync();
        var service = fixture.CreateService();
        if (previousCopy)
        {
            var place = new RecommendationDto(Guid.NewGuid(), snapshot.Destination.Id, "Café", "Food", "Tokyo",
                "Coffee", [], "low", 35, 139, 20, null, null, ContentAccessLevel.Free, [], null);
            snapshot = snapshot with { Recommendations = [place] };
            fixture.Bootstrap.Value = snapshot;
            Assert.True((await service.PrepareAsync()).IsComplete);
            fixture.Events.Clear();
        }

        // A bootstrap may retain places from the same destination during an outage.
        fixture.Bootstrap.Value = snapshot with { CatalogAvailable = false };
        var incomplete = await service.PrepareAsync();
        Assert.False(incomplete.IsComplete);
        Assert.Null(incomplete.CatalogVersion);
        Assert.Contains(incomplete.Resources, item => item.Key == "itinerary" && item.State == "available");
        Assert.Contains(incomplete.Resources, item => item.Key == "places" && item.State == "pending");
        Assert.Equal("offline_download_failed", Assert.Single(fixture.Events));

        var reopened = fixture.CreateService();
        var pending = await reopened.GetAsync();
        Assert.NotNull(pending);
        Assert.False(pending.IsComplete);
        Assert.Contains(pending.Resources, item => item.Key == "places" && item.State == "pending");
        Assert.Equal("OfflineIncomplete", TripPreparationProgress.Create(pending.TripId, snapshot.Schedule, pending).OfflineStatusKey);

        fixture.Bootstrap.Value = snapshot with { Recommendations = [], CatalogAvailable = true };
        var recovered = await reopened.PrepareAsync();
        Assert.True(recovered.IsComplete);
        Assert.Contains(recovered.Resources, item => item.Key == "places" && item.State == "available");
        Assert.Equal(new[] { "offline_download_failed", "offline_download_completed" }, fixture.Events);
        var saved = await fixture.CreateService().GetAsync();
        Assert.NotNull(saved);
        Assert.Equal(7L, saved.CatalogVersion);
        Assert.Equal("OfflineReady", TripPreparationProgress.Create(saved.TripId, snapshot.Schedule, saved).OfflineStatusKey);
    }

    [Fact]
    public async Task Cancellation_during_bootstrap_leaves_the_previous_manifest_interrupted_until_retry()
    {
        using var fixture = new Preparation();
        fixture.Bootstrap.Value = await fixture.OpenAsync();
        var service = fixture.CreateService();
        Assert.True((await service.PrepareAsync()).IsComplete);
        fixture.Events.Clear();

        using var cancellation = new CancellationTokenSource();
        fixture.Bootstrap.Refresh = (_, ct) =>
        {
            cancellation.Cancel();
            return Task.FromCanceled<MobileBootstrapDto?>(ct);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.PrepareAsync(cancellation.Token));
        var interrupted = await fixture.CreateService().GetAsync();
        Assert.NotNull(interrupted);
        Assert.True(interrupted.Interrupted);
        Assert.False(interrupted.IsComplete);
        Assert.DoesNotContain("offline_download_completed", fixture.Events);

        fixture.Bootstrap.Refresh = null;
        Assert.True((await service.PrepareAsync().WaitAsync(TimeSpan.FromSeconds(5))).IsComplete);
    }

    private sealed class Preparation : IDisposable
    {
        private readonly AuthSessionService sessions = new();
        private readonly OfflineCacheService cache = new();
        private readonly TravelCompanionApiClient api = new();
        private readonly MobileSyncStateStore sync = new();
        public MobileBootstrapStore Bootstrap { get; } = new();
        public List<string> Events { get; } = [];

        public async Task<MobileBootstrapDto> OpenAsync()
        {
            var tripId = Guid.NewGuid();
            var capabilities = new TravelerCapabilitiesDto(true, false, false, false, false);
            var session = new AuthSessionDto(Guid.NewGuid(), "review@example.invalid", "Review", false, "token", tripId,
                AccessMode: SessionAccessMode.BuilderReadOnly, ExperienceMode: ExperienceMode.SelfServiceBuilder,
                Capabilities: capabilities);
            await sessions.SaveAsync(session);
            var destination = new DestinationSummaryDto(Guid.NewGuid(), "Japan", "japan", "JP", "", "");
            var day = new DateOnly(2026, 1, 1);
            sync.CachedState = new(capabilities, DateTimeOffset.UtcNow.AddDays(1), tripId, destination.Id, destination.Slug,
                CatalogVersion: 7, ItineraryVersion: 3, DocumentsVersion: 0, TodayPersonalizationVersion: 0, FreeCatalogVersion: 0);
            return new(DateTimeOffset.UtcNow, destination,
                new(session.UserId, session.Email, session.DisplayName, [], [], [], []), [], [],
                new(tripId, session.DisplayName, destination.Name, day, day, [], Revision: 3));
        }

        public OfflineTripPreparationService CreateService() => new(sessions, Bootstrap, api, cache,
            new TripDocumentStore(cache, sessions, api, new ReservationDocumentLinkStore(cache, sessions)),
            new ProductAnalyticsTracker { Tracked = Events.Add }, sync);

        public void Dispose() => sessions.Clear();
    }

    [Fact]
    public async Task Accepts_non_seekable_document_streams_and_checks_content()
    {
        await using var source = new NonSeekableStream("%PDF-1.7 test"u8.ToArray());
        var result = await LocalDocumentPolicy.ReadAsync(source, "ticket.pdf");
        Assert.Equal("%PDF-1.7 test"u8.ToArray(), result);
        await Assert.ThrowsAsync<InvalidDataException>(() => LocalDocumentPolicy.ReadAsync(new MemoryStream("<html>"u8.ToArray()), "ticket.pdf"));
        await Assert.ThrowsAsync<InvalidDataException>(() => LocalDocumentPolicy.ReadAsync(new MemoryStream([]), "ticket.exe"));
    }

    [Fact]
    public async Task Rejects_files_over_limit_without_relying_on_stream_length()
    {
        await using var source = new NonSeekableStream(new byte[LocalDocumentPolicy.MaximumBytes + 1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => LocalDocumentPolicy.ReadAsync(source, "large.pdf"));
    }

    [Fact]
    public void Pending_or_interrupted_download_is_never_ready()
    {
        var ready = new OfflineTripManifest(Guid.NewGuid(), 3, DateTimeOffset.UtcNow,
            [new("itinerary", "Trip", "available"), new("link", "Website", "external")]);
        Assert.True(ready.IsComplete);
        Assert.False((ready with { Interrupted = true }).IsComplete);
        Assert.False((ready with { Resources = [.. ready.Resources, new("file", "Ticket", "pending")] }).IsComplete);
        Assert.False((ready with { DownloadedAt = null }).IsComplete);
        Assert.False((ready with { Resources = [] }).IsComplete);
        Assert.True(ready.HasUpdate(4));
        Assert.False(ready.HasUpdate(3));
        var versioned = ready with { CatalogVersion = 7, DocumentsVersion = 11 };
        Assert.False(versioned.HasUpdate(3, 7, 11));
        Assert.True(versioned.HasUpdate(3, 8, 11));
        Assert.True(versioned.HasUpdate(3, 7, 12));
        Assert.True(ready.HasUpdate(3, 7, 11));
        Assert.False(versioned.HasUpdate(3)); // Offline: no newer version is known.
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
    }
}
