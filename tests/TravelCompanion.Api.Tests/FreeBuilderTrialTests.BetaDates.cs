using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_replacing_and_extending_the_dates_keeps_one_trip_and_its_retained_days()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var factory = new InternalTestingFactory(database.ConnectionString);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        var pin = System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
        await DatabaseSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>(),
            scope.ServiceProvider.GetRequiredService<IPasswordHasher<BuilderAccessGrant>>(), pin);
        using var client = factory.CreateClient();
        const string url = "/api/mobile/builder/setup";
        using var login = await client.PostAsJsonAsync("/api/auth/pin-login", new PinLoginRequestDto(pin));
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session!.Token);
        var start = new DateOnly(2027, 5, 10);
        Guid? tripId = null;
        var revision = 0;
        Dictionary<DateOnly, Guid> previous = [];
        foreach (var (arrival, length) in new[] { (start, 7), (new DateOnly(2027, 7, 1), 21),
                     (new DateOnly(2027, 6, 30), 22), (new DateOnly(2027, 7, 2), 14) })
        {
            var last = arrival.AddDays(length - 1);
            using var update = await client.PutAsJsonAsync(url, new SaveBuilderTripSetupRequest(
                arrival, last, "Asia/Tokyo", revision, [new("Tokyo", arrival, last, "Sakura QA")]), JsonOptions);
            update.EnsureSuccessStatusCode();
            var saved = await client.GetFromJsonAsync<BuilderTripSetupDto>(url, JsonOptions);
            Assert.NotNull(saved!.TripId);
            tripId ??= saved.TripId;
            Assert.Equal(tripId, saved.TripId);
            Assert.Equal(++revision, saved.Revision);
            var rows = await db.TripDayPlans.AsNoTracking().Include(x => x.Blocks)
                .Where(x => x.TripId == tripId).OrderBy(x => x.DayNumber).ToListAsync();
            Assert.Equal(length, rows.Count);
            for (var index = 0; index < length; index++)
            {
                var day = rows[index];
                Assert.Equal(arrival.AddDays(index), day.Date);
                Assert.Equal(index + 1, day.DayNumber);
                Assert.Equal(TripPlanPeriods.All.Count, day.Blocks.Count);
                if (previous.TryGetValue(day.Date, out var oldId)) Assert.Equal(oldId, day.Id);
            }
            previous = rows.ToDictionary(day => day.Date, day => day.Id);
        }
    }
}
