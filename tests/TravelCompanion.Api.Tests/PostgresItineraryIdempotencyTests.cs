using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Npgsql;
using System.Security.Cryptography;
using System.Text;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class PostgresItineraryIdempotencyTests
{
    [PostgresFact]
    public async Task Concurrent_otp_verification_consumes_the_code_once()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("TRAVELCOMPANION_TEST_POSTGRES")!;
        var schema = $"tc_otp_{Guid.NewGuid():N}";
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { SearchPath = schema };
        await using var administrationConnection = new NpgsqlConnection(baseConnectionString);
        await administrationConnection.OpenAsync();
        await using (var createSchema = administrationConnection.CreateCommand())
        {
            createSchema.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await createSchema.ExecuteNonQueryAsync();
        }

        try
        {
            var dbOptions = new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseNpgsql(builder.ConnectionString, provider => provider.EnableRetryOnFailure()).Options;
            const string email = "otp-concurrency@example.test";
            const string code = "123456";
            const string secret = "postgres-otp-secret";
            await using (var setup = new TravelCompanionDbContext(dbOptions))
            {
                await setup.Database.MigrateAsync();
                setup.AppUsers.Add(new AppUser
                {
                    Id = Guid.NewGuid(), Email = email, DisplayName = "OTP test", EmailVerified = false
                });
                using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
                setup.EmailVerificationChallenges.Add(new EmailVerificationChallenge
                {
                    Id = Guid.NewGuid(), Email = email,
                    CodeHash = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{email}:{code}"))),
                    RequestIpHash = "postgres", CreatedAtUtc = DateTimeOffset.UtcNow,
                    ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(10),
                    ResendAvailableAtUtc = DateTimeOffset.UtcNow
                });
                await setup.SaveChangesAsync();
            }

            async Task<bool> VerifyAsync()
            {
                try
                {
                    await using var context = new TravelCompanionDbContext(dbOptions);
                    var service = new EmailAccountService(context, new UserSessionService(context),
                        new NoOpEmailSender(), Microsoft.Extensions.Options.Options.Create(new EmailVerificationOptions { HashSecret = secret }));
                    await service.VerifyCodeAsync(new DefaultHttpContext(), new(email, code), default);
                    return true;
                }
                catch (InvalidOperationException exception) when (exception.Message == "El código no es válido o ha caducado.")
                {
                    return false;
                }
            }

            var results = await Task.WhenAll(VerifyAsync(), VerifyAsync());
            Assert.Single(results, item => item);
            await using var verification = new TravelCompanionDbContext(dbOptions);
            Assert.NotNull((await verification.EmailVerificationChallenges.SingleAsync()).ConsumedAtUtc);
            Assert.Equal(1, await verification.AppUserSessions.CountAsync(item => item.RevokedAt == null));
        }
        finally
        {
            await using var dropSchema = administrationConnection.CreateCommand();
            dropSchema.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Concurrent_assistant_reservations_cannot_exceed_the_trial_limit()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("TRAVELCOMPANION_TEST_POSTGRES")!;
        var schema = $"tc_quota_{Guid.NewGuid():N}";
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { SearchPath = schema };
        await using var administrationConnection = new NpgsqlConnection(baseConnectionString);
        await administrationConnection.OpenAsync();
        await using (var createSchema = administrationConnection.CreateCommand())
        {
            createSchema.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await createSchema.ExecuteNonQueryAsync();
        }

        try
        {
            var dbOptions = new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseNpgsql(builder.ConnectionString, provider => provider.EnableRetryOnFailure()).Options;
            var userId = Guid.NewGuid();
            var tripId = Guid.NewGuid();
            var grantId = Guid.NewGuid();
            await using (var setup = new TravelCompanionDbContext(dbOptions))
            {
                await setup.Database.MigrateAsync();
                var destinationId = Guid.NewGuid();
                setup.Destinations.Add(new Destination
                {
                    Id = destinationId, Name = "Japan", Slug = $"quota-{schema}", Country = "Japan",
                    HeroImageUrl = string.Empty, ShortDescription = "Quota test"
                });
                setup.AppUsers.Add(new AppUser
                {
                    Id = userId, Email = $"quota-{schema}@example.test", DisplayName = "Quota test"
                });
                setup.Trips.Add(new Trip
                {
                    Id = tripId, AppUserId = userId, DestinationId = destinationId, TravelerName = "Quota test",
                    StartsOn = DateOnly.FromDateTime(DateTime.UtcNow), EndsOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1))
                });
                setup.BuilderAccessGrants.Add(new BuilderAccessGrant
                {
                    Id = grantId, AppUserId = userId, DestinationId = destinationId, TripId = tripId,
                    IsTrial = true, Status = BuilderAccessStatus.Active, CreatedAtUtc = DateTimeOffset.UtcNow,
                    TrialEditingExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(30),
                    TrialDraftExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(30)
                });
                await setup.SaveChangesAsync();
            }

            async Task<bool> ReserveAsync(int index)
            {
                try
                {
                    await using var context = new TravelCompanionDbContext(dbOptions);
                    var service = new AssistantUsageService(context,
                        Microsoft.Extensions.Options.Options.Create(new FreePreviewOptions { AssistantRequestLimit = 3 }),
                        Microsoft.Extensions.Options.Options.Create(new StorePurchaseOptions { DailyAssistantLimit = 30 }));
                    await service.ReserveAsync(userId, tripId, $"parallel-{index}", default);
                    return true;
                }
                catch (Exception exception) when (exception is TrialUpgradeRequiredException or DbUpdateException or PostgresException)
                {
                    return false;
                }
            }

            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(ReserveAsync));
            Assert.Equal(3, results.Count(item => item));
            await using var verification = new TravelCompanionDbContext(dbOptions);
            Assert.Equal(3, await verification.AssistantUsageLeases.CountAsync(item =>
                item.BuilderAccessGrantId == grantId && item.CancelledAtUtc == null && item.CompletedAtUtc == null));
        }
        finally
        {
            await using var dropSchema = administrationConnection.CreateCommand();
            dropSchema.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Travel_schema_contains_versions_but_no_catalog_tables()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("TRAVELCOMPANION_TEST_POSTGRES")!;
        var schema = $"tc_versions_{Guid.NewGuid():N}";
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString) { SearchPath = schema };
        await using var administrationConnection = new NpgsqlConnection(baseConnectionString);
        await administrationConnection.OpenAsync();
        await using (var createSchema = administrationConnection.CreateCommand())
        {
            createSchema.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await createSchema.ExecuteNonQueryAsync();
        }

        try
        {
            var options = new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseNpgsql(builder.ConnectionString, provider => provider.EnableRetryOnFailure()).Options;
            await using var db = new TravelCompanionDbContext(options);
            await db.Database.MigrateAsync();
            var destination = new Destination
            {
                Id = Guid.NewGuid(), Name = "Japan", Slug = $"versions-{schema}", Country = "Japan",
                HeroImageUrl = string.Empty, ShortDescription = "Version trigger test"
            };
            db.Destinations.Add(destination);
            await db.SaveChangesAsync();
            var catalogScope = MobileDataVersionScopes.Catalog(destination.Id);
            Assert.True(await db.MobileDataVersions.AnyAsync(item => item.Scope == catalogScope));
            var catalogs = await db.Database.SqlQueryRaw<string>("""
                SELECT table_name AS "Value" FROM information_schema.tables
                WHERE table_schema = current_schema() AND table_name IN
                ('Recommendations', 'RecommendationTravelPackages', 'YukuCatalogVersions', 'YukuCatalogPlaceVersions')
                """).ToListAsync();
            Assert.Empty(catalogs);
        }
        finally
        {
            await using var dropSchema = administrationConnection.CreateCommand();
            dropSchema.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Concurrent_retries_commit_one_reservation_and_one_analytics_signal()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("TRAVELCOMPANION_TEST_POSTGRES")!;

        var schema = $"tc_test_{Guid.NewGuid():N}";
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            SearchPath = schema
        };

        await using var administrationConnection = new NpgsqlConnection(baseConnectionString);
        await administrationConnection.OpenAsync();
        await using (var createSchema = administrationConnection.CreateCommand())
        {
            createSchema.CommandText = $"CREATE SCHEMA \"{schema}\"";
            await createSchema.ExecuteNonQueryAsync();
        }

        try
        {
            var options = new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseNpgsql(builder.ConnectionString, provider => provider.EnableRetryOnFailure())
                .Options;

            Guid userId;
            Guid tripId;
            Guid recommendationId;
            await using (var setup = new TravelCompanionDbContext(options))
            {
                await setup.Database.MigrateAsync();
                userId = Guid.NewGuid();
                tripId = Guid.NewGuid();
                recommendationId = PlaceSelection.IdFor("ChIJconcurrent");
                var destinationId = Guid.NewGuid();
                setup.Destinations.Add(new Destination
                {
                    Id = destinationId,
                    Name = "Japan",
                    Slug = "japon",
                    Country = "Japan",
                    HeroImageUrl = string.Empty,
                    ShortDescription = "PostgreSQL integration test"
                });
                setup.AppUsers.Add(new AppUser
                {
                    Id = userId,
                    Email = $"postgres-{schema}@example.test",
                    DisplayName = "PostgreSQL Test",
                    MustChangePassword = false
                });
                setup.Trips.Add(new Trip
                {
                    Id = tripId,
                    AppUserId = userId,
                    DestinationId = destinationId,
                    TravelerName = "PostgreSQL Test",
                    StartsOn = new DateOnly(2026, 10, 1),
                    EndsOn = new DateOnly(2026, 10, 3),
                    PublicationStatus = TripPublicationStatus.Published
                });
                await setup.SaveChangesAsync();
            }

            var mutationId = Guid.NewGuid();
            var request = new SaveItineraryItemRequest(
                recommendationId,
                new DateOnly(2026, 10, 2),
                new TimeOnly(12, 0),
                null,
                mutationId, ExpectedTripId: tripId);

            async Task<SaveItineraryItemResponse> SaveAsync()
            {
                await using var context = new TravelCompanionDbContext(options);
                var user = await context.AppUsers
                    .AsNoTracking()
                    .Include(existing => existing.Entitlements)
                    .SingleAsync(existing => existing.Id == userId);
                return await new ItineraryService(context, placeSource: new SyntheticPlaces(
                    new YukuCatalogItem("ChIJconcurrent", "Concurrent ramen", "Tokyo", "restaurant", 35.6762m, 139.6503m)))
                    .SaveItineraryItemAsync(user, request, CancellationToken.None);
            }

            var results = await Task.WhenAll(SaveAsync(), SaveAsync());

            Assert.All(results, result => Assert.True(result.Saved, result.Message));
            Assert.Equal(results[0].Item?.Id, results[1].Item?.Id);
            await using var verification = new TravelCompanionDbContext(options);
            Assert.Equal(1, await verification.Reservations.CountAsync(existing =>
                existing.TripId == tripId && existing.ClientMutationId == mutationId));
            Assert.Equal(1, await verification.RecommendationInteractionSignals.CountAsync(existing =>
                existing.TripId == tripId && existing.RecommendationId == recommendationId));
            Assert.Equal(1, (await verification.Trips.SingleAsync(existing => existing.Id == tripId)).PlanRevision);
        }
        finally
        {
            await using var dropSchema = administrationConnection.CreateCommand();
            dropSchema.CommandText = $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE";
            await dropSchema.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Concurrent_distinct_saves_check_the_locked_revision_and_leave_other_trips_available()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        var a = fixture.First with { ExpectedRevision = 0 };
        var b = fixture.Second with { ExpectedRevision = 0 };
        SaveItineraryItemResponse? first = null, second = null;
        await fixture.RunBlockedAsync(
            async (db, ct) => first = await fixture.SaveAsync(db, a, ct),
            async (db, ct) => second = await fixture.SaveAsync(db, b, ct),
            async ct =>
            {
                await using var other = fixture.OpenWriter();
                var independent = await fixture.SaveAsync(other, a with { ExpectedTripId = fixture.OtherTripId }, ct);
                Assert.True(independent.Saved);
                Assert.Equal(1, independent.Revision);
            });

        var results = new[] { first!, second! };
        var winner = Assert.Single(results, item => item.Saved);
        var conflict = Assert.Single(results, item => !item.Saved);
        Assert.Null(conflict.Item);
        Assert.All(results, item => Assert.Equal(1, item.Revision));
        var request = first!.Saved ? a : b;
        await using var verify = database.Open();
        var reservation = await verify.Reservations.SingleAsync(item => item.TripId == fixture.TripId);
        Assert.Equal(winner.Item!.Id, reservation.Id);
        Assert.Equal(request.ClientMutationId, reservation.ClientMutationId);
        Assert.Equal(request.RecommendationId, (await verify.RecommendationInteractionSignals
            .SingleAsync(item => item.TripId == fixture.TripId)).RecommendationId);
        Assert.Equal(1, (await verify.Trips.SingleAsync(item => item.Id == fixture.TripId)).PlanRevision);
        Assert.Equal(1, (await verify.Trips.SingleAsync(item => item.Id == fixture.OtherTripId)).PlanRevision);
    }

    [PostgresFact]
    public async Task Concurrent_distinct_saves_without_expected_revision_advance_twice()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        SaveItineraryItemResponse? first = null, second = null;
        await fixture.RunBlockedAsync(
            async (db, ct) => first = await fixture.SaveAsync(db, fixture.First, ct),
            async (db, ct) => second = await fixture.SaveAsync(db, fixture.Second, ct));
        Assert.True(first!.Saved && second!.Saved);
        Assert.Equal(new int?[] { 1, 2 }, new[] { first.Revision, second!.Revision }.Order());

        await using var verify = database.Open();
        Assert.Equal(2, (await verify.Trips.SingleAsync(item => item.Id == fixture.TripId)).PlanRevision);
        Assert.Equal(new[] { fixture.First.ClientMutationId, fixture.Second.ClientMutationId }.Order(),
            (await verify.Reservations.Select(item => item.ClientMutationId).ToListAsync()).Order());
        Assert.Equal(new[] { fixture.First.RecommendationId, fixture.Second.RecommendationId }.Order(),
            (await verify.RecommendationInteractionSignals.Select(item => item.RecommendationId).ToListAsync()).Order());
    }

    [PostgresFact]
    public async Task Lost_acknowledgement_and_replacement_replay_preserve_identity_and_reject_another_owner()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        var create = fixture.First with { ExpectedRevision = 0 };
        // Keep the original revision tracked in a context without EnableRetryOnFailure.
        await using var retry = database.Open();
        var stale = await retry.Trips.Include(item => item.Reservations).SingleAsync(item => item.Id == fixture.TripId);
        Assert.Equal(0, stale.PlanRevision);
        await using (var original = fixture.OpenWriter())
            _ = await fixture.SaveAsync(original, create, default);
        await using (var check = database.Open())
            Assert.Equal(create.ClientMutationId, (await check.Reservations.SingleAsync()).ClientMutationId);
        var replay = await fixture.SaveAsync(retry, create, default);
        Assert.True(replay.Saved);
        Assert.Equal(1, replay.Revision);
        var replacement = fixture.Second with
        {
            ExpectedRevision = 1, ReplaceReservationId = replay.Item!.Id, ExpectedRecommendationId = create.RecommendationId
        };
        await using (var original = fixture.OpenWriter())
            _ = await fixture.SaveAsync(original, replacement, default);
        await using (var check = database.Open())
            Assert.Equal(replacement.ClientMutationId, (await check.Reservations.SingleAsync()).ClientMutationId);
        var replaced = await fixture.SaveAsync(retry, replacement, default);
        Assert.True(replaced.Saved);
        Assert.Equal(2, replaced.Revision);
        Assert.Equal(replay.Item.Id, replaced.Item!.Id);
        Assert.Equal(replacement.RecommendationId, replaced.Item.RecommendationId);
        var denied = await new ItineraryService(retry, placeSource: ItineraryRace.Places)
            .SaveItineraryItemAsync(fixture.Stranger, replacement, default);
        Assert.False(denied.Saved);
        Assert.Null(denied.Item);
        await using var verify = database.Open();
        var saved = await verify.Reservations.SingleAsync();
        Assert.Equal(replacement.ClientMutationId, saved.ClientMutationId);
        Assert.Equal(replay.Item.Id, saved.Id);
        Assert.Equal(2, await verify.RecommendationInteractionSignals.CountAsync());
        Assert.Equal(2, (await verify.Trips.SingleAsync(item => item.Id == fixture.TripId)).PlanRevision);
    }

    [PostgresFact]
    public async Task Concurrent_editor_delete_and_assistant_save_cannot_both_claim_the_same_revision()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        await using var setup = fixture.OpenWriter();
        var original = await fixture.SaveAsync(setup, fixture.First, default);
        var (_, token) = await new UserSessionService(setup).CreateSessionAsync(fixture.Owner,
            tripId: fixture.TripId, accessMode: SessionAccessMode.Builder);
        var deleted = false;
        SaveItineraryItemResponse? assistant = null;
        await fixture.RunBlockedAsync(
            async (db, ct) => assistant = await fixture.SaveAsync(db, fixture.Second with { ExpectedRevision = 1 }, ct),
            async (db, ct) =>
            {
                var http = new DefaultHttpContext();
                http.Request.Headers.Authorization = $"Bearer {token}";
                var editor = new TravelerItineraryService(db, new TravelerAccessService(new UserSessionService(db)));
                try
                {
                    var result = await editor.DeleteAsync(http, original.Item!.Id, 1, ct);
                    Assert.Equal(2, result.Revision);
                    Assert.Equal(original.Item.Id, result.DeletedItemId);
                    deleted = true;
                }
                catch (BuilderRevisionConflictException conflict) { Assert.Equal(2, conflict.CurrentRevision); }
            });
        Assert.NotEqual(deleted, assistant!.Saved);
        Assert.Equal(2, assistant.Revision);
        await using var verify = database.Open();
        Assert.Equal(2, (await verify.Trips.SingleAsync(item => item.Id == fixture.TripId)).PlanRevision);
        Assert.Equal(deleted ? 0 : 2, await verify.Reservations.CountAsync());
        Assert.Equal(deleted ? 1 : 2, await verify.RecommendationInteractionSignals.CountAsync());
    }

    [PostgresFact]
    public async Task Cancellation_while_waiting_for_the_trip_does_not_commit_a_partial_write()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        using var cancel = new CancellationTokenSource();
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await fixture.RunBlockedAsync(
            async (db, ct) =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, cancel.Token);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.SaveAsync(db, fixture.First, linked.Token));
                stopped.SetResult();
            },
            async (db, ct) => Assert.True((await fixture.SaveAsync(db, fixture.Second, ct)).Saved),
            async ct =>
            {
                cancel.Cancel();
                await stopped.Task.WaitAsync(ct);
            });
        await using var verify = database.Open();
        Assert.Equal(fixture.Second.ClientMutationId, (await verify.Reservations.SingleAsync()).ClientMutationId);
        Assert.Equal(fixture.Second.RecommendationId, (await verify.RecommendationInteractionSignals.SingleAsync()).RecommendationId);
        Assert.Equal(1, (await verify.Trips.SingleAsync(item => item.Id == fixture.TripId)).PlanRevision);
    }

    [PostgresFact]
    public async Task Permission_revoked_while_waiting_for_the_trip_prevents_both_mutations()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        var fixture = new ItineraryRace(database);
        await fixture.SeedAsync();
        await using var setup = fixture.OpenWriter();
        var (_, token) = await new UserSessionService(setup).CreateSessionAsync(fixture.Owner,
            tripId: fixture.TripId, accessMode: SessionAccessMode.Builder);
        async Task Save(TravelCompanionDbContext db, SaveItineraryItemRequest request, CancellationToken ct)
        {
            var http = new DefaultHttpContext();
            http.Request.Headers.Authorization = $"Bearer {token}";
            var sessions = new UserSessionService(db);
            var access = new TravelerAccessService(sessions);
            Assert.True((await access.GetAsync(http, ct))!.Capabilities.CanEditItinerary);
            var result = await new ItineraryService(db, placeSource: ItineraryRace.Places)
                .SaveItineraryItemAsync(fixture.Owner, request, ct, refresh =>
                {
                    sessions.InvalidateRequestCache(http);
                    return access.GetAsync(http, refresh);
                });
            Assert.False(result.Saved);
        }
        await fixture.RunBlockedAsync((db, ct) => Save(db, fixture.First, ct),
            (db, ct) => Save(db, fixture.Second, ct),
            async ct => await new UserSessionService(setup).RevokeUserSessionsAsync(fixture.Owner.Id, ct));
        Assert.False(await setup.Reservations.AnyAsync());
        Assert.False(await setup.RecommendationInteractionSignals.AnyAsync());
        Assert.Equal(0, (await setup.Trips.SingleAsync(x => x.Id == fixture.TripId)).PlanRevision);
    }

    private sealed class ItineraryRace(PerformanceDatabase database)
    {
        public static readonly SyntheticPlaces Places = new(
            new YukuCatalogItem("ChIJtestfirst", "First", "City", "restaurant", 1m, 1m),
            new YukuCatalogItem("ChIJtestsecond", "Second", "City", "restaurant", 2m, 2m));
        public readonly AppUser Owner = new() { Id = Guid.NewGuid(), Email = "owner@example.test", DisplayName = "Owner", MustChangePassword = false };
        public readonly AppUser Stranger = new() { Id = Guid.NewGuid(), Email = "other@example.test", DisplayName = "Other" };
        public Guid TripId { get; } = Guid.NewGuid();
        public Guid OtherTripId { get; } = Guid.NewGuid();
        public SaveItineraryItemRequest First { get; private set; } = null!;
        public SaveItineraryItemRequest Second { get; private set; } = null!;

        public async Task SeedAsync()
        {
            var date = new DateOnly(2026, 10, 2);
            First = new(PlaceSelection.IdFor("ChIJtestfirst"), date, new(9, 0), null, Guid.NewGuid(), ExpectedTripId: TripId);
            Second = new(PlaceSelection.IdFor("ChIJtestsecond"), date, new(16, 0), null, Guid.NewGuid(), ExpectedTripId: TripId);
            var destination = new Destination
            {
                Id = Guid.NewGuid(), Slug = "japon", Name = "Test", Country = "Test", HeroImageUrl = "", ShortDescription = ""
            };
            Trip TripFor(Guid id) => new()
            {
                Id = id, AppUserId = Owner.Id, DestinationId = destination.Id, TravelerName = Owner.DisplayName,
                StartsOn = date, EndsOn = date, PublicationStatus = TripPublicationStatus.Published,
                ExperienceMode = ExperienceMode.SelfServiceBuilder
            };
            await using var db = database.Open();
            db.AddRange(Owner, Stranger, destination, TripFor(TripId), TripFor(OtherTripId), new BuilderAccessGrant
            {
                Id = Guid.NewGuid(), TripId = TripId, AppUserId = Owner.Id, DestinationId = destination.Id
            });
            await db.SaveChangesAsync();
        }

        public TravelCompanionDbContext OpenWriter() => new(new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseNpgsql(database.ConnectionString, provider => provider.EnableRetryOnFailure()).Options);

        public Task<SaveItineraryItemResponse> SaveAsync(TravelCompanionDbContext db, SaveItineraryItemRequest request,
            CancellationToken ct) => new ItineraryService(db, placeSource: Places).SaveItineraryItemAsync(Owner, request, ct);

        public async Task RunBlockedAsync(Func<TravelCompanionDbContext, CancellationToken, Task> first,
            Func<TravelCompanionDbContext, CancellationToken, Task> second, Func<CancellationToken, Task>? whileBlocked = null)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var ct = timeout.Token;
            await using var one = OpenWriter();
            await using var two = OpenWriter();
            await one.Database.OpenConnectionAsync(ct);
            await two.Database.OpenConnectionAsync(ct);
            await using var blocker = new NpgsqlConnection(database.ConnectionString);
            await blocker.OpenAsync(ct);
            await using var transaction = await blocker.BeginTransactionAsync(ct);
            await using var hold = new NpgsqlCommand("""SELECT 1 FROM "Trips" WHERE "Id" = @id FOR UPDATE""", blocker, transaction);
            hold.Parameters.AddWithValue("id", TripId);
            Assert.Equal(1, await hold.ExecuteScalarAsync(ct));
            var a = first(one, ct);
            var b = second(two, ct);
            try
            {
                // Wait for the two specific backend processes, not for an assumed scheduling delay.
                await using var blocked = new NpgsqlCommand(
                    "SELECT cardinality(pg_blocking_pids(@a)) > 0 AND cardinality(pg_blocking_pids(@b)) > 0", blocker, transaction);
                blocked.Parameters.AddWithValue("a", ((NpgsqlConnection)one.Database.GetDbConnection()).ProcessID);
                blocked.Parameters.AddWithValue("b", ((NpgsqlConnection)two.Database.GetDbConnection()).ProcessID);
                while (await blocked.ExecuteScalarAsync(ct) is not true)
                {
                    Assert.False(a.IsCompleted || b.IsCompleted, "A writer returned before both reached the trip lock.");
                    await Task.Delay(20, ct);
                }
                if (whileBlocked is not null) await whileBlocked(ct);
            }
            finally
            {
                await transaction.RollbackAsync();
                await Task.WhenAll(a, b);
            }
        }
    }

    public sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TRAVELCOMPANION_TEST_POSTGRES")))
            {
                Skip = "Set TRAVELCOMPANION_TEST_POSTGRES to run the real PostgreSQL concurrency test.";
            }
        }
    }

    private sealed class NoOpEmailSender : ITransactionalEmailSender
    {
        public Task SendVerificationCodeAsync(string email, string code, string locale, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
