using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class PostgresAccountVerificationTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Account_commit_cannot_outlive_revocation_or_issue_a_partial_session()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        const string address = "first-link@example.test";
        var mail = new CapturedMail();
        Guid owner;
        string original;
        string token;
        Guid tripId;
        await using (var seed = database.Open())
        {
            var world = await DayPlanTestWorld.SeedAsync(seed);
            owner = world.User.Id;
            tripId = world.Trip.Id;
            original = world.User.Email;
            var sessions = new UserSessionService(seed);
            (_, token) = await sessions.CreateSessionAsync(world.User, tripId: tripId);
            await sessions.CreateSessionAsync(world.User);
            await Service(seed, mail).RequestCodeAsync(Authenticated(token), new(address), default);
        }

        // Every injected cut uses the same challenge until the transaction actually commits.
        var code = mail.Code;
        foreach (var cut in new[] { "revoke", "issue", "commit", "response" })
        {
            var options = new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseNpgsql(database.ConnectionString, pg => pg.EnableRetryOnFailure())
                .AddInterceptors(new StopAtSessionWrite(cut), new StopAtCommit(cut)).Options;
            await using (var attempt = new TravelCompanionDbContext(options))
            {
                var failure = await Assert.ThrowsAsync<OperationCanceledException>(() =>
                    Service(attempt, mail).VerifyCodeAsync(Authenticated(token), new(address, code), default));
                Assert.Equal(cut, failure.Message);
            }

            await using var read = database.Open();
            var account = await read.AppUsers.SingleAsync(x => x.Id == owner);
            var committed = cut == "response";
            Assert.Equal(committed ? address : original, account.Email);
            Assert.Equal(committed, account.EmailVerified);
            Assert.Equal(committed, (await read.EmailVerificationChallenges.SingleAsync()).ConsumedAtUtc.HasValue);
            var active = await read.AppUserSessions.Where(x => x.UserId == owner && x.RevokedAt == null).ToListAsync();
            Assert.Equal(committed ? 1 : 2, active.Count);
            Assert.Equal(committed ? 3 : 2, await read.AppUserSessions.CountAsync(x => x.UserId == owner));
            var previous = await new UserSessionService(read).GetSessionContextAsync(Authenticated(token));
            Assert.Equal(committed, previous is null);
        }

        await using var recovery = database.Open();
        var service = Service(recovery, mail);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.VerifyCodeAsync(new DefaultHttpContext(), new(address, code), default));
        await service.RequestCodeAsync(new DefaultHttpContext(), new(address), default);
        var recovered = await service.VerifyCodeAsync(new DefaultHttpContext(), new(address, mail.Code), default);
        Assert.Equal(owner, recovered.UserId);
        Assert.Equal(tripId, recovered.TripId);
        Assert.NotEqual(token, recovered.Token);
        await using var check = database.Open();
        Assert.Equal(1, await check.AppUserSessions.CountAsync(x => x.UserId == owner && x.RevokedAt == null));
        Assert.NotNull(await new UserSessionService(check).GetSessionContextAsync(Authenticated(recovered.Token)));
    }

    private static DefaultHttpContext Authenticated(string token)
    {
        var request = new DefaultHttpContext();
        request.Request.Headers.Authorization = $"Bearer {token}";
        return request;
    }

    private static EmailAccountService Service(TravelCompanionDbContext db, CapturedMail sender) =>
        new(db, new UserSessionService(db), sender,
            Microsoft.Extensions.Options.Options.Create(new EmailVerificationOptions { HashSecret = "synthetic-tests" }));

    private sealed class CapturedMail : ITransactionalEmailSender
    {
        public string Code { get; private set; } = "";
        public Task SendVerificationCodeAsync(string email, string code, string locale, CancellationToken ct)
        {
            Code = code;
            return Task.CompletedTask;
        }
    }

    private sealed class StopAtSessionWrite(string cut) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var changes = eventData.Context!.ChangeTracker.Entries<AppUserSession>();
            if (cut == "revoke" && changes.Any(x => x.State == EntityState.Modified && x.Entity.RevokedAt.HasValue)
                || cut == "issue" && changes.Any(x => x.State == EntityState.Added))
                throw new OperationCanceledException(cut);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class StopAtCommit(string cut) : DbTransactionInterceptor
    {
        public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            if (cut == "commit") throw new OperationCanceledException(cut);
            return ValueTask.FromResult(result);
        }

        public override Task TransactionCommittedAsync(DbTransaction transaction,
            TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (cut == "response") throw new OperationCanceledException(cut);
            return Task.CompletedTask;
        }
    }
}
