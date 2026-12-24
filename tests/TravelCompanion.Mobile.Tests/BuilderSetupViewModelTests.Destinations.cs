using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed partial class BuilderSetupViewModelTests
{
    private static MobileBootstrapDto SetupCatalog(AuthSessionService session)
    {
        var catalog = DestinationCatalog(session);
        return catalog with
        {
            Recommendations = new[] { "Tokyo", "Kyoto", "Osaka" }.Select(city =>
                catalog.Recommendations.First() with { Id = Guid.NewGuid(), Neighborhood = $"{city}, Japan" }).ToList()
        };
    }

    private static MobileBootstrapDto DestinationCatalog(AuthSessionService session)
    {
        var japan = new DestinationSummaryDto(Guid.NewGuid(), "Japan", "japon", "Japan", "", "");
        var grant = new UserEntitlementDto(Guid.NewGuid(), ContentAccessLevel.Subscription, japan.Id, null,
            DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1), "test");
        var cafe = new RecommendationDto(Guid.NewGuid(), japan.Id, "Tea", "Cafe", "Tokio, Asakusa, Japan",
            "", [], "", 35, 139, 60, null, null, ContentAccessLevel.Free, [], null);
        return new(DateTimeOffset.UtcNow, japan,
            new(session.CurrentUserId!.Value, "", "", [grant.AccessLevel], [japan.Id], [], [grant]),
            [cafe, cafe with { Id = Guid.NewGuid(), Neighborhood = "東京, Shibuya, Japan", AccessLevel = ContentAccessLevel.Subscription },
             cafe with { Id = Guid.NewGuid(), Neighborhood = "Tokyo, Japan" },
             cafe with { Id = Guid.NewGuid(), Neighborhood = "Osaka, Japan", Provider = "Google" },
             cafe with { Id = Guid.NewGuid(), Neighborhood = "Kyoto, Japan", AccessLevel = ContentAccessLevel.AdminOnly }],
            [], null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Destinations_authorize_before_grouping_and_keep_the_district_out_of_the_city(bool free)
    {
        var setup = EmptySetup();
        if (free) setup = setup with { TrialAccess = new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null) };
        using var f = await Fixture.CreateAsync(setup);
        f.Bootstrap.Value = DestinationCatalog(f.Session);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        var segment = Assert.Single(vm.Segments);
        await vm.ShowDestinationsCommand.ExecuteAsync(segment);
        Assert.True(vm.ChoosingDestination);
        Assert.Equal(free ? 2 : 3, vm.Destinations.Count);
        Assert.All(vm.Destinations, d => Assert.Equal("Tokyo", d.City));
        Assert.Single(vm.Destinations, d => d.District is null);
        foreach (var query in new[] { "Tokio", "東京", "tokyo" })
        {
            vm.DestinationQuery = query;
            Assert.Equal(free ? 2 : 3, vm.Destinations.Count);
        }
        vm.DestinationQuery = "shibuya";
        if (free)
        {
            Assert.Empty(vm.Destinations);
            Assert.False(vm.CanRetryDestinations);
            vm.SelectDestinationCommand.Execute(new BuilderDestination("Tokyo", "Shibuya"));
            Assert.Empty(segment.City);
            vm.DestinationQuery = "Asakusa";
        }
        vm.SelectDestinationCommand.Execute(Assert.Single(vm.Destinations));
        var stored = segment.ToDto();
        Assert.Equal("Tokyo", stored.City);
        Assert.Equal(free ? "Asakusa" : "Shibuya", stored.District);
        Assert.Equal(stored, BuilderSegmentViewModel.FromDto(stored).ToDto());
        Assert.False(vm.ChoosingDestination);
        f.Bootstrap.Value = f.Bootstrap.Value! with { Recommendations = [] };
        await vm.ShowDestinationsCommand.ExecuteAsync(segment);
        Assert.Empty(vm.Destinations);
        Assert.True(vm.CanRetryDestinations);
        Assert.Equal(LocalizationResourceManager.Instance["SetupNoDestinations"], vm.DestinationMessage);
        await vm.SaveSetupCommand.ExecuteAsync(null);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Fact]
    public async Task Empty_cache_has_a_distinct_error_retry_and_rejects_stale_choices()
    {
        using var f = await Fixture.CreateAsync(EmptySetup());
        f.Bootstrap.Value = null;
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        var segment = Assert.Single(vm.Segments);
        await vm.ShowDestinationsCommand.ExecuteAsync(segment);
        Assert.True(vm.CanRetryDestinations);
        Assert.Equal(LocalizationResourceManager.Instance["SetupDestinationUnavailable"], vm.DestinationMessage);
        f.Bootstrap.Value = DestinationCatalog(f.Session);
        await vm.RetryDestinationsCommand.ExecuteAsync(null);
        var choice = Assert.Single(vm.Destinations, d => d.District == "Shibuya");
        f.Session.Clear();
        vm.RefreshDestinations();
        Assert.Empty(vm.Destinations);
        vm.SelectDestinationCommand.Execute(choice);
        Assert.Empty(segment.City);
    }

    [Fact]
    public async Task Catalog_rechecks_expired_grants_and_distinguishes_homonyms()
    {
        using var f = await Fixture.CreateAsync(EmptySetup());
        var catalog = DestinationCatalog(f.Session);
        var place = catalog.Recommendations.First();
        var expired = catalog.Entitlements.Entitlements.Single() with { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1) };
        catalog = catalog with
        {
            Entitlements = catalog.Entitlements with { Entitlements = [expired] },
            Recommendations = [..catalog.Recommendations,
                place with { Neighborhood = "Fuchu, Hiroshima Prefecture, Japan" },
                place with { Neighborhood = "Fuchu, Tokyo Prefecture, Japan" }]
        };
        var options = BuilderDestination.FromCatalog(catalog, f.Session);
        Assert.DoesNotContain(options, x => x.District == "Shibuya");
        Assert.Equal(2, options.Count(x => x.City == "Fuchu" && x.District is null));
        Assert.Single(options, x => x.Matches("hiroshima"));
    }
}
