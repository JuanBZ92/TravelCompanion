using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Services.RecentItineraryAddition;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class RecentItineraryAdditionTests : IDisposable
{
    private readonly AuthSessionService _session = new();
    private readonly Guid _trip = Guid.NewGuid();
    private static readonly DateOnly Day = new(2026, 12, 24);
    private readonly ScheduleItemDto _item = new(Guid.NewGuid(), Guid.NewGuid(), ReservationType.Event,
        Day, new(13, 30), Day, new(14, 30), "QA", "Kyoto", "", "", "", "", null, null, null, null, null, null,
        ScheduleItemKind.Recommendation, ItineraryItemOwner.Traveler, ItineraryItemSource.YukuRecommendation);
    private TripScheduleDto Trip(int revision, params ScheduleItemDto[] items) =>
        new(_trip, "QA", "Japan", Day, Day, items, revision);
    public void Dispose() => _session.Clear();

    private async Task<RecentItineraryAddition> StartAsync()
    {
        await _session.SaveAsync(new(Guid.NewGuid(), "qa@example.invalid", "QA", false, Guid.NewGuid().ToString(),
            _trip, AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
        Remember(_session, _item, 4);
        return Assert.IsType<RecentItineraryAddition>(Find(_session, Trip(4, _item)));
    }

    [Fact]
    public async Task Only_the_created_occurrence_in_the_same_revision_is_an_undo_target()
    {
        var current = await StartAsync();
        var other = _item with { Id = Guid.NewGuid() };
        Assert.Same(current, Find(_session, Trip(4, other, _item)));
        Assert.Equal(_item.Id, current.ItemId);
        Assert.Null(Find(_session, Trip(4, other)));
        Assert.Null(Find(_session, Trip(4, _item with { Owner = ItineraryItemOwner.Yuku })));
        Assert.Null(Find(_session, Trip(4, _item with { PlanningKind = ScheduleItemKind.ConfirmedReservation })));
        Assert.Null(Find(_session, Trip(5, _item)));
        Assert.Null(Find(_session, Trip(4, _item) with { TripId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Lost_response_and_failed_read_require_reconciliation_before_any_second_delete()
    {
        var current = await StartAsync();
        var removes = 0;
        var reads = 0;
        var other = _item with { Id = Guid.NewGuid() };
        Task<ItineraryItemMutationResponse?> Delete() { removes++; throw new HttpRequestException(); }
        Task<TripScheduleDto?> Reload() => Task.FromResult<TripScheduleDto?>(++reads == 1 ? null : Trip(5, other));
        Assert.Equal(Outcome.Unconfirmed, (await current.UndoAsync(_session, () => true, Delete, Reload, default)).Status);
        var recovered = await current.UndoAsync(_session, () => true, Delete, Reload, default);
        Assert.Equal(Outcome.Removed, recovered.Status);
        Assert.Same(other, Assert.Single(recovered.Schedule!.Items));
        Assert.Equal(1, removes);
        Assert.Equal(2, reads);
        Assert.Null(Find(_session, Trip(4, _item)));
    }

    [Fact]
    public async Task Conflict_never_reissues_a_request_with_the_new_revision()
    {
        var current = await StartAsync();
        var latest = Trip(7, _item with { Title = "Edited" });
        var result = await current.UndoAsync(_session, () => true,
            () => Task.FromResult<ItineraryItemMutationResponse?>(new(false, "", 7)),
            () => Task.FromResult<TripScheduleDto?>(latest), default);
        Assert.Equal(Outcome.Changed, result.Status);
        Assert.Same(latest, result.Schedule);
        Assert.Null(Find(_session, Trip(4, _item)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Double_tap_and_late_completion_do_not_affect_a_new_context(bool cancel)
    {
        var current = await StartAsync();
        using var lifetime = new CancellationTokenSource();
        var tcs = new TaskCompletionSource<ItineraryItemMutationResponse?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inFlight = current.UndoAsync(_session, () => true, () => tcs.Task, () => throw new InvalidOperationException(), lifetime.Token);
        Assert.Equal(Outcome.Cancelled, (await current.UndoAsync(_session, () => true,
            () => throw new InvalidOperationException(), () => throw new InvalidOperationException(), default)).Status);
        if (cancel) lifetime.Cancel();
        else await _session.SaveAsync(new(Guid.NewGuid(), "next@example.invalid", "Second", false, Guid.NewGuid().ToString(),
            Guid.NewGuid(), AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
        tcs.SetResult(new(true, "", 5, DeletedItemId: _item.Id));
        Assert.Equal(Outcome.Cancelled, (await inFlight).Status);
        if (!cancel) Assert.Null(Find(_session, Trip(4, _item)));
    }
}
