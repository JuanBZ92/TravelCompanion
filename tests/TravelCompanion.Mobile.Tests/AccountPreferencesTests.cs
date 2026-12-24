using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Tests.PaywallViewModelContextTests;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AccountPreferencesTests : IDisposable
{
    private readonly string _culture = LocalizationResourceManager.Instance.CurrentCulture.Name;
    private readonly TripAppearanceMode _mode = TripAppearance.Mode;
    private readonly Shell _shell = Shell.Current;
    private readonly MobileBootstrapStore _bootstrap = new();
    private readonly MobileSyncStateStore _sync = new();
    private readonly OfflineCacheService _cache = new();
    private static readonly DateOnly Start = new(2027, 11, 4);
    private static readonly DateOnly End = new(2027, 11, 14);

    public void Dispose()
    {
        LocalizationResourceManager.Instance.SetCulture(_culture);
        TripAppearance.Mode = _mode;
        Shell.Current = _shell;
    }

    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    [Theory]
    [InlineData(SessionAccessMode.FreeMapPreview, "free-preview+synthetic@travelcompanion.system", "")]
    [InlineData(SessionAccessMode.Builder, "free-preview+synthetic@travelcompanion.system", "")]
    [InlineData(SessionAccessMode.Builder, " Free-preview@TravelCompanion.System. ", "")]
    [InlineData(SessionAccessMode.Trip, "trip-test@travelcompanion.local", "")]
    [InlineData(SessionAccessMode.Trip, "deleted+synthetic@travelcompanion.invalid", "")]
    [InlineData(SessionAccessMode.FreeMapPreview, "free-preview+synthetic@example.test", "free-preview+synthetic@example.test")]
    [InlineData(SessionAccessMode.Builder, "name@travelcompanion.system.example.test", "name@travelcompanion.system.example.test")]
    public async Task Account_email_distinguishes_reserved_domains_from_real_addresses(
        SessionAccessMode mode, string email, string displayed)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with
        {
            Email = email, EmailVerified = false, AccessMode = mode,
            TripId = mode == SessionAccessMode.FreeMapPreview ? null : fixture.Initial.TripId
        });
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(new(fixture.Initial.UserId, email, false, []));
        var account = fixture.CreateAccount();
        await account.LoadAccountCommand.ExecuteAsync(null);

        Assert.False(account.HasError);
        Assert.Equal(displayed, account.Email);
        Assert.Equal(displayed.Length > 0, account.HasEmail);
        LocalizationResourceManager.Instance.SetCulture("es");
        account.RefreshLabels();
        Assert.Equal(account.HasEmail ? "Verificar email" : "Agregar email", account.EmailActionLabel);
        LocalizationResourceManager.Instance.SetCulture("en-US");
        account.RefreshLabels();
        Assert.Equal(account.HasEmail ? "Verify email" : "Add email", account.EmailActionLabel);
#if INTERNAL_BETA || INTERNAL_TESTING
        Assert.Equal(account.HasEmail, account.CanVerifyEmail);
        Shell.Current.Prompt = _ => throw new InvalidOperationException("Unexpected verification prompt");
        await account.VerifyEmailCommand.ExecuteAsync(null);
        Assert.Equal(account.HasEmail ? Text("AccountEmailUnavailable") : null, account.ErrorMessage);
#else
        Assert.True(account.CanVerifyEmail);
