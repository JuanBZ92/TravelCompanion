using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

var createFeatureDemo = args.Length == 1 && args[0] == "--create-feature-demo";
var refreshPremiumDemo = args.Length == 1 && args[0] == "--refresh-premium-demo";
if (!refreshPremiumDemo && !createFeatureDemo)
{
    Console.Error.WriteLine("Usage:");
    Console.Error.WriteLine("  CatalogAdmin --refresh-premium-demo");
    Console.Error.WriteLine("  CatalogAdmin --create-feature-demo");
    return 1;
}
var connection = Environment.GetEnvironmentVariable("CATALOG_DATABASE_URL")
    ?? throw new InvalidOperationException("Set CATALOG_DATABASE_URL for the intended database; no default database is used.");
var settings = ConnectionSettings(connection);
var config = new ConfigurationBuilder().AddEnvironmentVariables().Build();
await using var pool = new PlaceDataSource(config);
var places = new SupabasePlaceSource(pool, NullLogger<SupabasePlaceSource>.Instance);
await places.ReadAsync(default);
await using var db = new TravelCompanionDbContext(new DbContextOptionsBuilder<TravelCompanionDbContext>().UseNpgsql(settings.ConnectionString).Options);
if (createFeatureDemo)
{
    Console.WriteLine($"Created feature demo: {await new FeatureDemoAccountService(db, places).CreateAsync()}; PINs 3333 (editable), 3334 (curated docs).");
    return 0;
}
await db.Database.MigrateAsync();
await DatabaseSeeder.SeedAsync(db, new PasswordHasher<AppUser>());
if (refreshPremiumDemo)
{
    var refreshed = await new PremiumDemoTripRefreshService(db, places).RefreshAsync();
    Console.WriteLine($"PIN 2222 trip {(refreshed.Created ? "created" : "updated")}: {refreshed.TripId}");
    Console.WriteLine($"{refreshed.StartsOn:yyyy-MM-dd} to {refreshed.EndsOn:yyyy-MM-dd}; {refreshed.DayCount} days, {refreshed.CityCount} cities, {refreshed.BlockCount} periods, {refreshed.ReservationCount} items.");
    return 0;
}

return 1;

static NpgsqlConnectionStringBuilder ConnectionSettings(string value)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("postgres" or "postgresql")) return new(value);
    var credentials = uri.UserInfo.Split(':', 2);
    return new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host, Port = uri.Port > 0 ? uri.Port : 5432,
        Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
        Username = Uri.UnescapeDataString(credentials[0]), Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
        SslMode = SslMode.Require
    };
}
