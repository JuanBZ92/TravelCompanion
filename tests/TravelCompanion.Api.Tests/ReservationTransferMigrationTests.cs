using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using TravelCompanion.Api.Data;

namespace TravelCompanion.Api.Tests;

public sealed class ReservationTransferMigrationTests
{
    private const string Previous = "20261216125922_AddTravelerFavorites";
    private const string Migration = "20261217183000_AddReservationTransferAndCreationHash";

    [Fact]
    public void Transfer_migration_matches_model_and_only_adds_nullable_columns()
    {
        using var db = new TravelCompanionDbContext(new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=metadata_only").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript(Previous, Migration, MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("ALTER TABLE \"Reservations\" ADD \"CreationRequestHash\" character varying(64);", sql);
        Assert.Contains("ALTER TABLE \"Reservations\" ADD \"TransferDestinationCity\" character varying(120);", sql);
        Assert.DoesNotContain("DROP ", sql);
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_transfer_migration_preserves_existing_reservations_and_allows_legacy_nulls()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        await DayPlanTestWorld.SeedAsync(db, existing: 1);
        var original = await db.Reservations.SingleAsync();
        db.ChangeTracker.Clear();
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(Previous);
        Assert.Equal(original.Id, await db.Reservations.Select(item => item.Id).SingleAsync());
        await migrator.MigrateAsync(Migration);
        var restored = await db.Reservations.SingleAsync();
        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(original.Title, restored.Title);
        Assert.Null(restored.TransferDestinationCity);
        Assert.Null(restored.CreationRequestHash);

        restored.TransferDestinationCity = "Kyoto";
        restored.CreationRequestHash = new string('a', 64);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var updated = await db.Reservations.SingleAsync();
        Assert.Equal("Kyoto", updated.TransferDestinationCity);
        Assert.Equal(restored.CreationRequestHash, updated.CreationRequestHash);
    }
}
