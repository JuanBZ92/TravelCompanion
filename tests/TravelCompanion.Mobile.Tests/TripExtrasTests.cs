using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class TripExtrasTests : IDisposable
{
    private readonly AuthSessionService session = new();
    private readonly Guid user = Guid.NewGuid();
    private readonly Guid trip = Guid.NewGuid();
    private readonly TravelerCapabilitiesDto capabilities = new(true, true, true, false, false);
    private JournalScope Scope => new(user, trip, session.ContextVersion);

    private Task LoginAsync() => session.SaveAsync(new(user, "extras@example.test", "Test", false, "local", trip,
        AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder, Capabilities: capabilities));

    private void Sync(MobileFeatureFlagsDto features, int minutes = 20) =>
        session.ApplySyncState(new(capabilities, DateTimeOffset.UtcNow.AddMinutes(minutes), trip, null, null,
            1, 1, 1, 1, 1, Features: features));

    [Fact]
    public async Task Assistant_and_journal_are_independent_and_close_on_expiry()
    {
        await LoginAsync();
        Assert.False(TripExtras.For(session).Journal);
        Assert.False(TripExtras.For(session).Assistant);
        Sync(new(Assistant: true));
        Assert.True(TripExtras.For(session).Assistant);
        Assert.False(TripExtras.For(session).Journal);
        Sync(new(Journal: true));
        Assert.False(TripExtras.For(session).Assistant);
        Assert.True(TripExtras.For(session).Journal);
        Sync(new(Journal: true, Assistant: true), -1);
        Assert.False(TripExtras.For(session).Journal);
        Assert.False(TripExtras.For(session).Assistant);
    }

    [Fact]
    public async Task Extra_visibility_starts_off_and_sharing_is_independent_of_calendar()
    {
        await LoginAsync();
        Assert.Equal(new MobileFeatureFlagsDto(), TripExtras.For(session));
        Sync(new(ShareItinerary: true, Revision: 1));
        Assert.True(TripExtras.For(session).ShareItinerary);
        Assert.False(TripExtras.For(session).Calendar);
        Sync(new(Calendar: true, Revision: 2));
        Assert.True(TripExtras.For(session).Calendar);
        Assert.False(TripExtras.For(session).ShareItinerary);
        Sync(new(Calendar: true, ShareItinerary: true, Revision: 3), -1);
        Assert.False(TripExtras.For(session).Calendar);
        Assert.False(TripExtras.For(session).ShareItinerary);
    }

    [Fact]
    public async Task Journal_export_requires_android_an_entry_and_current_access()
    {
        await LoginAsync();
        Assert.False(TripExtras.JournalExport(session, true, true));
        Sync(new(JournalPdf: true, Revision: 1));
        Assert.False(TripExtras.JournalExport(session, true, true));
        Sync(new(JournalPdf: true, Journal: true, Revision: 2));
        Assert.False(TripExtras.JournalExport(session, false, true));
        Assert.False(TripExtras.JournalExport(session, true, false));
        Assert.True(TripExtras.JournalExport(session, true, true));
        session.Clear();
        Assert.False(TripExtras.JournalExport(session, true, true));
    }

    [Theory]
    [InlineData("success")]
    [InlineData("disabled")]
    [InlineData("trip")]
    [InlineData("session")]
    [InlineData("expired")]
    [InlineData("cancelled")]
    public async Task Csv_return_is_single_use_and_rechecks_scope_access_and_flag(string change)
    {
        await LoginAsync();
        var pending = new PendingExpenseAction(session);
        Sync(new(ExpensesCsv: true, Revision: 1));
        pending.Remember(Scope, "export");
        switch (change)
        {
            case "disabled":
                Sync(new(Revision: 2));
                Sync(new(ExpensesCsv: true, Revision: 3));
                break;
            case "trip": session.MarkTripConfigured(Guid.NewGuid()); break;
            case "session": session.Clear(); await LoginAsync(); Sync(new(ExpensesCsv: true, Revision: 2)); break;
            case "expired": Sync(new(ExpensesCsv: true, Revision: 2), -1); break;
        }
        Assert.Equal(change == "success" ? "export" : null, await pending.TakeAsync(Scope, change != "cancelled", UnexpectedRefresh));
        Assert.Null(await pending.TakeAsync(Scope, true, UnexpectedRefresh));
    }

    private static Task<bool> UnexpectedRefresh() => throw new InvalidOperationException();

    [Theory]
    [InlineData("enabled")]
    [InlineData("disabled")]
    [InlineData("offline")]
    [InlineData("changed")]
    public async Task Csv_return_after_redemption_consults_the_new_session_once(string result)
    {
        await session.SaveAsync(new(user, "extras@example.test", "Test", false, "local", trip,
            AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: capabilities));
        Sync(new(ExpensesCsv: true, Revision: 1));
        var pending = new PendingExpenseAction(session);
        pending.Remember(Scope, "export");
        await LoginAsync();
        int calls = 0;
        var action = await pending.TakeAsync(Scope, true, () =>
        {
            calls++;
            if (result == "offline") return Task.FromResult(false);
            Sync(new(ExpensesCsv: result != "disabled", Revision: 2));
            if (result == "changed") session.MarkTripConfigured(Guid.NewGuid());
            return Task.FromResult(true);
        });
        Assert.Equal(1, calls);
        Assert.Equal(result == "enabled" ? "export" : null, action);
        Assert.Null(await pending.TakeAsync(Scope, true, UnexpectedRefresh));
    }

    [Fact]
    public async Task Disabling_csv_leaves_the_premium_breakdown_available()
    {
        await LoginAsync();
        var pending = new PendingExpenseAction(session);
        pending.Remember(Scope, "export");
        Assert.Null(await pending.TakeAsync(Scope, true, UnexpectedRefresh));
        pending.Remember(Scope, "breakdown");
        Assert.Null(await pending.TakeAsync(Scope, false, UnexpectedRefresh));
        pending.Remember(Scope, "breakdown");
        Assert.Equal("breakdown", await pending.TakeAsync(Scope, true, UnexpectedRefresh));
    }

    public void Dispose() => session.Clear();
}
