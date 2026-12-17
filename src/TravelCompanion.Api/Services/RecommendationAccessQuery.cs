using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Services;

internal static class RecommendationAccessQuery
{
    public static bool IsRestrictedCatalog(SessionAccessMode? mode) =>
        mode is SessionAccessMode.FreeMapPreview or SessionAccessMode.BuilderReadOnly;

    public static IQueryable<Recommendation> ForFreePreview(this IQueryable<Recommendation> query) =>
        query.Where(r => !r.IsCatalogArchived && r.IsFreePreview
            && r.AccessLevel == ContentAccessLevel.Free && !r.Packages.Any());

    public static IQueryable<Recommendation> UnlockedFor(
        this IQueryable<Recommendation> query,
        Guid destinationId,
        UserEntitlementsDto entitlements)
    {
        var hasDestinationSubscription = ContentAccessPolicy.HasDestinationSubscription(entitlements, destinationId);
        var packageIds = entitlements.PackageIds?.ToArray() ?? [];

        return query.Where(recommendation =>
            recommendation.DestinationId == destinationId
            && recommendation.AccessLevel != ContentAccessLevel.AdminOnly
            && (hasDestinationSubscription
                || (!recommendation.Packages.Any() && recommendation.AccessLevel == ContentAccessLevel.Free)
                || recommendation.Packages.Any(package => packageIds.Contains(package.Id))));
    }
}
