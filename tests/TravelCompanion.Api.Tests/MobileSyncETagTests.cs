using System.Diagnostics;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using Xunit.Abstractions;

namespace TravelCompanion.Api.Tests;

public sealed class MobileSyncETagTests(ITestOutputHelper output)
{
    private static readonly TrialAccessStatusDto Trial = new(true, TrialAccessState.Editing, null, null, 2, 15m, "EUR", null);
    private static readonly MobileSyncStateDto State = new(new(true, false, false, false, false),
        DateTimeOffset.UnixEpoch, Guid.Empty, Guid.Empty, "japan", 4, 7, 3, 2, 1, TrialAccess: Trial,
        AccessMode: SessionAccessMode.FreeMapPreview, Features: new());

    [Fact]
    public void Validator_changes_with_owner_or_each_independent_trial_and_sync_field()
    {
        var user = Guid.Empty;
        var tag = MobileController.CreateSyncETag(user, State);
        MobileSyncStateDto[] changes =
        [
            State with { TrialAccess = Trial with { PassPrice = 16m } },
            State with { TrialAccess = Trial with { Currency = "USD" } },
            State with { TrialAccess = Trial with { AssistantRequestsRemaining = 1 } },
            State with { TrialAccess = Trial with { DayImprovementsRemaining = 1 } },
            State with { TrialAccess = Trial with { FreePolicy = FreeAccessPolicy.PersistentFree } },
            State with { TrialAccess = Trial with { PersonalizedDayTrialAvailable = true } },
            State with { TrialAccess = Trial with { PurchaseUrl = "https://example.invalid/pass" } },
            State with { TrialAccess = Trial with { State = TrialAccessState.ReadOnly } },
            State with { TrialAccess = Trial with { EditingExpiresAtUtc = DateTimeOffset.UnixEpoch } },
            State with { TrialAccess = Trial with { DraftExpiresAtUtc = DateTimeOffset.UnixEpoch } },
            State with { TrialAccess = Trial with { IsTrial = false } },
            State with { TrialAccess = null },
            State with { AccessMode = SessionAccessMode.Trip },
            State with { DestinationSlug = "japon" },
            State with { CatalogAvailable = false },
            State with { Features = new(PlanNow: true) },
            State with { Features = new(Calendar: true) },
            State with { Features = new(ShareItinerary: true) },
            State with { Features = new(Tomorrow: true) },
            State with { Features = new(JournalPdf: true) },
            State with { Features = new(Assistant: true) },
            State with { Features = new(Journal: true) },
            State with { Features = new(ExpensesCsv: true) },
            State with { Features = new(Revision: 1) },
            State with { CacheFormatVersion = 2 },
            State with { CatalogVersion = 5 },
            State with { FreeCatalogVersion = 2 },
            State with { ItineraryVersion = 8 },
            State with { DocumentsVersion = 4 },
            State with { TodayPersonalizationVersion = 3 },
            State with { AccessExpiresAtUtc = DateTimeOffset.UnixEpoch.AddTicks(1) },
            State with { TripId = null },
            State with { DestinationId = null },
            State with { Capabilities = State.Capabilities with { CanViewFullMap = false } }
        ];
        foreach (var changed in changes)
            Assert.NotEqual(tag, MobileController.CreateSyncETag(user, changed));
        Assert.NotEqual(tag, MobileController.CreateSyncETag(Guid.NewGuid(), State));
    }

    [Fact]
    public void Repeated_sync_validation_is_deterministic()
    {
        const int count = 10_000;
        var tag = MobileController.CreateSyncETag(Guid.Empty, State);
        for (var i = 0; i < 100; i++) MobileController.CreateSyncETag(Guid.Empty, State);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        var stable = true;
        for (var i = 0; i < count; i++)
            stable &= tag == MobileController.CreateSyncETag(Guid.Empty, State);

        var elapsed = Stopwatch.GetElapsedTime(start);
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(stable);
        output.WriteLine($"sync-tag {count} calls: {elapsed.TotalMilliseconds:F3} ms, {bytes} bytes");
    }
}
