using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Tests.PaywallViewModelContextTests;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AccountViewModelContextTests
{
    [Fact]
    public async Task Current_trip_opens_without_switching_and_a_failed_second_profile_never_displays_the_first()
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var account = Account(fixture.Initial, Trip(fixture.Initial.TripId!.Value));
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(account with
            { Trips = [Trip(Guid.NewGuid()), .. account.Trips] });
        await screen.Model.LoadAccountCommand.ExecuteAsync(null);
        Assert.Equal(2, screen.Model.Trips.Count);
        Assert.Equal(fixture.Initial.TripId, screen.Model.CurrentTrip?.TripId);
        await screen.Model.OpenCurrentTripCommand.ExecuteAsync(null);
        Assert.Equal("//main/schedule", Assert.Single(screen.App.Navigations).Route);
        await fixture.ChangeContextAsync(true);
        await screen.Model.OpenCurrentTripCommand.ExecuteAsync(null);
        Assert.Single(screen.App.Navigations);
        fixture.Api.FetchAccount = _ => throw new InvalidOperationException("offline");
        await screen.Model.LoadAccountCommand.ExecuteAsync(null);
        Assert.True(screen.Model.HasError);
        Assert.Empty(screen.Model.Email);
        Assert.Empty(screen.Model.Trips);
        Assert.False(screen.Model.HasCurrentTrip);
        Assert.False(screen.Model.HasNoTrips);
    }

    [Fact]
    public async Task Empty_account_distinguishes_no_trips_from_loading_and_rejects_late_delete_confirmation()
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        Assert.False(screen.Model.HasNoTrips);
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(
            Account(fixture.Initial, Trip(Guid.NewGuid())) with { Trips = [] });
        await screen.Model.LoadAccountCommand.ExecuteAsync(null);
        Assert.True(screen.Model.HasNoTrips);
        Assert.False(screen.Model.HasCurrentTrip);
        var gate = new Gate();
        screen.App.Confirm = async () => { await gate.WaitAsync(); return true; };
        await gate.RunAsync(screen.Model.DeleteAccountCommand.ExecuteAsync(null), () => fixture.ChangeContextAsync(true));
        Assert.False(screen.Model.HasError);
        Assert.True(fixture.Session.HasSession);
        Assert.Empty(screen.App.Navigations);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Account_data_consent_and_errors_belong_to_the_requesting_session(bool switchOwner, bool fail)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with { EmailVerified = false });
        var screen = new Screen(fixture);
        var gate = new Gate();
        fixture.Api.FetchAccount = async token =>
        {
            await gate.WaitAsync();
            if (fail) throw new InvalidOperationException("account unavailable");
            return Account(fixture.Initial, Trip(fixture.Initial.TripId!.Value));
        };

        await gate.RunAsync(screen.Model.LoadAccountCommand.ExecuteAsync(null), async () =>
        {
            if (!switchOwner) return;
            await LogoutAsync(fixture);
            await fixture.ChangeContextAsync(true);
        });

        var publish = !switchOwner && !fail;
        Assert.Equal(publish ? fixture.Initial.Email : string.Empty, screen.Model.Email);
        Assert.Equal(publish, screen.Model.EmailVerified);
        Assert.Equal(publish, screen.Model.BehaviorAnalyticsEnabled);
        Assert.Equal(publish, screen.Consent.IsGranted);
        if (publish) Assert.True(Assert.Single(screen.Model.Trips).IsCurrent);
        else Assert.Empty(screen.Model.Trips);
        if (fail && !switchOwner) Assert.Equal("account unavailable", screen.Model.ErrorMessage);
        else Assert.False(screen.Model.HasError);
        Assert.False(screen.Model.IsBusy);
    }

    [Theory]
    [InlineData("current")]
    [InlineData("other-trip")]
    [InlineData("same-login-new-version")]
    [InlineData("same-user-signed-back-in")]
    public async Task Selection_requires_the_original_context_even_when_user_and_trip_still_match(string change)
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var gate = new Gate();
        var selected = fixture.Initial with { TripId = Guid.NewGuid(), Token = "selected-token" };
        Guid? requested = null;
        fixture.Api.SelectTrip = async trip =>
        {
            requested = trip;
            await gate.WaitAsync();
            return selected;
        };
        var item = AccountTripItem.From(Trip(selected.TripId!.Value), false);
        var expected = selected;
        await gate.RunAsync(screen.Model.SelectTripCommand.ExecuteAsync(item), async () =>
        {
            if (change == "current") return;
            if (change == "same-user-signed-back-in") await LogoutAsync(fixture);
            expected = fixture.Initial with
            {
                TripId = change == "other-trip" ? Guid.NewGuid() : fixture.Initial.TripId,
                Token = "new-context-token"
            };
            await fixture.Session.SaveAsync(expected);
        });

        Assert.Equal(selected.TripId, requested);
        await screen.AssertSessionAsync(expected, change == "current");
        if (change == "current")
            Assert.Equal("//main/schedule", Assert.Single(screen.App.Navigations).Route);
        else Assert.Empty(screen.App.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Selection_never_adopts_an_unrequested_user_or_trip(bool wrongUser)
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var item = AccountTripItem.From(Trip(Guid.NewGuid()), false);
        fixture.Api.SelectTrip = trip => Task.FromResult<AuthSessionDto?>(fixture.Initial with
        {
            UserId = wrongUser ? Guid.NewGuid() : fixture.Initial.UserId,
            TripId = wrongUser ? trip : Guid.NewGuid(),
            Token = "invalid-response-token"
        });

        await screen.Model.SelectTripCommand.ExecuteAsync(item);

        Assert.Equal(1, fixture.Api.SelectTripRequests);
        await screen.AssertSessionAsync(fixture.Initial, false, allowError: true);
        Assert.Empty(screen.App.Navigations);
    }

    [Theory]
    [InlineData(true, "current")]
    [InlineData(false, "current")]
    [InlineData(true, "response")]
    [InlineData(false, "response")]
    [InlineData(true, "confirmation")]
    public async Task Archive_refreshes_only_the_original_account_and_rotates_only_the_active_trip(
        bool activeTrip, string changeAt)
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var gate = new Gate();
        var trip = Trip(activeTrip ? fixture.Initial.TripId!.Value : Guid.NewGuid());
        var updated = activeTrip ? fixture.Initial with
        {
            TripId = null, Token = "archive-token", AccessMode = SessionAccessMode.FreeMapPreview,
            ExperienceMode = ExperienceMode.FreePreview
        } : fixture.Initial;
        screen.App.Confirm = async () =>
        {
            if (changeAt == "confirmation") await gate.WaitAsync();
            return true;
        };
        var archived = new List<Guid>();
        fixture.Api.ArchiveTrip = async (_, id) =>
        {
            archived.Add(id);
            if (changeAt != "confirmation") await gate.WaitAsync();
            return updated;
        };
        var refresh = new List<string>();
        fixture.Api.FetchAccount = token =>
        {
            refresh.Add(token);
            return Task.FromResult<TravelerAccountDto?>(Account(updated, trip with { IsArchived = true }));
        };
        var expected = updated;
        var current = changeAt == "current";
        var operation = screen.Model.ArchiveTripCommand.ExecuteAsync(AccountTripItem.From(trip, activeTrip));
        await gate.RunAsync(operation, async () =>
        {
            if (!current) expected = await fixture.ChangeContextAsync(changeAt == "confirmation");
        });

        if (changeAt == "confirmation") Assert.Empty(archived);
        else Assert.Equal(trip.TripId, Assert.Single(archived));
        await screen.AssertSessionAsync(expected, activeTrip && current);
        Assert.Empty(screen.App.Navigations);
        if (current)
        {
            Assert.Equal(updated.Token, Assert.Single(refresh));
            Assert.True(Assert.Single(screen.Model.Trips).IsArchived);
        }
        else
        {
            Assert.Empty(refresh);
            Assert.Empty(screen.Model.Trips);
        }
    }

    [Theory]
    [InlineData("current")]
    [InlineData("otp")]
    [InlineData("response")]
    public async Task Verification_stops_after_reentry_and_refreshes_with_the_replacement_token_only_if_current(
        string changeAt)
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Session.SaveAsync(fixture.Initial with { EmailVerified = false });
        var screen = new Screen(fixture);
        var gate = new Gate();
        var verified = fixture.Initial with { Email = "verified@example.test", Token = "verified-token" };
        var prompts = 0;
        screen.App.Prompt = async _ =>
        {
            if (++prompts == 1) return verified.Email;
            if (changeAt == "otp") await gate.WaitAsync();
            return "123456";
        };
        var attempts = new List<string>();
        fixture.Api.VerifyEmail = async email =>
        {
            attempts.Add(email);
            if (changeAt != "otp") await gate.WaitAsync();
            return verified;
        };
        var refresh = new List<string>();
        fixture.Api.FetchAccount = token =>
        {
            refresh.Add(token);
            return Task.FromResult<TravelerAccountDto?>(Account(verified, Trip(verified.TripId!.Value)));
        };
        var previous = MauiProgram.Services;
        using var services = new ServiceCollection()
            .AddSingleton(new JournalStore(new(), fixture.Session, fixture.Api))
            .AddSingleton(new ExpenseStore(new(), fixture.Session, fixture.Api))
            .AddSingleton(new DayPlannerStore(new(), fixture.Session))
            .BuildServiceProvider();
        var expected = verified;
        var current = changeAt == "current";
        try
        {
            MauiProgram.Services = services;
            await gate.RunAsync(screen.Model.VerifyEmailCommand.ExecuteAsync(null), async () =>
            {
                if (current) return;
                await LogoutAsync(fixture);
                expected = await fixture.ChangeContextAsync(true);
            });
        }
        finally { MauiProgram.Services = previous; }

        if (changeAt == "otp") Assert.Empty(attempts);
        else Assert.Equal(verified.Email, Assert.Single(attempts));
        await screen.AssertSessionAsync(expected, current);
        Assert.Empty(screen.App.Navigations);
        Assert.Equal(current, screen.Model.EmailVerified);
        Assert.Equal(current ? verified.Email : string.Empty, screen.Model.Email);
        if (current)
        {
            Assert.Equal(verified.Token, Assert.Single(refresh));
            Assert.True(Assert.Single(screen.Model.Trips).IsCurrent);
        }
        else
        {
            Assert.Empty(refresh);
            Assert.Empty(screen.Model.Trips);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancellation_or_logout_during_encrypted_selection_write_stops_publication(bool signOut)
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var gate = new Gate();
        var trip = Trip(Guid.NewGuid());
        fixture.Api.SelectTrip = id => Task.FromResult<AuthSessionDto?>(fixture.Initial with
            { TripId = id, Token = "staged-selection" });
        SecureStorage.Default.BeforeSet = (_, token) => token == "staged-selection" ? gate.WaitAsync() : Task.CompletedTask;
        var operation = screen.Model.SelectTripCommand.ExecuteAsync(AccountTripItem.From(trip, false));
        await gate.RunAsync(operation, async () =>
        {
            if (signOut) await LogoutAsync(fixture);
            else screen.Model.CancelLoading();
        });

        Assert.Equal(!signOut, fixture.Session.HasSession);
        Assert.Equal(signOut ? null : fixture.Initial.Token, await fixture.Session.GetTokenAsync());
        Assert.Equal(0, screen.App.SessionTabUpdates);
        Assert.Empty(screen.App.Navigations);
        Assert.False(screen.Model.HasError);
    }

    [Fact]
    public async Task Selection_cannot_navigate_if_publication_observer_changes_version_with_the_same_trip()
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var trip = Trip(Guid.NewGuid());
        fixture.Api.SelectTrip = id => Task.FromResult<AuthSessionDto?>(fixture.Initial with
            { TripId = id, Token = "published" });
        void ChangeVersion(object? sender, EventArgs args) => fixture.Session.MarkTripConfigured(trip.TripId);
        fixture.Session.StateChanged += ChangeVersion;
        try { await screen.Model.SelectTripCommand.ExecuteAsync(AccountTripItem.From(trip, false)); }
        finally { fixture.Session.StateChanged -= ChangeVersion; }
        Assert.Equal("published", await fixture.Session.GetTokenAsync());
        Assert.Equal(trip.TripId, fixture.Session.CurrentTripId);
        Assert.Equal(0, screen.App.SessionTabUpdates);
        Assert.Empty(screen.App.Navigations);
    }

    [Fact]
    public async Task Late_profile_refresh_after_archiving_the_active_trip_cannot_update_the_page()
    {
        await using var fixture = await Fixture.CreateAsync();
        var screen = new Screen(fixture);
        var gate = new Gate();
        var original = Trip(fixture.Initial.TripId!.Value);
        var archived = fixture.Initial with { TripId = null, Token = "archived" };
        screen.App.Confirm = () => Task.FromResult(true);
        fixture.Api.ArchiveTrip = (_, _) => Task.FromResult<AuthSessionDto?>(archived);
        fixture.Api.FetchAccount = async token =>
        {
            Assert.Equal(archived.Token, token);
            await gate.WaitAsync();
            return Account(archived, original with { IsArchived = true });
        };
        var next = fixture.Initial with { TripId = Guid.NewGuid(), Token = "later" };
        await gate.RunAsync(screen.Model.ArchiveTripCommand.ExecuteAsync(AccountTripItem.From(original, true)),
            () => fixture.Session.SaveAsync(next));
        await screen.AssertSessionAsync(next, true);
        Assert.Empty(screen.Model.Trips);
        Assert.Empty(screen.App.Navigations);
    }

    private static Task LogoutAsync(Fixture fixture) => fixture.Session.LogoutAsync(
        fixture.Session.ContextVersion, _ => Task.CompletedTask, (_, _) => Task.CompletedTask);

    private static AccountTripDto Trip(Guid id) =>
        new(id, "Test trip", new(2027, 1, 1), new(2027, 1, 3), TrialAccessState.Paid, null, false);

    private static TravelerAccountDto Account(AuthSessionDto owner, AccountTripDto trip) =>
        new(owner.UserId, owner.Email, owner.EmailVerified, [trip], BehaviorAnalyticsConsent: true);

    private sealed class Screen
    {
        private readonly AuthSessionService sessions;
        private int resets;
        public AppShell App { get; } = new();
        public AnalyticsConsentService Consent { get; }
        public AccountViewModel Model { get; }

        public Screen(Fixture fixture)
        {
            Shell.Current = App;
            sessions = fixture.Session;
            Consent = new(sessions);
            var logout = new SessionLogoutService { Reset = () => { resets++; return Task.CompletedTask; } };
            Model = new(fixture.Api, sessions, logout, Consent, new(fixture.Api, sessions, new(), Consent),
                new(new(), sessions, fixture.Api, new(new(), sessions)), new(), fixture.Pending);
        }

        public async Task AssertSessionAsync(AuthSessionDto expected, bool replaced, bool allowError = false)
        {
            Assert.Equal(expected.UserId, sessions.CurrentUserId);
            Assert.Equal(expected.TripId, sessions.CurrentTripId);
            Assert.Equal(expected.Token, await sessions.GetTokenAsync());
            Assert.Equal(replaced ? 1 : 0, resets);
            Assert.Equal(replaced ? 1 : 0, App.SessionTabUpdates);
            if (!allowError) Assert.False(Model.HasError);
            Assert.False(Model.IsBusy);
        }
    }

    private sealed class Gate
    {
        private readonly TaskCompletionSource entered = Signal();
        private readonly TaskCompletionSource release = Signal();
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        public Task WaitAsync()
        {
            entered.TrySetResult();
            return release.Task.WaitAsync(Timeout);
        }

        public async Task RunAsync(Task operation, Func<Task> whilePaused)
        {
            try
            {
                await entered.Task.WaitAsync(Timeout);
                await whilePaused().WaitAsync(Timeout);
            }
            finally { release.TrySetResult(); }
            await operation.WaitAsync(Timeout);
        }
    }
}
