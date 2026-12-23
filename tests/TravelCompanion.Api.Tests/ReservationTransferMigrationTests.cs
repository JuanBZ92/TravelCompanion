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
        // Only query fields that existed at this point in the migration history.
        var restored = await db.Reservations.Select(item => new
        {
            item.Id, item.Title, item.TransferDestinationCity, item.CreationRequestHash
        }).SingleAsync();
        Assert.Equal(original.Id, restored.Id);
        Assert.Equal(original.Title, restored.Title);
        Assert.Null(restored.TransferDestinationCity);
        Assert.Null(restored.CreationRequestHash);

        var hash = new string('a', 64);
        Assert.Equal(1, await db.Reservations.Where(item => item.Id == restored.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.TransferDestinationCity, "Kyoto")
                .SetProperty(item => item.CreationRequestHash, hash)));
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        var updated = await db.Reservations.SingleAsync();
        Assert.Equal(original.Id, updated.Id);
        Assert.Equal("Kyoto", updated.TransferDestinationCity);
        Assert.Equal(hash, updated.CreationRequestHash);
        Assert.Null(updated.CreationRevision);
    }
}
