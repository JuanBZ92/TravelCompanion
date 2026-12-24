using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/mobile/places")]
public sealed class PlacesController(
    TravelCompanionDbContext dbContext,
    TravelerAccessService accessService,
    IGooglePlacesService googlePlacesService,
    IPlaceSource? placeSource = null) : ControllerBase
{
    [HttpPost("search-page")]
    public async Task<ActionResult<PagedResultDto<RecommendationDto>>> SearchPage(PlaceSearchRequest request, CancellationToken cancellationToken, [FromQuery] int page = 1)
    {
        var result = await Search(request, cancellationToken);
        if (result.Result is not OkObjectResult { Value: IReadOnlyList<RecommendationDto> places }) return result.Result!;
        const int pageSize = 10;
        var totalPages = Math.Max(1, (int)Math.Ceiling(places.Count / (double)pageSize));
        page = Math.Clamp(page, 1, totalPages);
        return Ok(new PagedResultDto<RecommendationDto>(places.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            page, pageSize, places.Count, totalPages, page > 1, page < totalPages));
    }

    [HttpPost("autocomplete")]
    public async Task<ActionResult<IReadOnlyList<PlaceSuggestionDto>>> Autocomplete(PlaceAutocompleteRequest request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access?.Capabilities.CanSearchGooglePlaces != true) return Forbid();
        if (request.AllJapan && request.Mode != PlaceAutocompleteMode.Place || request.GoogleOnly && !request.AllJapan)
            return BadRequest();
        if (request.AllJapan && !CanSearchJapan(access)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Query) || request.Query.Trim().Length < 3) return Ok(Array.Empty<PlaceSuggestionDto>());
        if (request.Query.Length > 200 || request.City?.Length > 120 || !Guid.TryParse(request.SessionToken, out _)
            || !Enum.IsDefined(request.Mode) || request.Cities?.Count > PlaceAutocompleteRequest.MaxCities
            || request.Cities?.Any(city => string.IsNullOrWhiteSpace(city) || city.Length > 120) == true)
            return BadRequest();
        var cities = (request.Cities ?? []).Append(request.City)
            .Where(city => !string.IsNullOrWhiteSpace(city)).Select(city => city!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (cities.Count > PlaceAutocompleteRequest.MaxCities) return BadRequest();

        // Even an explicit provider search must fail closed if the catalog is unavailable.
        var (_, catalog) = await GetCatalogAsync(access, cancellationToken);
        if (!request.GoogleOnly)
        {
            var matches = TravelCompanion.Shared.CatalogSearch.Suggest(
                catalog.AsEnumerable().Select(item => RecommendationPresentation.ToDto(item, locale: request.Locale)),
                request.Query, cities, request.Mode, request.AllJapan);
            if (matches.Count > 0 || (request.Mode == PlaceAutocompleteMode.Place
                && access.Session.AccessMode == TravelCompanion.Shared.SessionAccessMode.FreeMapPreview))
                return Ok(matches);
        }

        // Check every stop locally. Bound paid requests to the departure and arrival cities.
        var suggestions = new List<PlaceSuggestionDto>();
        IEnumerable<string?> externalCities = request.AllJapan ? [null] : request.Mode == PlaceAutocompleteMode.Hotel
            ? [string.IsNullOrWhiteSpace(request.City) ? cities.FirstOrDefault() : request.City.Trim()]
            : cities.Count > 1 ? [cities[0], cities[^1]] : cities.DefaultIfEmpty();
        foreach (var city in externalCities)
        {
            try
            {
                var results = await googlePlacesService.AutocompleteAsync(
                    request with { City = city, Cities = null }, cancellationToken);
                suggestions.AddRange(results.Select(item => item with { City = city }));
            }
            catch (Exception ex) when ((request.Mode == PlaceAutocompleteMode.Hotel || request.AllJapan) && !cancellationToken.IsCancellationRequested
                && ex is HotelProviderUnavailableException or HttpRequestException or OperationCanceledException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { code = request.AllJapan
                    ? "place_provider_unavailable" : "hotel_provider_unavailable" });
            }
        }
        var hidden = await HiddenPlaceIdsAsync(suggestions.Select(item => item.PlaceId),
            !access.Capabilities.CanViewFullMap, cancellationToken);
        var visible = suggestions.Where(item => !hidden.Contains(item.PlaceId)).DistinctBy(item => item.PlaceId);
        if (request.AllJapan)
            visible = visible.OrderByDescending(item => cities.Any(city =>
                item.Address.Contains(city, StringComparison.OrdinalIgnoreCase)));
        return Ok(visible.ToList());
    }

    private static bool CanSearchJapan(TravelerAccessContext access) =>
        access.Capabilities.CanSearchGooglePlaces && access.Capabilities.CanEditItinerary && access.Capabilities.CanViewFullMap
        && access.Session.AccessMode == TravelCompanion.Shared.SessionAccessMode.Builder;

    [HttpPost("details")]
    public async Task<ActionResult<RecommendationDto>> Details(PlaceDetailsRequest request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access?.Capabilities.CanSearchGooglePlaces != true) return Forbid();
        if (request.ForActivity && !CanSearchJapan(access)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.PlaceId) || request.PlaceId.Length > 256
            || request.PlaceId.TrimStart().StartsWith("yuku:", StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParse(request.SessionToken, out _)) return BadRequest();
        if ((await HiddenPlaceIdsAsync([request.PlaceId], !access.Capabilities.CanViewFullMap, cancellationToken)).Count > 0)
            return NotFound();
        var now = DateTimeOffset.UtcNow;
        var destinationId = await GetDestinationIdAsync(access, now, cancellationToken);
        var place = await googlePlacesService.DetailsAsync(destinationId, request, cancellationToken);
        return place is null ? NotFound() : Ok(place);
    }

    [HttpPost("search")]
    public async Task<ActionResult<IReadOnlyList<RecommendationDto>>> Search(PlaceSearchRequest request, CancellationToken cancellationToken)
    {
        var access = await accessService.GetAsync(HttpContext, cancellationToken);
        if (access is null || (!access.Capabilities.CanViewFullMap
            && access.Session.AccessMode is not (TravelCompanion.Shared.SessionAccessMode.FreeMapPreview
                or TravelCompanion.Shared.SessionAccessMode.BuilderReadOnly))) return Forbid();
        if (request.Query?.Length > 200 || request.City?.Length > 120) return BadRequest();
        if (string.IsNullOrWhiteSpace(request.Query) || request.Query.Trim().Length < 2) return Ok(Array.Empty<RecommendationDto>());

        var (destinationId, catalog) = await GetCatalogAsync(access, cancellationToken);
        var catalogCandidates = catalog
            .Select(item => new CatalogSearchCandidate(
                item.Id,
                item.ProviderPlaceId,
                item.Title,
                item.Neighborhood,
                item.Category,
                item.RefinedType,
                item.RefinedTypeEn,
                item.Tags,
                item.Description,
                item.DescriptionEn,
                item.ExtraDescription,
                item.ExtraDescriptionEn,
                item.Latitude,
                item.Longitude))
            .ToList();
        var score = CatalogSearch.CreateFieldScorer(request.Query);
        var rankedCatalog = catalogCandidates.Select(item => new
            {
                Item = item,
                Score = score(
                    item.Title,
                    $"{item.Neighborhood} {item.Category} {item.RefinedType} {item.RefinedTypeEn} {string.Join(' ', item.Tags)}",
                    $"{item.Description} {item.DescriptionEn} {item.ExtraDescription} {item.ExtraDescriptionEn}")
            })
            .Where(candidate => candidate.Score > 0).OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => request.Latitude.HasValue && request.Longitude.HasValue
                ? FreeMapPreviewService.CalculateDistanceKm(request.Latitude.Value, request.Longitude.Value, candidate.Item.Latitude, candidate.Item.Longitude) : 0)
            .ThenBy(candidate => candidate.Item.Title)
            .Select(candidate => candidate.Item)
            .ToList();
        var google = request.IncludeGoogle
            && rankedCatalog.Count == 0
            && access.Capabilities.CanSearchGooglePlaces
            ? await googlePlacesService.SearchAsync(destinationId, request, cancellationToken)
            : [];
        if (google.Count > 0)
        {
            var hidden = await HiddenPlaceIdsAsync(google.Select(item => item.ProviderPlaceId),
                !access.Capabilities.CanViewFullMap, cancellationToken);
            google = google.Where(item => item.ProviderPlaceId is null || !hidden.Contains(item.ProviderPlaceId)).ToList();
        }
        var googlePlaceIds = google
            .Where(item => !string.IsNullOrWhiteSpace(item.ProviderPlaceId))
            .Select(item => item.ProviderPlaceId!)
            .ToHashSet(StringComparer.Ordinal);
        var catalogIds = rankedCatalog.Select(item => item.Id)
            .Concat(catalogCandidates
                .Where(item => item.ProviderPlaceId is not null && googlePlaceIds.Contains(item.ProviderPlaceId))
                .Select(item => item.Id))
            .Distinct()
            .ToList();
        var catalogDetails = catalog
            .Where(item => catalogIds.Contains(item.Id))
            .ToDictionary(item => item.Id);
        var yuku = rankedCatalog
            .Where(item => catalogDetails.ContainsKey(item.Id))
            .Select(item => RecommendationPresentation.ToDto(catalogDetails[item.Id]))
            .ToList();
        var catalogByPlaceId = catalogCandidates
            .Where(item => !string.IsNullOrWhiteSpace(item.ProviderPlaceId) && catalogDetails.ContainsKey(item.Id))
            .GroupBy(item => item.ProviderPlaceId!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => catalogDetails[group.First().Id], StringComparer.Ordinal);
        var results = yuku.Concat(google.Select(item => item.ProviderPlaceId is not null && catalogByPlaceId.TryGetValue(item.ProviderPlaceId, out var curated)
            ? RecommendationPresentation.ToDto(curated) : item));
        return Ok(results.DistinctBy(item => item.SelectionKey).ToList());
    }

    private async Task<(Guid DestinationId, IQueryable<Recommendation> Catalog)> GetCatalogAsync(
        TravelerAccessContext access, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var destinationId = await GetDestinationIdAsync(access, now, cancellationToken);
        var activeEntitlements = access.User.Entitlements
            .Where(entitlement => entitlement.ExpiresAt is null || entitlement.ExpiresAt > now)
            .ToList();
        var entitlements = UserEntitlementProjection.Map(access.User, activeEntitlements);
        var snapshot = await PlaceCatalog.ReadAsync(dbContext, placeSource, cancellationToken);
        var catalog = snapshot.Places.AsQueryable().UnlockedFor(destinationId, entitlements);
        if (access.Session.AccessMode is TravelCompanion.Shared.SessionAccessMode.FreeMapPreview
            or TravelCompanion.Shared.SessionAccessMode.BuilderReadOnly)
            catalog = catalog.ForFreePreview();
        return (destinationId, catalog);
    }

    private async Task<Guid> GetDestinationIdAsync(TravelerAccessContext access, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        access.TripId.HasValue
            ? await dbContext.Trips
                .Where(trip => trip.Id == access.TripId && trip.AppUserId == access.User.Id)
                .Select(trip => trip.DestinationId)
                .SingleAsync(cancellationToken)
            : await dbContext.BuilderAccessGrants
                .Where(grant => grant.AppUserId == access.User.Id
                    && grant.Status == TravelCompanion.Shared.BuilderAccessStatus.Active
                    && grant.RevokedAtUtc == null
                    && (!grant.ExpiresAtUtc.HasValue || grant.ExpiresAtUtc > now))
                .OrderByDescending(grant => grant.CreatedAtUtc)
                .Select(grant => grant.DestinationId)
                .FirstAsync(cancellationToken);

    // Google may return a withdrawn place even when it never had a local recommendation.
    private async Task<HashSet<string>> HiddenPlaceIdsAsync(IEnumerable<string?> placeIds, bool freeOnly,
        CancellationToken cancellationToken)
    {
        var ids = placeIds.OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) return [];
        if (placeSource is not null)
        {
            var selection = await placeSource.ReadAsync(cancellationToken);
            var hidden = ids.Where(selection.ExcludedIds.Contains).ToHashSet(StringComparer.Ordinal);
            if (freeOnly)
                hidden.UnionWith(selection.Items.Where(i => !i.Free && ids.Contains(i.GooglePlaceId)).Select(i => i.GooglePlaceId));
            return hidden;
        }
        if (dbContext.Database.IsRelational()) throw new PlaceSourceUnavailableException();
        var restricted = dbContext.Recommendations.IgnoreQueryFilters()
            .Where(item => item.ProviderPlaceId != null && ids.Contains(item.ProviderPlaceId)
                && (item.IsCatalogArchived || (freeOnly && (!item.IsFreePreview
                    || item.AccessLevel != TravelCompanion.Shared.ContentAccessLevel.Free || item.Packages.Any()))))
            .Select(item => item.ProviderPlaceId!);
        return (await restricted.ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
    }

    private sealed record CatalogSearchCandidate(
        Guid Id,
        string? ProviderPlaceId,
        string Title,
        string Neighborhood,
        string Category,
        string? RefinedType,
        string? RefinedTypeEn,
        List<string> Tags,
        string Description,
        string? DescriptionEn,
        string? ExtraDescription,
        string? ExtraDescriptionEn,
        decimal Latitude,
        decimal Longitude);
}
