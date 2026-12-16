using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Api.Data;

public static class DatabaseSeeder
{
    private static readonly Guid JapanDestinationId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static async Task SeedAsync(
        TravelCompanionDbContext dbContext,
        IPasswordHasher<AppUser> passwordHasher,
        IPasswordHasher<BuilderAccessGrant>? builderPinHasher = null,
        string? builderDemoPin = null,
        string? builderDemoCustomerName = null)
    {
        _ = passwordHasher;

        var japan = await EnsureJapanDestinationAsync(dbContext);
        await EnsureFreePreviewAccountAsync(dbContext);
        await EnsureFreeMapCitiesAsync(dbContext, japan.Id);
        await EnsureBuilderDemoAccessAsync(
            dbContext,
            japan.Id,
            builderPinHasher,
            builderDemoPin,
            builderDemoCustomerName);
        await BackfillTripDayPlansAsync(dbContext);
        await dbContext.SaveChangesAsync();
    }

    private static async Task EnsureBuilderDemoAccessAsync(
        TravelCompanionDbContext dbContext,
        Guid destinationId,
        IPasswordHasher<BuilderAccessGrant>? pinHasher,
        string? pin,
        string? customerName)
    {
        const string demoEmail = "builder-demo@travelcompanion.local";
        if (pinHasher is null || string.IsNullOrWhiteSpace(pin))
        {
            return;
        }

        pin = pin.Trim();
        if (pin.Length is not (4 or 6) || pin == "0000" || pin.Any(character => !char.IsAsciiDigit(character)))
        {
            throw new InvalidOperationException("BuilderDemo:Pin must contain 4 or 6 digits and cannot be 0000.");
        }

        if (await dbContext.AppUsers.AnyAsync(user => user.Email == demoEmail))
        {
            return;
        }

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Email = demoEmail,
            DisplayName = string.IsNullOrWhiteSpace(customerName) ? "Builder Demo" : customerName.Trim(),
            PasswordHash = string.Empty,
            MustChangePassword = false
        };
        var grant = new BuilderAccessGrant
        {
            Id = Guid.NewGuid(),
            AppUserId = user.Id,
            AppUser = user,
            DestinationId = destinationId,
            PinHash = string.Empty,
            OrderReference = "initial-test-access"
        };
        grant.PinHash = pinHasher.HashPassword(grant, pin);
        dbContext.AppUsers.Add(user);
        dbContext.BuilderAccessGrants.Add(grant);
    }

    private static async Task EnsureFreePreviewAccountAsync(TravelCompanionDbContext dbContext)
    {
        if (await dbContext.AppUsers.AnyAsync(user => user.Email == FreePreviewAccountService.AccountEmail))
        {
            return;
        }

        dbContext.AppUsers.Add(new AppUser
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
            Email = FreePreviewAccountService.AccountEmail,
            DisplayName = "YUKU Preview",
            PasswordHash = string.Empty,
            MustChangePassword = false
        });
    }

    private static async Task EnsureFreeMapCitiesAsync(
        TravelCompanionDbContext dbContext,
        Guid destinationId)
    {
        var definitions = new[]
        {
            new FreeMapCityDefinition("tokyo", "Tokyo", 35.681236m, 139.767125m, 1, 30m),
            new FreeMapCityDefinition("kyoto", "Kyoto", 35.003700m, 135.768800m, 2, 18m),
            new FreeMapCityDefinition("osaka", "Osaka", 34.668700m, 135.501300m, 3, 20m)
        };

        var existing = await dbContext.FreeMapCities
            .Where(city => city.DestinationId == destinationId)
            .ToListAsync();
        foreach (var definition in definitions)
        {
            if (existing.Any(city => city.CitySlug == definition.Slug))
            {
                continue;
            }

            dbContext.FreeMapCities.Add(new FreeMapCity
            {
                Id = Guid.NewGuid(),
                DestinationId = destinationId,
                CitySlug = definition.Slug,
                DisplayName = definition.Name,
                CenterLatitude = definition.Latitude,
                CenterLongitude = definition.Longitude,
                FreeRadiusKm = 2m,
                CoverageRadiusKm = definition.CoverageRadiusKm,
                SortOrder = definition.SortOrder,
                IsEnabled = true
            });
        }
    }

    private static async Task<Destination> EnsureJapanDestinationAsync(TravelCompanionDbContext dbContext)
    {
        var destination = await dbContext.Destinations
            .FirstOrDefaultAsync(existing => existing.Slug == "japon");
        if (destination is null)
        {
            destination = new Destination
            {
                Id = JapanDestinationId,
                Name = "Japon",
                Slug = "japon",
                Country = "Japan",
                TimeZoneId = "Asia/Tokyo",
                HeroImageUrl = "https://images.unsplash.com/photo-1542051841857-5f90071e7989",
                ShortDescription = "Tokyo, Kyoto y Osaka con recomendaciones reales de YUKU Japan."
            };
            dbContext.Destinations.Add(destination);
            return destination;
        }

        destination.Name = string.IsNullOrWhiteSpace(destination.Name) ? "Japon" : destination.Name;
        destination.Country = string.IsNullOrWhiteSpace(destination.Country) ? "Japan" : destination.Country;
        destination.TimeZoneId = string.IsNullOrWhiteSpace(destination.TimeZoneId)
            ? "Asia/Tokyo"
            : destination.TimeZoneId;
        destination.ShortDescription = "Tokyo, Kyoto y Osaka con recomendaciones reales de YUKU Japan.";
        return destination;
    }

    private static async Task BackfillTripDayPlansAsync(TravelCompanionDbContext dbContext)
    {
        var trips = await dbContext.Trips
            .Include(trip => trip.DayPlans)
            .Include(trip => trip.Reservations)
            .Where(trip => trip.PublicationStatus == TripPublicationStatus.Published
                && !trip.DayPlans.Any())
            .ToListAsync();
        foreach (var trip in trips)
        {
            if (dbContext.Entry(trip).State == EntityState.Deleted)
            {
                continue;
            }

            var dayNumber = 1;
            for (var date = trip.StartsOn; date <= trip.EndsOn; date = date.AddDays(1))
            {
                var dayItems = trip.Reservations
                    .Where(item => item.Date == date)
                    .OrderBy(item => item.StartsAt)
                    .ToList();
                var lodging = trip.Reservations
                    .Where(item => item.Type == ReservationType.Lodging
                        && item.Date <= date
                        && (item.EndsOn ?? item.Date) >= date)
                    .OrderByDescending(item => item.Date)
                    .FirstOrDefault();
                var day = new TripDayPlan
                {
                    Id = Guid.NewGuid(),
                    TripId = trip.Id,
                    Date = date,
                    DayNumber = dayNumber++,
                    City = dayItems.Select(item => item.City).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                        ?? lodging?.City
                        ?? string.Empty,
                    HotelBase = lodging?.LocationName ?? string.Empty,
                    BaseLatitude = lodging?.Latitude,
                    BaseLongitude = lodging?.Longitude
                };
                dbContext.TripDayPlans.Add(day);
                foreach (var period in TripPlanPeriods.All)
                {
                    var periodItems = dayItems
                        .Where(item => TripPlanPeriods.Resolve(item.StartsAt).Key == period.Key)
                        .ToList();
                    var block = new TripDayBlock
                    {
                        Id = Guid.NewGuid(),
                        TripDayPlanId = day.Id,
                        PeriodKey = period.Key,
                        SortOrder = period.SortOrder,
                        CuratedDescription = periodItems
                            .Select(item => ExtractLegacyDescription(item.Notes))
                            .FirstOrDefault(value => value.Length > 0) ?? string.Empty,
                        AutofillEnabled = periodItems.Count == 0
                    };
                    dbContext.TripDayBlocks.Add(block);
                    foreach (var item in periodItems)
                    {
                        item.TripDayBlockId = block.Id;
                    }
                }
            }
        }
    }

    private static string ExtractLegacyDescription(string notes)
    {
        const string prefix = "Descripcion:";
        var index = notes.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return string.Empty;
        }

        var value = notes[(index + prefix.Length)..];
        var separator = value.IndexOf(" | ", StringComparison.Ordinal);
        return (separator >= 0 ? value[..separator] : value).Trim();
    }

    private sealed record FreeMapCityDefinition(
        string Slug,
        string Name,
        decimal Latitude,
        decimal Longitude,
        int SortOrder,
        decimal CoverageRadiusKm);
}
