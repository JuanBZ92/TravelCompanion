using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// The same catalog can be read from Discover, bootstrap, another language or
// memory. Do not remove the traveler's schedule or personal files on a denial.
internal static class CatalogAccess
{
    private static readonly object Gate = new();
    private static string Key(Guid user, Guid? trip) => $"catalog-denied-{user:N}-{trip:N}";

    public static string Denial(Guid? user, Guid? trip) =>
        user is { } id ? Preferences.Default.Get(Key(id, trip), "") : "";

    public static async Task RecordFailureAsync(AuthSessionService session, Guid? user, Guid? trip,
        long version, string token, ApiCallStatus status)
    {
        if (status is not (ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
            || user is not { } id || session.ContextVersion != version
            || await session.GetTokenAsync().ConfigureAwait(false) != token) return;
        if (status == ApiCallStatus.Unauthorized)
        {
            session.ExpireIfCurrent(version);
            return;
        }
        lock (Gate)
        {
            if (session.HasSession && session.CurrentUserId == user && session.CurrentTripId == trip
                && session.ContextVersion == version)
                Preferences.Default.Set(Key(id, trip), Guid.NewGuid().ToString("N"));
        }
    }

    // Only a new bootstrap carries both the catalog and its authoritative grants.
    public static void Restore(Guid? user, Guid? trip, string observed)
    {
        if (user is not { } id || observed.Length == 0) return;
        lock (Gate)
            if (Denial(user, trip) == observed) Preferences.Default.Remove(Key(id, trip));
    }

    public static bool Allows(UserEntitlementsDto? grants, RecommendationDto place) =>
        ContentAccessPolicy.IsRecommendationUnlocked(grants, place.AccessLevel, place.DestinationId, place.PackageIds);

    public static UserEntitlementsDto? Active(AuthSessionService session, UserEntitlementsDto? grants, DateTimeOffset now)
    {
        if (grants is null || !session.HasSession || grants.UserId != session.CurrentUserId
            || !session.HasKnownValidAccess || session.CatalogCachePrefix.Length != 0
            || Denial(session.CurrentUserId, session.CurrentTripId).Length > 0) return null;
        return ContentAccessPolicy.ActiveAt(grants, now);
    }

    public static MobileBootstrapDto Project(AuthSessionService session, MobileBootstrapDto value, DateTimeOffset now)
    {
        var active = Active(session, value.Entitlements, now);
        if (ReferenceEquals(active, value.Entitlements)) return value;
        return value with
        {
            Entitlements = active ?? value.Entitlements with { Entitlements = [], PackageIds = [], AccessLevels = [], DestinationIds = [] },
            Recommendations = value.Recommendations.Where(place => Allows(active, place)).ToArray(),
            Packages = value.Packages.Select(package => package.IsUnlocked
                && !ContentAccessPolicy.IsPackageUnlocked(active, package.DestinationId, package.Id)
                    ? package with { IsUnlocked = false } : package).ToArray()
        };
    }
}
