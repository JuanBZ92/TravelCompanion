using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class PassActivationTests : IDisposable
{
    private readonly AuthSessionService _session = new();
    private readonly TravelCompanionApiClient _api = new();
    private readonly ControlledPurchaseStore _store = new();
    private readonly OfflineSyncCoordinator _sync = new();
    private readonly AppShell _shell = new();
    private readonly IServiceProvider _previousServices = MauiProgram.Services;
    private readonly ServiceProvider _services;
    private readonly Transport _transport = new();
    private readonly HttpClient _client;
    private readonly AuthSessionDto _free = new(Guid.NewGuid(), "guest@example.invalid", "Guest", false, "guest-token",
        Guid.NewGuid(), AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.SelfServiceBuilder,
        TrialAccess: new(true, TrialAccessState.Editing, null, null, 0, 0, "EUR", null));
    private int _resets, _setups;
    private string _pendingKey = "";

    public PassActivationTests()
    {
        _session.Clear();
        _client = new(_transport) { BaseAddress = new("https://synthetic.invalid/") };
        _api._httpClient = _client;
        Shell.Current = _shell;
        BuilderSetupNavigation.OnOpen = () => { _setups++; return Task.CompletedTask; };
        MauiProgram.Services = _services = new ServiceCollection().AddSingleton(_sync).BuildServiceProvider();
    }

    private AuthSessionDto Paid => _free with
    {
        Token = "paid-token", TripId = _session.CurrentTripId, AccessMode = SessionAccessMode.Builder,
        Capabilities = new(true, true, true, false, !_session.CurrentTripId.HasValue, true),
        TrialAccess = _free.TrialAccess! with { State = TrialAccessState.Paid, IsTrial = false }
    };

    private static HttpResponseMessage Reply(HttpStatusCode status, object? body = null) =>
        new(status) { Content = body is null ? new StringContent("") : JsonContent.Create(body) };
    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    private async Task<PaywallViewModel> OpenAsync(AuthSessionDto? initial = null)
    {
        if (initial is not null) await _session.SaveAsync(initial);
        _pendingKey = "pass_activation_" + _session.SyncScope;
        var logout = new SessionLogoutService { Reset = () => { _resets++; return Task.CompletedTask; } };
        var vm = new PaywallViewModel(_api, _session, logout, _store, new(), new(), new());
        await vm.LoadOfferCommand.ExecuteAsync(null);
        return vm;
    }

    private static Task Submit(PaywallViewModel vm)
    {
        vm.BeginSimulationCommand.Execute(null);
        vm.Pin = "012345";
        return vm.RedeemCodeCommand.ExecuteAsync(null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Server_confirmation_publishes_the_same_owner_and_opens_setup_only_without_a_trip(bool hasTrip)
    {
        var vm = await OpenAsync(_free with { TripId = hasTrip ? _free.TripId : null });
        var expected = Paid;
        _transport.Respond = _ => Task.FromResult(Reply(HttpStatusCode.OK, expected));
        Assert.True(vm.CanSimulate);
        Assert.True(vm.ShowPurchaseOptions);
        Assert.False(vm.CanBuy);
        Assert.False(vm.HasError);
        await Submit(vm);
        var sent = Assert.Single(_transport.Calls);
        Assert.Equal("/api/mobile/pass/redeem", sent.Path);
        Assert.True(sent.Valid);
        Assert.Equal(_free.UserId, sent.User);
        Assert.Equal(expected.TripId, sent.Trip);
        Assert.True(sent.Activation.HasValue && sent.Activation != Guid.Empty);
        Assert.Equal(expected.Token, await _session.GetTokenAsync());
        Assert.Equal(expected.UserId, _session.CurrentUserId);
        Assert.Equal(expected.TripId, _session.CurrentTripId);
        Assert.True(_session.CanCalculateRoutes);
        Assert.False(_session.IsFreeMapPreview);
        Assert.False(Preferences.Default.ContainsKey(_pendingKey));
        Assert.Equal(1, _resets);
        Assert.Equal(1, _sync.SynchronizeTriggers);
        Assert.Equal(1, _shell.SessionTabUpdates);
        Assert.Equal(hasTrip ? "//main/schedule" : "//main/map", Assert.Single(_shell.Navigations).Route);
        Assert.Equal(hasTrip ? 0 : 1, _setups);
        Assert.Empty(vm.Pin);
    }

    [Fact]
    public async Task Simulated_pass_from_expenses_returns_to_the_journal_without_replaying_exports()
    {
        var vm = await OpenAsync(_free);
        vm.SetEntryPoint(nameof(PaywallEntryPoint.Expenses));
        _transport.Respond = _ => Task.FromResult(Reply(HttpStatusCode.OK, Paid));
        await Submit(vm);
        var destination = Assert.Single(_shell.Navigations);
        Assert.Equal("//main/journal", destination.Route);
        Assert.True(Assert.IsType<bool>(Assert.Single(destination.Parameters).Value));
        Assert.True(destination.Parameters.ContainsKey("ShowExpenses"));
    }

    [Theory]
    [InlineData(PaywallEntryPoint.Today)]
    [InlineData(PaywallEntryPoint.ExplicitUpgrade)]
    [InlineData(PaywallEntryPoint.Map)]
    public async Task Pass_keeps_the_fourth_day_on_the_same_trip_and_respects_the_map_destination(PaywallEntryPoint origin)
    {
        var vm = await OpenAsync(_free);
        vm.SetEntryPoint(origin.ToString());
        var start = new DateOnly(2027, 5, 5);
        var day = start.AddDays(3);
        var trip = new TripScheduleDto(_free.TripId!.Value, "Guest", "Japan", start, start.AddDays(6), []);
        var bootstrap = new MobileBootstrapStore();
        var sync = new MobileSyncStateStore();
        var cache = new OfflineCacheService();
        var documents = new TripDocumentStore(cache, _session, _api, new ReservationDocumentLinkStore(cache, _session));
        var offline = new OfflineTripPreparationService(_session, bootstrap, _api, cache, documents, new(), sync);
        var agenda = new ScheduleViewModel(_session, offline, bootstrap, sync);
        agenda.SetOverviewForTest(trip, start, day);
        using var services = new ServiceCollection().AddSingleton(agenda).AddSingleton(_sync).BuildServiceProvider();
        MauiProgram.Services = services;
        var oldContext = _session.ContextVersion;
        _transport.Respond = _ => Task.FromResult(Reply(HttpStatusCode.OK, Paid));
        await Submit(vm);

        var destination = Assert.Single(_shell.Navigations);
        Assert.Single(_transport.Calls);
        Assert.Equal(1, _resets);
        Assert.Equal(trip.TripId, _session.CurrentTripId);
        if (origin == PaywallEntryPoint.Map)
        {
            Assert.Equal("//main/map", destination.Route);
            Assert.Empty(destination.Parameters);
            return;
        }

        Assert.Equal("//main/schedule", destination.Route);
        Assert.Equal(day, Assert.IsType<DateOnly>(destination.Parameters["InitialDate"]));
        var context = Assert.IsType<long>(destination.Parameters["PassContext"]);
        Assert.Equal(_session.ContextVersion, context);
        Assert.False(agenda.RememberPassDay(oldContext, day));
        Assert.True(agenda.RememberPassDay(context, day));
        Assert.True(agenda.HasPendingPassDay);
        Assert.Equal(day, agenda.TakePassDay(trip));
        Assert.Null(agenda.TakePassDay(trip));
    }

    [Fact]
    public async Task Free_personal_notes_and_expenses_remain_readable_and_editable_in_the_new_session()
    {
        var vm = await OpenAsync(_free);
        var cache = new OfflineCacheService();
        var journal = new JournalStore(cache, _session, _api);
        var expenses = new ExpenseStore(cache, _session, _api);
        var old = journal.Scope();
        var date = new DateOnly(2027, 5, 5);
        var visit = Guid.NewGuid();
        var note = new JournalMemory(new(visit, old.TripId, "Kyoto", "Kyoto", date, "", 0, DateTimeOffset.UtcNow));
        await journal.SaveAsync(old, note, "Guest note");
        await expenses.SaveAsync(old, new(Guid.NewGuid(), old.TripId, 1200, "JPY", date, ExpenseCategory.Accommodation,
            "Hotel", visit, "Hotel", null, null, null, "EUR", 0, false, Guid.NewGuid()), null, 0);
        _transport.Respond = _ => Task.FromResult(Reply(HttpStatusCode.OK, Paid));
        await Submit(vm);
        var current = journal.Scope();
        Assert.NotEqual(old.Version, current.Version);
        Assert.False(journal.IsCurrent(old));
        var saved = Assert.Single(await journal.ReadConfirmedLocalAsync(current));
        Assert.Equal("Guest note", saved.Text);
        var expense = Assert.Single((await expenses.ReadAsync(current)).Items);
        Assert.Equal(visit, expense.Value.ActivityId);
        Assert.Equal(date, expense.Value.Date);
        await journal.SaveAsync(current, saved, "Updated note");
        await expenses.SaveAsync(current, expense.Value with { Amount = 1600 }, null, 0);
        Assert.Equal("Updated note", Assert.Single(await journal.ReadConfirmedLocalAsync(current)).Text);
        Assert.Equal(1600, Assert.Single((await expenses.ReadAsync(current)).Items).Value.Amount);
    }

    [Theory]
    [InlineData(422, "PaywallAdminCodeInvalid")]
    [InlineData(410, "PassTrialExpired")]
    [InlineData(404, "PassSimulationDisabled")]
    [InlineData(429, "RevLoginLimit")]
    [InlineData(409, "PassActivationConflict")]
    public async Task Denied_activation_preserves_free_and_differentiates_errors(int status, string message)
    {
        var vm = await OpenAsync(_free);
        _transport.Respond = _ => Task.FromResult(Reply((HttpStatusCode)status, new { code = "activation_conflict" }));
        await Submit(vm);
        Assert.Single(_transport.Calls);
        Assert.Equal(Text(message), vm.ErrorMessage);
        Assert.Empty(vm.Pin);
        Assert.True(vm.IsEnteringPin);
        vm.CancelSimulationCommand.Execute(null);
        Assert.True(vm.ShowPurchaseOptions);
        Assert.Equal(_free.Token, await _session.GetTokenAsync());
        Assert.False(Preferences.Default.ContainsKey(_pendingKey));
        Assert.Empty(_shell.Navigations);
        Assert.Equal(0, _resets);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("trip")]
    [InlineData("access")]
    [InlineData("setup")]
    [InlineData("token")]
    public async Task Recovery_never_adopts_an_unrelated_session(string mismatch)
    {
        var vm = await OpenAsync(_free);
        var wrong = mismatch switch
        {
            "owner" => Paid with { UserId = Guid.NewGuid() },
            "trip" => Paid with { TripId = Guid.NewGuid() },
            "access" => Paid with { TrialAccess = _free.TrialAccess },
            "setup" => Paid with { Capabilities = Paid.Capabilities! with { RequiresTripSetup = true } },
            _ => Paid with { Token = _free.Token }
        };
        _transport.Respond = call => Task.FromResult(call == 1
            ? Reply(HttpStatusCode.Unauthorized) : Reply(HttpStatusCode.OK, wrong));
        await Submit(vm);
        Assert.Equal(Text("PassActivationConflict"), vm.ErrorMessage);
        Assert.Equal(_free.Token, await _session.GetTokenAsync());
        Assert.Equal(0, _resets);
        Assert.Empty(_shell.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Broken_confirmation_is_checked_once_without_login_or_a_second_redemption(bool activated)
    {
        var vm = await OpenAsync(_free);
        _transport.Respond = call => Task.FromResult(call == 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{") }
            : activated ? Reply(HttpStatusCode.OK, Paid)
                : Reply(HttpStatusCode.Conflict, new { code = "activation_unconfirmed" }));
        vm.BeginSimulationCommand.Execute(null);
        vm.Pin = "0123";
        await vm.RedeemCodeCommand.ExecuteAsync(null);
        Assert.Equal(["/api/mobile/pass/redeem", "/api/mobile/pass/recover"], _transport.Calls.Select(c => c.Path));
        Assert.All(_transport.Calls, sent => Assert.True(sent.Valid));
        Assert.Single(_transport.Calls.Select(sent => sent.Activation).Distinct());
        Assert.Equal(activated ? Paid.Token : _free.Token, await _session.GetTokenAsync());
        Assert.Equal(activated ? null : Text("PassUnconfirmed"), vm.ErrorMessage);
        Assert.Equal(!activated, Preferences.Default.ContainsKey(_pendingKey));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lost_reply_is_checked_before_any_retry_even_after_reopening(bool confirmed)
    {
        var vm = await OpenAsync(_free);
        _transport.Respond = _ => throw new HttpRequestException("offline");
        await Submit(vm);
        Assert.Equal(Text("PassRecoveryPending"), vm.ErrorMessage);
        Assert.Equal(["/api/mobile/pass/redeem", "/api/mobile/pass/recover"], _transport.Calls.Select(c => c.Path));
        Assert.Equal(_transport.Calls[0].Activation!.Value.ToString("N"), Preferences.Default.Get(_pendingKey, ""));
        vm.Leave();
        if (confirmed) _session.ExpireIfCurrent(_session.ContextVersion);
        vm = await OpenAsync();
        Assert.True(vm.CanSimulate);
        Assert.Equal(Text("PassRecoveryPending"), vm.StateText);
        _transport.Respond = call => Task.FromResult(!confirmed && call == 3
            ? Reply(HttpStatusCode.Conflict, new { code = "activation_unconfirmed" }) : Reply(HttpStatusCode.OK, Paid));
        await Submit(vm);
        Assert.Equal(confirmed ? 3 : 4, _transport.Calls.Count);
        Assert.Equal("/api/mobile/pass/recover", _transport.Calls[2].Path);
        if (!confirmed) Assert.Equal("/api/mobile/pass/redeem", _transport.Calls.Last().Path);
        Assert.All(_transport.Calls, sent => Assert.True(sent.Valid));
        Assert.Single(_transport.Calls.Select(sent => sent.Activation).Distinct());
        Assert.Equal(Paid.Token, await _session.GetTokenAsync());
        Assert.True(_session.HasKnownValidAccess);
        Assert.False(Preferences.Default.ContainsKey(_pendingKey));
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("logout")]
    [InlineData("same-owner")]
    [InlineData("secure-write")]
    public async Task Double_submit_and_late_results_do_not_overwrite_the_current_session(string stage)
    {
        var vm = await OpenAsync(_free);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var paid = Paid;
        if (stage == "secure-write")
            SecureStorage.Default.BeforeSet = async (_, _) => { entered.TrySetResult(); await resume.Task; };
        _transport.Respond = async _ =>
        {
            if (stage != "secure-write") { entered.TrySetResult(); await resume.Task; }
            return Reply(HttpStatusCode.OK, paid);
        };
        var submission = Submit(vm);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(4));
            await vm.RedeemCodeCommand.ExecuteAsync(null);
            Assert.Single(_transport.Calls);
            if (stage is "cancel" or "secure-write") vm.CancelSimulationCommand.Execute(null);
            else if (stage == "logout") _session.Clear();
            else await _session.SaveAsync(_free with { Token = "other-token" });
        }
        finally { resume.TrySetResult(); SecureStorage.Default.BeforeSet = null; }
        await submission;
        Assert.Equal(stage switch { "same-owner" => "other-token", "logout" => null, _ => _free.Token },
            await _session.GetTokenAsync());
        Assert.Empty(_shell.Navigations);
        Assert.Empty(vm.Pin);
        Assert.Equal(0, _resets);
    }

    [Fact]
    public async Task Existing_pass_opens_the_separate_login_and_never_submits_the_simulation_form()
    {
        var vm = await OpenAsync(_free);
        vm.BeginSimulationCommand.Execute(null);
        foreach (var invalid in new[] { "0000", "012", "11 22", "１２３４" })
        {
            vm.Pin = invalid;
            await vm.RedeemCodeCommand.ExecuteAsync(null);
            Assert.Empty(vm.Pin);
            Assert.True(vm.HasError);
        }
        vm.CancelSimulationCommand.Execute(null);
        await vm.ExistingPassCommand.ExecuteAsync(null);
        var route = Assert.Single(_shell.Navigations);
        Assert.Equal("pin-entry", route.Route);
        Assert.True(Assert.IsType<bool>(route.Parameters["OpenPin"]));
        Assert.Equal(_free.Token, await _session.GetTokenAsync());
        Assert.Empty(_transport.Calls);
    }

    [Fact]
    public async Task Active_pass_shows_status_instead_of_purchase_controls()
    {
        var vm = await OpenAsync(Paid);
        Assert.Equal(Text("AccountAccessPaid"), vm.StateText);
        Assert.False(vm.ShowPurchaseOptions);
        Assert.False(vm.CanSimulate);
        Assert.Empty(_transport.Calls);
    }

    public void Dispose()
    {
        _client.Dispose();
        _session.Clear();
        if (_pendingKey.Length != 0) Preferences.Default.Remove(_pendingKey);
        BuilderSetupNavigation.OnOpen = null;
        Shell.Current = new();
        MauiProgram.Services = _previousServices;
        _services.Dispose();
        Assert.Equal(0, _api.EmailCodeRequests + _api.OfferRequests + _api.PurchaseIntentRequests + _store.PurchaseCalls
            + _store.ProductCalls + _store.RestoreCalls + _store.FinishCalls);
    }

    private sealed class Transport : HttpMessageHandler
    {
        public readonly List<(string Path, Guid? User, Guid? Trip, Guid? Activation, bool Valid)> Calls = [];
        public Func<int, Task<HttpResponseMessage>> Respond { get; set; } = _ => throw new NotSupportedException();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var data = await request.Content!.ReadFromJsonAsync<RedeemTravelPassRequest>(ct);
            Calls.Add((request.RequestUri!.PathAndQuery, data!.ExpectedUserId, data.ExpectedTripId, data.ActivationId,
                data.Pin is "012345" or "0123" && request.Method == HttpMethod.Post &&
                request.Headers.Authorization is { Scheme: "Bearer", Parameter: "guest-token" }));
            return await Respond(Calls.Count);
        }
    }
}
