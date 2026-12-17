using System.Globalization;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Tests.PaywallViewModelContextTests;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AnalyticsConsentTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Earlier_account_GET_cannot_undo_a_withdrawal_in_the_same_session(bool acknowledged)
    {
        await using var fixture = await Fixture.CreateAsync();
        var (consent, _, account) = CreateServices(fixture, new());
        var profile = GrantedProfile(fixture.Initial);
        fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(profile);
        await account.LoadAccountCommand.ExecuteAsync(null);
        Assert.True(account.BehaviorAnalyticsEnabled);
        Assert.True(consent.IsGranted);

        var entered = Signal();
        var release = Signal();
        var sent = Signal();
        var updates = new List<(string Token, bool Granted)>();
        fixture.Api.FetchAccount = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
            return profile;
        };
        fixture.Api.UpdateConsent = (token, granted, _) =>
        {
            updates.Add((token, granted));
            sent.TrySetResult();
            return Task.FromResult(acknowledged);
        };
        var load = account.LoadAccountCommand.ExecuteAsync(null);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            account.BehaviorAnalyticsEnabled = false;
            Assert.False(consent.IsGranted);
            await sent.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(!acknowledged, consent.WithdrawalPending);
        }
        finally { release.TrySetResult(); }
        await load.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(account.HasError);
        Assert.False(account.BehaviorAnalyticsEnabled);
        Assert.False(consent.IsGranted);
        Assert.Equal(!acknowledged, consent.WithdrawalPending);
        Assert.Equal((fixture.Initial.Token, false), Assert.Single(updates));
    }

    [Fact]
    public async Task Offline_withdrawal_survives_restart_and_language_change_without_affecting_another_owner()
    {
        await using var fixture = await Fixture.CreateAsync();
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new("es");
            var cache = new OfflineCacheService();
            var (consent, queue, _) = CreateServices(fixture, cache);
            fixture.Api.UpdateConsent = (_, _, _) => Task.FromResult(true);
            fixture.Api.SendBatch = (_, _, _) => Task.FromResult(false);
            Assert.True(await queue.SetConsentAsync(true));
            await queue.EnqueueAndFlushAsync(Event(fixture.Initial));
            var other = await fixture.ChangeContextAsync(true);
            Assert.False(consent.IsGranted);
            Assert.True(await queue.SetConsentAsync(true));
            var retained = Event(other);
            await queue.EnqueueAndFlushAsync(retained);

            await fixture.Session.SaveAsync(fixture.Initial);
            var updates = new List<(string Token, bool Granted)>();
            var delivered = new List<(string Token, Guid EventId)>();
            fixture.Api.UpdateConsent = (token, granted, _) =>
            {
                updates.Add((token, granted));
                throw new HttpRequestException("offline");
            };
            fixture.Api.SendBatch = (token, batch, _) =>
            {
                delivered.AddRange(batch.Select(item => (token, item.EventId)));
                return Task.FromResult(true);
            };
            Assert.False(await queue.SetConsentAsync(false));
            Assert.True(consent.WithdrawalPending);
            Assert.False(consent.IsGranted);
            Assert.Equal((fixture.Initial.Token, false), Assert.Single(updates));
            await fixture.Session.SaveAsync(other);
            CultureInfo.CurrentUICulture = new("en");
            var restarted = CreateServices(fixture, cache);
            await restarted.Queue.RetryWithdrawalAsync();
            Assert.Single(updates);
            Assert.False(restarted.Consent.WithdrawalPending);
            Assert.True(restarted.Consent.IsGranted);
            await restarted.Queue.FlushAsync();
            Assert.Equal((other.Token, retained.EventId), Assert.Single(delivered));

            var returning = fixture.Initial with { Token = "returning-owner" };
            await fixture.Session.SaveAsync(returning);
            var current = CreateServices(fixture, cache);
            Assert.True(current.Consent.WithdrawalPending);
            fixture.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(GrantedProfile(returning));
            await current.Account.LoadAccountCommand.ExecuteAsync(null);
            Assert.False(current.Account.HasError);
            Assert.False(current.Account.BehaviorAnalyticsEnabled);
            Assert.False(current.Consent.IsGranted);
            Assert.False(await current.Queue.SetConsentAsync(true));
            Assert.True(current.Consent.WithdrawalPending);
            Assert.All(updates, update => Assert.False(update.Granted));
            var writes = cache.Writes;
            await current.Queue.EnqueueAndFlushAsync(Event(returning));
            await current.Queue.FlushAsync();
            Assert.Equal(writes, cache.Writes);
            Assert.Single(delivered);

            updates.Clear();
            fixture.Api.UpdateConsent = (token, granted, _) =>
            {
                updates.Add((token, granted));
                return Task.FromResult(true);
            };
            await current.Queue.RetryWithdrawalAsync();
            Assert.Equal((returning.Token, false), Assert.Single(updates));
            Assert.False(current.Consent.WithdrawalPending);
            Assert.False(current.Consent.IsGranted);
            CultureInfo.CurrentUICulture = new("es");
            var confirmed = CreateServices(fixture, cache);
            await confirmed.Account.LoadAccountCommand.ExecuteAsync(null);
            Assert.False(confirmed.Account.HasError);
            Assert.False(confirmed.Account.BehaviorAnalyticsEnabled);
            Assert.False(confirmed.Consent.IsGranted);
            await confirmed.Queue.FlushAsync();
            Assert.Single(delivered);
            Assert.True(await confirmed.Queue.SetConsentAsync(true));
            Assert.True(confirmed.Consent.IsGranted);
            Assert.Equal((returning.Token, true), updates.Last());
            var fresh = Event(returning);
            await confirmed.Queue.EnqueueAndFlushAsync(fresh);
            Assert.Collection(delivered,
                item => Assert.Equal((other.Token, retained.EventId), item),
                item => Assert.Equal((returning.Token, fresh.EventId), item));
        }
        finally { CultureInfo.CurrentUICulture = originalCulture; }
    }

    [Fact]
    public async Task Failed_purge_cannot_replay_events_from_a_previous_grant()
    {
        await using var fixture = await Fixture.CreateAsync();
        var cache = new OfflineCacheService();
        var (consent, queue, _) = CreateServices(fixture, cache);
        fixture.Api.UpdateConsent = (_, _, _) => Task.FromResult(true);
        fixture.Api.SendBatch = (_, _, _) => Task.FromResult(false);
        Assert.True(await queue.SetConsentAsync(true));
        await queue.EnqueueAndFlushAsync(Event(fixture.Initial));
        Assert.NotEmpty(cache.Entries);
        var attempts = 0;
        cache.BeforeDelete = () =>
        {
            attempts++;
            throw new IOException("purge unavailable");
        };
        Assert.True(await queue.SetConsentAsync(false));
        Assert.True(attempts > 0);
        Assert.False(consent.IsGranted);
        Assert.NotEmpty(cache.Entries);

        var restarted = CreateServices(fixture, cache);
        var sent = new List<Guid>();
        fixture.Api.SendBatch = (_, batch, _) =>
        {
            sent.AddRange(batch.Select(item => item.EventId));
            return Task.FromResult(true);
        };
        Assert.True(await restarted.Queue.SetConsentAsync(true));
        await restarted.Queue.FlushAsync();
        Assert.Empty(sent);
        cache.BeforeDelete = null;
        var fresh = Event(fixture.Initial);
        await restarted.Queue.EnqueueAndFlushAsync(fresh);
        Assert.Equal(fresh.EventId, Assert.Single(sent));
    }

    private static (AnalyticsConsentService Consent, ProductAnalyticsQueueService Queue, AccountViewModel Account)
        CreateServices(Fixture fixture, OfflineCacheService cache)
    {
        var consent = new AnalyticsConsentService(fixture.Session);
        var queue = new ProductAnalyticsQueueService(fixture.Api, fixture.Session, cache, consent);
        var account = new AccountViewModel(fixture.Api, fixture.Session, new(), consent, queue,
            new(new(), fixture.Session, fixture.Api, new(new(), fixture.Session)), new(), fixture.Pending);
        return (consent, queue, account);
    }

    private static TravelerAccountDto GrantedProfile(AuthSessionDto owner) =>
        new(owner.UserId, owner.Email, owner.EmailVerified, [], BehaviorAnalyticsConsent: true);

    private static ProductAnalyticsEventDto Event(AuthSessionDto owner) =>
        new(Guid.NewGuid(), "route_viewed", DateTimeOffset.UtcNow, "test", null, null, null, owner.TripId, true);
}