#endif

        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(
            new(fixture.Initial.UserId, "verified@example.test", true, []));
        await account.LoadAccountCommand.ExecuteAsync(null);
        Assert.Equal("verified@example.test", account.Email);
        Assert.True(account.HasEmail && account.EmailVerified);
        Assert.False(account.CanVerifyEmail);
    }

    private static void Account(Fixture fixture, TrialAccessState access = TrialAccessState.Paid)
    {
        AccountTripDto trip = new(fixture.Initial.TripId!.Value, "Test traveler", Start, End, access, null, false);
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(new(fixture.Initial.UserId,
            fixture.Initial.Email, true, [trip]));
    }

    [Theory]
    [InlineData("es", " Japon ", "Japón")]
    [InlineData("en-US", "日本", "Japan")]
    [InlineData("es", "Kyoto", "Kyoto")]
    [InlineData("en-US", null, "")]
    public void Account_and_offline_preparation_share_destination_labels(string culture, string? name, string expected)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        Assert.Equal(expected, LocalizationResourceManager.Instance.DestinationLabel(name));
    }

    [Theory]
    [InlineData("es", "Japón, 4 al 14 nov", "Incluido")]
    [InlineData("en-US", "Japan, 4 to 14 Nov", "Included")]
    public async Task Card_uses_destination_and_trip_dates_not_the_account_traveler_name(
        string culture, string title, string pass)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with { DestinationName = culture == "es" ? "Japon" : "Japan" });
        Account(fixture);
        var vm = fixture.CreateAccount();
        await vm.LoadAccountCommand.ExecuteAsync(null);
        Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.True(vm.HasCurrentTrip);
        Assert.Equal(title, vm.TripTitle);
        Assert.Equal(Text("RevAccountOrganized"), vm.TripNote);
        Assert.Equal(pass, vm.PassStatus);
        Assert.Equal("Test traveler", Assert.Single(vm.Trips).Name);
        Assert.True(vm.CanOpenDocuments);
        Assert.True(vm.CanPrepareTrip);
    }

    [Theory]
    [InlineData(SessionAccessMode.FreeMapPreview, "Free", false)]
    [InlineData(SessionAccessMode.BuilderReadOnly, "Read only", true)]
    [InlineData(SessionAccessMode.Builder, "Active", true)]
    public async Task Pass_and_documents_use_live_access_and_keep_the_user_in_the_same_trip(
        SessionAccessMode mode, string expected, bool offline)
    {
        LocalizationResourceManager.Instance.SetCulture("en-US");
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with
        { AccessMode = mode, ExperienceMode = ExperienceMode.SelfServiceBuilder });
        var vm = fixture.CreateAccount();
        Assert.Equal(expected, vm.PassStatus);
        Assert.Equal(Text("RevAccountPersonal"), vm.TripNote);
        Assert.Equal(offline, vm.CanPrepareTrip);
        await vm.OpenPassCommand.ExecuteAsync(null);
        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal("pass", navigation.Route);
        Assert.Equal(PaywallEntryPoint.ExplicitUpgrade, navigation.Parameters["EntryPoint"]);
        await vm.OpenDocumentsCommand.ExecuteAsync(null);
        Assert.Equal("DocsPage", Shell.Current.Navigations[1].Route);
        Assert.Equal(fixture.Initial.TripId, fixture.Session.CurrentTripId);
        Assert.Equal(new MobileFeatureFlagsDto(), fixture.Session.Features);
    }

    [Fact]
    public async Task Current_trip_stops_reporting_paid_when_sync_switches_to_read_only()
    {
        await using var fixture = await Fixture.CreateAsync();
        var session = fixture.Initial with
        { AccessMode = SessionAccessMode.Builder, ExperienceMode = ExperienceMode.SelfServiceBuilder };
        await fixture.Session.SaveAsync(session);
        Account(fixture);
        var vm = fixture.CreateAccount();
        await vm.LoadAccountCommand.ExecuteAsync(null);
        Assert.Equal(Text("AccountAccessPaid"), Assert.Single(vm.Trips).AccessLabel);

        await fixture.Session.SaveAsync(session with { AccessMode = SessionAccessMode.BuilderReadOnly });
        vm.RefreshAccess();
        var trip = Assert.Single(vm.Trips);
        Assert.Equal(Text("AccountAccessReadOnly"), trip.AccessLabel);
        Assert.Equal(vm.PassStatus, trip.AccessLabel);
        Assert.False(trip.HasExpiry);
    }

    [Fact]
    public async Task Organized_trip_without_a_builder_grant_does_not_show_conflicting_pass_labels()
    {
        await using var fixture = await Fixture.CreateAsync();
        Account(fixture, TrialAccessState.NoAccess);
        var vm = fixture.CreateAccount();
        await vm.LoadAccountCommand.ExecuteAsync(null);
        Assert.Equal(Text("RevAccountIncluded"), vm.PassStatus);
        Assert.Equal(vm.PassStatus, Assert.Single(vm.Trips).AccessLabel);
        Assert.True(vm.CanPrepareTrip);
    }

    [Theory]
    [InlineData(TrialAccessState.Revoked)]
    [InlineData(TrialAccessState.Expired)]
    [InlineData(TrialAccessState.NoAccess)]
    public async Task Account_denial_supersedes_a_previously_read_builder_cache(TrialAccessState access)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with
        { AccessMode = SessionAccessMode.Builder, ExperienceMode = ExperienceMode.SelfServiceBuilder });
        var vm = fixture.CreateAccount();
        var offline = await PrepareAsync(fixture);
        await vm.RefreshSavedTripAsync(_bootstrap, offline, _sync);
        Assert.True(vm.CanPrepareTrip);
        Account(fixture, access);
        await vm.LoadAccountCommand.ExecuteAsync(null);
        Assert.Equal(Text("AccountAccess" + access), vm.PassStatus);
        Assert.Equal(Text("RevAccountUnavailable"), vm.LocalSaveStatus);
        Assert.False(vm.CanPrepareTrip);
        Assert.DoesNotContain("Japan,", vm.TripTitle);
    }

    [Fact]
    public async Task No_trip_does_not_invent_trip_or_storage_status_and_preserves_pass_entry()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with
        { AccessMode = SessionAccessMode.FreeMapPreview, ExperienceMode = ExperienceMode.FreePreview, TripId = null });
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(
            new(fixture.Initial.UserId, fixture.Initial.Email, true, []));
        var vm = fixture.CreateAccount();
        await vm.LoadAccountCommand.ExecuteAsync(null);
        Assert.True(vm.HasNoTrips);
        Assert.False(vm.HasCurrentTrip);
        Assert.False(vm.CanOpenDocuments);
        Assert.False(vm.CanPrepareTrip);
        Assert.Empty(vm.TripTitle);
        await vm.OpenDocumentsCommand.ExecuteAsync(null);
        Assert.Empty(Shell.Current.Navigations);
        await vm.OpenPassCommand.ExecuteAsync(null);
        Assert.Equal("pass", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task Language_relabels_current_profile_without_refetching_or_sending_messages()
    {
        await using var fixture = await Fixture.CreateAsync();
        LocalizationResourceManager.Instance.SetCulture("es");
        Account(fixture);
        var vm = fixture.CreateAccount();
        await vm.LoadAccountCommand.ExecuteAsync(null);
        fixture.Api.FetchAccount = _ => throw new InvalidOperationException("Language must be available offline");
        Assert.Equal("Cuenta", vm.PageTitle);
        Assert.Equal("Español", vm.Language);
        var publications = 0;
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.Trips)) publications++; };
        var spanishRows = vm.Trips;
        vm.ChooseLanguageCommand.Execute(null);
        Assert.True(vm.ChoosingLanguage);
        vm.ApplyLanguageCommand.Execute("en-US");
        Assert.False(vm.ChoosingLanguage);
        Assert.Equal(1, publications);
        Assert.NotSame(spanishRows, vm.Trips);
        Assert.Equal("Account", vm.PageTitle);
        Assert.Equal("English", vm.Language);
        Assert.Equal("4 to 14 Nov", vm.TripTitle.Split(", ").Last());
        Assert.Equal("Included", vm.PassStatus);
        vm.ChooseLanguageCommand.Execute(null);
        vm.CancelLanguage();
        vm.ApplyLanguageCommand.Execute("es");
        Assert.Equal("English", vm.Language);
        vm.ChooseLanguageCommand.Execute(null);
        vm.ApplyLanguageCommand.Execute("en-US");
        Assert.Equal(1, publications);
        vm.ChooseLanguageCommand.Execute(null);
        vm.ApplyLanguageCommand.Execute("es");
        Assert.Equal(2, publications);
        Assert.Equal("Español", vm.Language);
        Assert.Equal(0, fixture.Api.EmailCodeRequests);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task PIN_choice_is_explicit_and_survives_reopening_the_account()
    {
        await using var fixture = await Fixture.CreateAsync();
        var vm = fixture.CreateAccount();
        Shell.Current.SelectAction = (_, options) =>
            Task.FromResult(options.Single(item => item == Text("AccountUnlockPin")));
        await vm.ChooseUnlockMethodCommand.ExecuteAsync(null);
        Assert.Equal(DeviceUnlockMethod.Pin, fixture.Session.PreferredUnlockMethod);
        Assert.True(fixture.Session.RequiresLocalUnlock);
        Assert.Equal(Text("AccountUnlockPin"), fixture.CreateAccount().UnlockSummary);
        Assert.Equal(0, fixture.Api.EmailCodeRequests);
    }

    [Theory]
    [InlineData("Day")]
    [InlineData("Night")]
    [InlineData("Automatic")]
    public async Task Appearance_recovers_a_single_selection_after_return_and_does_not_change_session(string mode)
    {
        await using var fixture = await Fixture.CreateAsync();
        var version = fixture.Session.ContextVersion;
        TripAppearance.Mode = mode == "Automatic" ? TripAppearanceMode.Day : TripAppearanceMode.Automatic;
        var vm = fixture.CreateAccount();
        vm.SelectAppearanceCommand.Execute(mode);
        var reopened = fixture.CreateAccount();
        Assert.Equal(mode == "Automatic", reopened.Automatic);
        Assert.Equal(mode == "Day", reopened.Day);
        Assert.Equal(mode == "Night", reopened.Night);
        vm.SelectAppearanceCommand.Execute("Invalid");
        Assert.Equal(mode, TripAppearance.Mode.ToString());
        Assert.Equal(version, fixture.Session.ContextVersion);
    }

    private async Task<OfflineTripPreparationService> PrepareAsync(Fixture f)
    {
        var trip = f.Initial.TripId!.Value;
        var user = f.Initial.UserId;
        _bootstrap.Value = new(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "Japan", "japan", "JP", "", ""),
            new(user, f.Initial.Email, "Test", [], [], [], []), [], [],
            new(trip, "Test", "Japan", Start, End, [], 4));
        _sync.CachedState = new(new(true, true, true, true, false), DateTimeOffset.UtcNow.AddDays(1),
            trip, null, null, 2, 4, 3, 0, 0);
        var manifest = new OfflineTripManifest(trip, 4, DateTimeOffset.UtcNow,
            [new("itinerary", "Trip", "available")], CatalogVersion: 2, DocumentsVersion: 3);
        await _cache.SaveAsync($"offline-preparation-{user:N}-{trip:N}", manifest);
        return new(f.Session, _bootstrap, f.Api, _cache, new(_cache, f.Session, f.Api, new(_cache, f.Session)),
            new(), _sync);
    }

    [Theory]
    [InlineData("ready", "RevAccountCurrent")]
    [InlineData("missing", "RevAccountMissing")]
    [InlineData("newerSchedule", "OfflineUpdate")]
    [InlineData("newerCatalog", "OfflineUpdate")]
    [InlineData("newerDocuments", "OfflineUpdate")]
    [InlineData("missingManifest", "RevAccountSaved")]
    [InlineData("interrupted", "RevAccountPartial")]
    [InlineData("unverified", "RevAccountSaved")]
    [InlineData("wrongUser", "RevAccountMissing")]
    [InlineData("wrongTrip", "RevAccountMissing")]
    [InlineData("cacheError", "RevAccountUnavailable")]
    public async Task Phone_status_is_based_on_local_files_and_matching_cached_versions(string scenario, string label)
    {
        await using var fixture = await Fixture.CreateAsync();
        var vm = fixture.CreateAccount();
        var offline = await PrepareAsync(fixture);
        var snapshot = _bootstrap.Value!;
        switch (scenario)
        {
            case "missing": _bootstrap.Value = null; break;
            case "missingManifest": _cache.Entries.Clear(); break;
            case "interrupted":
                await _cache.SaveAsync($"offline-preparation-{fixture.Initial.UserId:N}-{fixture.Initial.TripId:N}",
                    new OfflineTripManifest(fixture.Initial.TripId!.Value, 4, DateTimeOffset.UtcNow, [], Interrupted: true));
                break;
            case "newerSchedule": _sync.CachedState = _sync.CachedState! with { ItineraryVersion = 5 }; break;
            case "newerCatalog": _sync.CachedState = _sync.CachedState! with { CatalogVersion = 7 }; break;
            case "newerDocuments": _sync.CachedState = _sync.CachedState! with { DocumentsVersion = 8 }; break;
            case "unverified": _sync.CachedState = null; break;
            case "wrongUser": _bootstrap.Value = snapshot with
                { Entitlements = snapshot.Entitlements with { UserId = Guid.NewGuid() } }; break;
            case "wrongTrip": _bootstrap.Value = snapshot with
                { Schedule = snapshot.Schedule! with { TripId = Guid.NewGuid() } }; break;
            case "cacheError": _bootstrap.ReadCached = _ => throw new IOException(); break;
        }
        await vm.RefreshSavedTripAsync(_bootstrap, offline, _sync);
        Assert.Equal(Text(label), vm.LocalSaveStatus);
        Assert.Equal(0, _bootstrap.RefreshRequests);
        if (scenario is "wrongUser" or "wrongTrip") Assert.DoesNotContain("14", vm.TripTitle);
    }

    [Fact]
    public async Task Free_status_does_not_read_paid_manifest_even_when_it_was_saved_previously()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with
            { AccessMode = SessionAccessMode.FreeMapPreview, ExperienceMode = ExperienceMode.FreePreview });
        var vm = fixture.CreateAccount();
        var offline = await PrepareAsync(fixture);
        _cache.BeforeRead = () => throw new InvalidOperationException("No paid manifest");
        await vm.RefreshSavedTripAsync(_bootstrap, offline, _sync);
        Assert.Equal(Text("RevAccountCurrent"), vm.LocalSaveStatus);
        Assert.Equal(0, _cache.Reads);
        Assert.False(vm.CanPrepareTrip);
    }

    [Theory]
    [InlineData("logout")]
    [InlineData("trip")]
    [InlineData("owner")]
    [InlineData("expired")]
    public async Task A_late_local_snapshot_must_not_appear_after_access_changes(string change)
    {
        await using var fixture = await Fixture.CreateAsync();
        var vm = fixture.CreateAccount();
        var offline = await PrepareAsync(fixture);
        var gate = Signal();
        _bootstrap.ReadCached = async _ => { await gate.Task; return new(_bootstrap.Value!, DateTimeOffset.UtcNow); };
        var read = vm.RefreshSavedTripAsync(_bootstrap, offline, _sync);
        if (change == "logout") fixture.Session.Clear();
        else if (change == "expired") fixture.Session.ApplySyncState(_sync.CachedState! with
            { AccessExpiresAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1) });
        else await fixture.ChangeContextAsync(change == "owner");
        vm.RefreshAccess();
        gate.SetResult();
        await read;
        Assert.DoesNotContain("14", vm.TripTitle);
        Assert.NotEqual(Text("RevAccountCurrent"), vm.LocalSaveStatus);
        Assert.Empty(vm.Trips);
        if (change == "expired") Assert.Equal(Text("AccountAccessExpired"), vm.PassStatus);
    }

    [Fact]
    public async Task Stale_language_choice_and_delete_confirmation_do_not_apply_to_a_new_account()
    {
        await using var fixture = await Fixture.CreateAsync();
        LocalizationResourceManager.Instance.SetCulture("es");
        var vm = fixture.CreateAccount();
        vm.ChooseLanguageCommand.Execute(null);
        await fixture.ChangeContextAsync(true);
        vm.ApplyLanguageCommand.Execute("en-US");
        Assert.False(vm.ChoosingLanguage);
        Assert.Equal("Español", vm.Language);
        vm.RefreshAccess();
        Shell.Current.Confirm = async () => { await fixture.ChangeContextAsync(true); return true; };
        await vm.DeleteAccountCommand.ExecuteAsync(null);
        Assert.False(vm.HasError);
        Assert.True(fixture.Session.HasSession);
    }

    [Fact]
    public async Task Logout_delegates_to_the_shell_only_for_the_visible_account()
    {
        await using var fixture = await Fixture.CreateAsync();
        var shell = new AppShell();
        Shell.Current = shell;
        var vm = fixture.CreateAccount();
        await vm.SignOutCommand.ExecuteAsync(null);
        Assert.Equal(1, shell.SignOutRequests);
        await fixture.ChangeContextAsync(true);
        await vm.SignOutCommand.ExecuteAsync(null);
        await vm.OpenPassCommand.ExecuteAsync(null);
        await vm.OpenDocumentsCommand.ExecuteAsync(null);
        Assert.Equal(1, shell.SignOutRequests);
        Assert.Empty(shell.Navigations);
    }
}
