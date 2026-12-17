using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Tests.PaywallViewModelContextTests;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ItineraryCreationRetryTests
{
    private static readonly DateOnly Day = new(2026, 9, 20);
    private static ItineraryItemMutationRequest Item(int revision = 1) =>
        new(null, null, "Visit", Day, "morning", false, null, null, "City",
            null, null, null, null, null, revision, "");

    private static async Task<ItineraryEditorContext> OpenAsync(AuthSessionService session, int revision = 1)
    {
        var editor = new ItineraryEditorContext();
        await editor.LoadAsync(session.ContextVersion, session.CurrentTripId,
            () => Task.FromResult<BuilderTripSetupDto?>(new(true, session.CurrentTripId, revision,
                Day, Day.AddDays(1), "City", "UTC", [])), () => session.ContextVersion);
        Assert.True(editor.IsCurrent(session.ContextVersion));
        return editor;
    }

    [Fact]
    public async Task Reopen_after_overlap_and_lost_ack_reuses_the_committed_key_before_any_new_overlap_check()
    {
        await using var f = await Fixture.CreateAsync();
        var disk = new OfflineCacheService();
        var calls = new List<ItineraryItemMutationRequest>();
        var prompts = 0;
        var commits = new Dictionary<string, int>();
        Task<ItineraryItemMutationResponse?> Send(ItineraryItemMutationRequest request)
        {
            Assert.NotEmpty(disk.Entries);
            Assert.True(Guid.TryParseExact(request.IdempotencyKey, "N", out _));
            calls.Add(request);
            if (commits.TryGetValue(request.IdempotencyKey, out var saved))
                return Task.FromResult<ItineraryItemMutationResponse?>(new(true, "already saved", saved));
            if (!request.ConfirmOverlap)
                return Task.FromResult<ItineraryItemMutationResponse?>(new(false, "overlap", 1, HasOverlap: true));
            commits.Add(request.IdempotencyKey, request.ExpectedRevision + 1);
            throw new HttpRequestException("response lost after commit");
        }
        Task<bool> Confirm() { prompts++; return Task.FromResult(true); }
        var first = await OpenAsync(f.Session);
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            first.SubmitAsync(Item(), true, f.Session, new(disk, f.Session), Send, Confirm, default));
        var restarted = new AuthSessionService();
        var reopened = await OpenAsync(restarted, 2);
        var replay = await reopened.SubmitAsync(Item(2), true, restarted, new(disk, restarted), Send, Confirm, default);
        Assert.True(replay?.Success);
        Assert.Equal(2, replay!.Revision);
        Assert.Single(commits);
        Assert.Equal(1, prompts);
        Assert.Equal(new[] { false, true, false }, calls.Select(request => request.ConfirmOverlap));
        Assert.Single(calls.Select(request => request.IdempotencyKey).Distinct());
        Assert.Empty(disk.Entries);
    }

    [Fact]
    public async Task Overlapping_submissions_share_the_key_but_a_new_action_after_ack_uses_another()
    {
        await using var f = await Fixture.CreateAsync();
        var disk = new OfflineCacheService();
        var drafts = new DayPlannerStore(disk, f.Session);
        var editor = await OpenAsync(f.Session);
        var entered = Signal();
        var release = Signal();
        var keys = new List<string>();
        async Task<ItineraryItemMutationResponse?> Send(ItineraryItemMutationRequest request)
        {
            keys.Add(request.IdempotencyKey);
            if (entered.TrySetResult()) await release.Task;
            return new(true, "saved", 2);
        }
        Task<ItineraryItemMutationResponse?> Save() =>
            editor.SubmitAsync(Item(), true, f.Session, drafts, Send, () => throw new InvalidOperationException(), default);
        var first = Save();
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True((await Save().WaitAsync(TimeSpan.FromSeconds(5)))!.Success);
            Assert.Equal(keys[0], keys[1]);
        }
        finally { release.TrySetResult(); }
        await first;
        await Save();
        Assert.NotEqual(keys[0], keys[2]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task New_content_and_other_scopes_do_not_inherit_the_first_unacknowledged_action(bool changeUser)
    {
        await using var f = await Fixture.CreateAsync();
        var disk = new OfflineCacheService();
        var keys = new List<string>();
        async Task TryAsync(ItineraryItemMutationRequest request)
        {
            var editor = await OpenAsync(f.Session);
            await editor.SubmitAsync(request, true, f.Session, new(disk, f.Session), submitted =>
            {
                keys.Add(submitted.IdempotencyKey);
                return Task.FromResult<ItineraryItemMutationResponse?>(null);
            }, () => throw new InvalidOperationException(), default);
        }
        await TryAsync(Item());
        await TryAsync(Item() with { Notes = "new content" });
        await f.ChangeContextAsync(changeUser);
        await TryAsync(Item());
        Assert.Equal(3, keys.Distinct().Count());
        await f.Session.SaveAsync(f.Initial);
        await TryAsync(Item());
        Assert.Equal(keys[0], keys[3]);
        await new DayPlannerStore(disk, f.Session).DeleteTripAsync(f.Initial.UserId, f.Initial.TripId!.Value);
        Assert.Single(disk.Entries);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("cancel")]
    [InlineData("disk")]
    public async Task Losing_scope_cancelling_or_failing_to_persist_prevents_the_POST(string cause)
    {
        await using var f = await Fixture.CreateAsync();
        using var cts = new CancellationTokenSource();
        var disk = new OfflineCacheService();
        var editor = await OpenAsync(f.Session);
        var sends = 0;
        disk.BeforeSave = async () =>
        {
            if (cause == "cancel") cts.Cancel();
            else if (cause == "disk") throw new IOException("unavailable");
            else await f.ChangeContextAsync(cause == "account");
        };
        Task<ItineraryItemMutationResponse?> Submit() =>
            editor.SubmitAsync(Item(), true, f.Session, new(disk, f.Session), _ =>
            {
                sends++;
                return Task.FromResult<ItineraryItemMutationResponse?>(null);
            }, () => throw new InvalidOperationException(), cts.Token);
        if (cause == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(Submit);
        else if (cause == "disk") await Assert.ThrowsAsync<DayPlannerStorageException>(Submit);
        else Assert.Null(await Submit());
        Assert.Equal(0, sends);
    }

    [Fact]
    public async Task A_real_revision_conflict_requires_an_explicit_retry_with_current_revision()
    {
        await using var f = await Fixture.CreateAsync();
        var drafts = new DayPlannerStore(new(), f.Session);
        var editor = await OpenAsync(f.Session);
        var calls = new List<ItineraryItemMutationRequest>();
        Task<ItineraryItemMutationResponse?> Send(ItineraryItemMutationRequest request)
        {
            calls.Add(request);
            return Task.FromResult<ItineraryItemMutationResponse?>(request.ExpectedRevision == 2
                ? new(true, "saved", 3) : new(false, "conflict", 2));
        }
        Task<ItineraryItemMutationResponse?> Save() => editor.SubmitAsync(Item(editor.Revision), true,
            f.Session, drafts, Send, () => throw new InvalidOperationException(), default);
        var conflict = await Save();
        Assert.False(conflict!.Success);
        Assert.Single(calls);
        editor.Revision = conflict.Revision;
        Assert.True((await Save())!.Success);
        Assert.Equal(new[] { 1, 2 }, calls.Select(item => item.ExpectedRevision));
        Assert.Equal(calls[0].IdempotencyKey, calls[1].IdempotencyKey);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Declining_or_changing_owner_during_overlap_does_not_send_a_confirmation(bool switchOwner)
    {
        await using var f = await Fixture.CreateAsync();
        var disk = new OfflineCacheService();
        var editor = await OpenAsync(f.Session);
        var calls = new List<ItineraryItemMutationRequest>();
        await editor.SubmitAsync(Item(), true, f.Session, new(disk, f.Session), request =>
        {
            calls.Add(request);
            return Task.FromResult<ItineraryItemMutationResponse?>(new(false, "overlap", 1, HasOverlap: true));
        }, async () =>
        {
            if (switchOwner) await f.ChangeContextAsync(true);
            return switchOwner;
        }, default);
        Assert.False(Assert.Single(calls).ConfirmOverlap);
        if (!switchOwner) Assert.Empty(disk.Entries);
    }
}
