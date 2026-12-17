using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using TravelCompanion.Api.Controllers;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class PostgresPaginationTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Catalog_pages_validate_sizes_and_never_wrap_back_to_the_first_item()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        var world = await DayPlanTestWorld.SeedAsync(db);
        var sessions = new UserSessionService(db);
        var (_, token) = await sessions.CreateSessionAsync(world.User);
        db.TravelPackages.Add(Package("Z", 20));
        await db.SaveChangesAsync();

        TravelPackage Package(string name, decimal price) => new()
        {
            Id = Guid.NewGuid(), DestinationId = world.Trip.DestinationId, Name = name,
            Slug = name, Description = "Synthetic", Price = price, Currency = "USD"
        };

        using var services = new ServiceCollection().AddLogging().AddControllers().Services.BuildServiceProvider();
        ControllerContext Context() => new() { HttpContext = new DefaultHttpContext { RequestServices = services } };
        var destinations = new DestinationsController(db) { ControllerContext = Context() };
        var packages = new PackagesController(db, sessions) { ControllerContext = Context() };
        var item = new YukuCatalogItem("one", "Z", "Tokyo", "place", 35, 139, Free: true);
        RecommendationsController Recommendations(params YukuCatalogItem[] items) =>
            new(db, new RecommendationTagCatalogService(db), sessions, new SyntheticPlaces(items))
            { ControllerContext = Context() };
        var recommendations = Recommendations(item);
        Assert.IsType<UnauthorizedResult>(await recommendations.GetRecommendations());
        recommendations.Request.Headers.Authorization = $"Bearer {token}";

        await CheckPages<DestinationSummaryDto>(destinations, (p, n) => destinations.GetDestinations(p, n), true);
        await CheckPages<TravelPackageDto>(packages, async (p, n) =>
            (await packages.GetPackages(page: p, pageSize: n)).Result!, false);
        await CheckPages<RecommendationDto>(recommendations, (p, n) =>
            recommendations.GetRecommendations(page: p, pageSize: n), true);

        db.Destinations.Add(new Destination { Id = Guid.NewGuid(), Name = "A", Slug = "a", Country = "XX",
            HeroImageUrl = "", ShortDescription = "Synthetic" });
        db.TravelPackages.Add(Package("A", 10));
        await db.SaveChangesAsync();
        recommendations = Recommendations(item, item with { GooglePlaceId = "two", Name = "A" });
        recommendations.Request.Headers.Authorization = $"Bearer {token}";
        Assert.Equal("A", Assert.Single(Page<DestinationSummaryDto>(await destinations.GetDestinations(pageSize: 1)).Items).Name);
        var firstPackage = Assert.Single(Page<TravelPackageDto>((await packages.GetPackages(pageSize: 1)).Result!).Items);
        Assert.Equal(10, firstPackage.Price);
        Assert.False(firstPackage.IsUnlocked);
        Assert.Equal("A", Assert.Single(Page<RecommendationDto>(await recommendations.GetRecommendations(pageSize: 1)).Items).Title);
        Assert.Contains("private", recommendations.Response.Headers.CacheControl.ToString());
    }

    private static PagedResultDto<T> Page<T>(IActionResult result) =>
        Assert.IsType<PagedResultDto<T>>(Assert.IsType<OkObjectResult>(result).Value);

    private static async Task CheckPages<T>(ControllerBase controller, Func<int, int, Task<IActionResult>> read, bool hasETag)
    {
        foreach (var size in new[] { 0, 101 })
            Assert.Equal(400, Assert.IsAssignableFrom<ObjectResult>(await read(1, size)).StatusCode);

        foreach (var size in new[] { 1, 64, 100 })
            Assert.Single(Page<T>(await read(1, size)).Items);

        foreach (var (page, size) in new[] { (2, 1), (67_108_865, 64), (21_474_837, 100),
                     (21_474_838, 100), (int.MaxValue, 1), (int.MaxValue, 64), (int.MaxValue, 100) })
        {
            var result = Page<T>(await read(page, size));
            Assert.Empty(result.Items);
            Assert.Equal((page, size, 1, 1, true, false), (result.Page, result.PageSize, result.TotalItems,
                result.TotalPages, result.HasPreviousPage, result.HasNextPage));
        }

        if (!hasETag) return;
        _ = Page<T>(await read(1, 1));
        controller.Request.Headers.IfNoneMatch = Assert.Single(controller.Response.Headers.ETag);
        Assert.Equal(304, Assert.IsType<StatusCodeResult>(await read(1, 1)).StatusCode);
        controller.Request.Headers.Remove("If-None-Match");
    }
}
