using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Data;

// Credentials are provided by the operator of an isolated test database.
// Neither the normal demo nor a subsequent restart issues, rotates or displays them.
internal static class InternalBetaAccounts
{
    private static readonly string[] Aliases = ["V7", "V14", "V21", "Control"];

    public static async Task SeedAsync(TravelCompanionDbContext db, IPasswordHasher<BuilderAccessGrant> hasher,
        IConfiguration configuration, string environment)
    {
        var pins = configuration.GetSection("InternalTesting:BetaPins");
        if (!pins.Exists()) return;

        var urls = configuration["urls"]?.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (!configuration.GetValue<bool>("InternalTesting:Enabled") || environment != "InternalReview"
            || urls is not { Length: > 0 } || urls.Any(url => !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https") || uri.Host is not ("127.0.0.1" or "localhost" or "[::1]")
                || uri.UserInfo.Length != 0)
            || configuration.GetSection("Kestrel:Endpoints").Exists())
            throw new InvalidOperationException("Synthetic beta access requires a loopback-only InternalReview host.");

        await SeedPinsAsync(db, hasher, configuration, pins);
    }

    // Called after validating the isolated HTTPS profile, and only from --migrate.
    public static Task SeedRemoteAsync(TravelCompanionDbContext db, IPasswordHasher<BuilderAccessGrant> hasher,
        IConfiguration configuration) =>
        SeedPinsAsync(db, hasher, configuration, configuration.GetSection("BetaTesting:Pins"));

    private static async Task SeedPinsAsync(TravelCompanionDbContext db, IPasswordHasher<BuilderAccessGrant> hasher,
        IConfiguration configuration, IConfigurationSection pins)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (configuration.GetValue<bool>("BuilderDemo:Enabled") && configuration["BuilderDemo:Pin"] is { } demoPin)
            seen.Add(demoPin.Trim());
        if (pins.GetChildren().Count() != Aliases.Length || Aliases.Any(alias =>
                pins[alias] is not { Length: 6 } pin || !pin.All(char.IsAsciiDigit)
                || pin == configuration["FreePreview:Pin"] || !seen.Add(pin)))
            throw new InvalidOperationException("Supply distinct six-digit synthetic credentials for V7, V14, V21 and Control.");

        var destinationId = await db.Destinations.Where(d => d.Slug == "japon").Select(d => d.Id).SingleAsync();
        foreach (var alias in Aliases)
        {
            var email = $"beta-{alias.ToLowerInvariant()}@example.test";
            var reference = $"internal-beta-{alias}";
            var pin = pins[alias]!;
            var existing = await db.AppUsers.AsNoTracking().SingleOrDefaultAsync(user => user.Email == email);
            if (existing is not null)
            {
                var previous = await db.BuilderAccessGrants.AsNoTracking()
                    .SingleOrDefaultAsync(grant => grant.AppUserId == existing.Id && grant.OrderReference == reference);
                if (previous?.PinHash is null || hasher.VerifyHashedPassword(previous, previous.PinHash, pin)
                        == PasswordVerificationResult.Failed)
                    throw new InvalidOperationException("Beta account mismatch. Use a fresh local test database.");
                continue;
            }

            if (!await AccessPinAvailability.IsAvailableAsync(db, pin))
                throw new InvalidOperationException("A synthetic credential is already in use.");
            var owner = new AppUser
            {
                Id = Guid.NewGuid(), Email = email, DisplayName = $"QA {alias}",
                PasswordHash = string.Empty, MustChangePassword = false
            };
            var grant = new BuilderAccessGrant
            {
                Id = Guid.NewGuid(), AppUser = owner, AppUserId = owner.Id,
                DestinationId = destinationId, OrderReference = reference
            };
            grant.PinHash = hasher.HashPassword(grant, pin);
            db.BuilderAccessGrants.Add(grant);
        }
        await db.SaveChangesAsync();
    }
}
