using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Tests.PaywallViewModelContextTests;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class AnalyticsConsentRaceTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Theory]
    [InlineData("read")]
    [InlineData("write")]
    [InlineData("token")]
    [InlineData("sending")]
    public async Task Withdrawal_invalidates_a_batch_even_after_a_later_opt_in(string stage)
    {
        await using var f = await Fixture.CreateAsync();
        var cache = new OfflineCacheService();
        var consent = new AnalyticsConsentService(f.Session);
        using var queue = new ProductAnalyticsQueueService(f.Api, f.Session, cache, consent);
        f.Api.UpdateConsent = (_, _, _) => Task.FromResult(true);
        Assert.True(await queue.SetConsentAsync(true));
        var entered = Signal();
        var release = Signal();
        var sent = new List<Guid>();
        var cancelled = false;
        async Task Pause()
        {
            if (entered.TrySetResult()) await release.Task.WaitAsync(Limit);
        }

        if (stage == "read") cache.BeforeRead = Pause;
        if (stage == "write") cache.BeforeSave = Pause;
        if (stage == "token") SecureStorage.Default.BeforeGet = _ => Pause();
        f.Api.SendBatch = async (_, events, ct) =>
        {
            if (stage == "sending") await Pause();
            if (ct.IsCancellationRequested)
            {
                cancelled = true;
                ct.ThrowIfCancellationRequested();
            }
            sent.AddRange(events.Select(e => e.EventId));
            return true;
        };
        var original = queue.EnqueueAndFlushAsync(Event());
        Task<bool> withdrawal;
        try
        {
            await entered.Task.WaitAsync(Limit);
            withdrawal = queue.SetConsentAsync(false);
            Assert.False(consent.IsGranted);
        }
        finally { release.TrySetResult(); }
        await original.WaitAsync(Limit);
        Assert.True(await withdrawal.WaitAsync(Limit));
        Assert.Equal(stage == "sending", cancelled);
        Assert.Empty(sent);
        Assert.Empty(cache.Entries);

        Assert.True(await queue.SetConsentAsync(true));
        var next = Event();
        await queue.EnqueueAndFlushAsync(next);
        Assert.Equal(next.EventId, Assert.Single(sent));
    }

    [Fact]
    public async Task A_delayed_opt_in_cannot_win_over_a_subsequent_withdrawal()
    {
        await using var f = await Fixture.CreateAsync();
        var consent = new AnalyticsConsentService(f.Session);
        using var queue = new ProductAnalyticsQueueService(f.Api, f.Session, new(), consent);
        var entered = Signal();
        var release = Signal();
        var updates = new List<bool>();
        f.Api.UpdateConsent = async (_, granted, _) =>
        {
            updates.Add(granted);
            if (granted)
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(Limit);
            }
            return true;
        };
        var grant = queue.SetConsentAsync(true);
        Task<bool> withdrawal;
        try
        {
            await entered.Task.WaitAsync(Limit);
            Assert.False(consent.IsGranted);
            withdrawal = queue.SetConsentAsync(false);
            Assert.True(consent.WithdrawalPending);
        }
        finally { release.TrySetResult(); }
        Assert.False(await grant.WaitAsync(Limit));
        Assert.True(await withdrawal.WaitAsync(Limit));
        Assert.Equal([true, false], updates);
        Assert.False(consent.WithdrawalPending);
        Assert.False(consent.IsGranted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Switching_accounts_during_token_read_or_PUT_preserves_the_original_withdrawal(bool afterSend)
    {
        await using var f = await Fixture.CreateAsync();
        var consent = new AnalyticsConsentService(f.Session);
        using var queue = new ProductAnalyticsQueueService(f.Api, f.Session, new(), consent);
        var entered = Signal();
        var release = Signal();
        var tokens = new List<string>();
        async Task Pause()
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(Limit);
        }
        if (!afterSend) SecureStorage.Default.BeforeGet = _ => Pause();
        f.Api.UpdateConsent = async (token, _, _) =>
        {
            tokens.Add(token);
            if (afterSend) await Pause();
            return true;
        };
        var withdrawal = queue.SetConsentAsync(false);
        try
        {
            await entered.Task.WaitAsync(Limit);
            await f.ChangeContextAsync(true);
        }
        finally { release.TrySetResult(); }
        Assert.False(await withdrawal.WaitAsync(Limit));
        Assert.False(consent.WithdrawalPending);
        if (afterSend) Assert.Equal(f.Initial.Token, Assert.Single(tokens));
        else Assert.Empty(tokens);
        await f.Session.SaveAsync(f.Initial with { Token = "returning" });
        Assert.True(consent.WithdrawalPending);
        await queue.RetryWithdrawalAsync();
        Assert.Equal("returning", tokens.Last());
        Assert.False(consent.WithdrawalPending);
        Assert.False(consent.IsGranted);
    }

    [Fact]
    public async Task Reconnect_retries_a_lost_ack_once_and_does_not_grant_on_a_positive_GET()
    {
        await using var f = await Fixture.CreateAsync();
        var consent = new AnalyticsConsentService(f.Session);
        using var queue = new ProductAnalyticsQueueService(f.Api, f.Session, new(), consent);
        var updates = new List<bool>();
        f.Api.UpdateConsent = (_, granted, _) =>
        {
            updates.Add(granted);
            if (updates.Count == 1) throw new TaskCanceledException("Lost response");
            return Task.FromResult(true);
        };
        queue.Start();
        queue.Start();
        Assert.False(await queue.SetConsentAsync(false));
        Assert.True(consent.WithdrawalPending);
        Connectivity.Current.Notify(NetworkAccess.Internet);
        Assert.False(consent.WithdrawalPending);
        Connectivity.Current.Notify(NetworkAccess.Internet);
        Assert.Equal([false, false], updates);
        var account = f.CreateAccount();
        f.Api.FetchAccount = _ => Task.FromResult<TravelerAccountDto?>(new(f.Initial.UserId, f.Initial.Email, true, [], true));
        await account.LoadAccountCommand.ExecuteAsync(null);
        Assert.False(account.BehaviorAnalyticsEnabled);
        Assert.False(consent.IsGranted);
        Assert.True(await queue.SetConsentAsync(true));
        Assert.True(consent.IsGranted);
    }

    private static ProductAnalyticsEventDto Event() =>
        new(Guid.NewGuid(), "route_viewed", DateTimeOffset.UtcNow, "test", null, null, null, null, true);
}
