using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Pages.Admin;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class PostgresPinGenerationTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task First_available_pin_reads_trips_and_grants_once_each()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        // No trips or grants exist, so the first six-digit candidate is always available.
        await YukuTripSyncTests.SeedAsync(db);
        var page = new BuilderAccessModel(db, new PasswordHasher<BuilderAccessGrant>(), new UserSessionService(db))
        {
            PageContext = new PageContext { HttpContext = new DefaultHttpContext() },
            Input = new BuilderAccessModel.CreateBuilderAccessInput { CustomerName = "Test traveler" }
        };

        database.Counter.Reset();
        var result = await page.OnPostCreateAsync();
        var reads = database.Counter.Commands
            .Where(sql => sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)).ToArray();
        database.Counter.Reset();

        Assert.IsType<RedirectToPageResult>(result);
        Assert.False(string.IsNullOrWhiteSpace(db.BuilderAccessGrants.Local.Single().PinHash));
        // One destination lookup in the page and two availability checks in GenerateUniquePinAsync.
        Assert.Equal(3, reads.Length);
        Assert.Equal(1, reads.Count(sql => sql.Contains("FROM \"Trips\"", StringComparison.Ordinal)));
        Assert.Equal(1, reads.Count(sql => sql.Contains("FROM \"BuilderAccessGrants\"", StringComparison.Ordinal)));
    }
}
