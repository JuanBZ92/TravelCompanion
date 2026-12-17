using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class BuilderSetupViewModelTests
{
    private static readonly DateOnly Start = new(2026, 10, 20);

    [Fact]
    public void Correcting_a_manual_hotel_name_keeps_its_address_but_changing_city_clears_it()
    {
        var segment = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start, "Sakura", "Base A Tokyo"));
        segment.HotelName = "";
        segment.HotelName = "Sakura II";
        Assert.Equal("Base A Tokyo", segment.ToDto().HotelAddress);
        segment.City = "Kyoto";
        Assert.Null(segment.ToDto().HotelAddress);
    }

    [Fact]
    public void Renaming_a_linked_hotel_drops_the_old_location_and_provider_reference()
    {
        var segment = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start, "Sakura", "Base A", 35, 139, "hotel-qa"));
        segment.HotelName = "Another hotel";
        var updated = segment.ToDto();
        Assert.Null(updated.HotelAddress);
        Assert.Null(updated.HotelPlaceId);
        Assert.Null(updated.HotelLatitude);
        Assert.Null(updated.HotelLongitude);
    }

    [Fact]
    public async Task Late_setup_acknowledgement_cannot_lower_the_revision_or_copy_a_previous_trip()
    {
        var setup = EmptySetup() with { IsConfigured = true, TripId = Guid.NewGuid(), Revision = 4 };
        using var fixture = await Fixture.CreateAsync(setup);
        var cache = new OfflineCacheService();
        var store = new BuilderTripStore(fixture.Api, fixture.Session, cache, new(), NullLogger<BuilderTripStore>.Instance);
        await store.SaveAsync(setup);
        await store.UpdateRevisionAsync(5);
        await store.UpdateRevisionAsync(3);
        Assert.Equal(5, (await store.GetAsync("first"))!.Revision);
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "b@example.test", "B", false, "second", Guid.NewGuid()));
        await store.UpdateRevisionAsync(6);
        Assert.Equal(2, cache.Writes);
        Assert.Single(cache.Entries);
    }

    [Fact]
    public async Task New_trip_loads_with_an_empty_city_and_preserves_the_trip_dates()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());

        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);

        var segment = Assert.Single(fixture.ViewModel.Segments);
        Assert.Equal(string.Empty, segment.City);
        Assert.Equal(Start.ToDateTime(TimeOnly.MinValue), segment.StartsOn);
        Assert.Equal(Start.AddDays(6).ToDateTime(TimeOnly.MinValue), segment.EndsOn);
        Assert.False(fixture.ViewModel.IsEditing);
        Assert.False(fixture.ViewModel.HasError);
    }

    [Fact]
    public async Task Adding_a_city_requires_a_new_choice_instead_of_copying_the_previous_city()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        fixture.ViewModel.Segments[0].City = "Kyoto";

        fixture.ViewModel.AddSegmentCommand.Execute(null);

        Assert.Equal(2, fixture.ViewModel.Segments.Count);
        Assert.Equal("Kyoto", fixture.ViewModel.Segments[0].City);
        Assert.Equal(string.Empty, fixture.ViewModel.Segments[1].City);
        Assert.Equal(string.Empty, fixture.ViewModel.Segments[1].HotelName);
        Assert.Equal(fixture.ViewModel.ArrivalDate, fixture.ViewModel.Segments[0].StartsOn);
        Assert.Equal(fixture.ViewModel.DepartureDate, fixture.ViewModel.Segments[1].EndsOn);
    }

    [Fact]
    public async Task Editing_a_saved_trip_preserves_every_city_date_and_selected_hotel()
    {
        BuilderTripSetupSegmentDto[] segments =
        [
            new("Kyoto", Start, Start.AddDays(2), "Kyoto Hotel", "Kyoto address", 35.01m, 135.76m, "kyoto-hotel"),
            new("Osaka", Start.AddDays(3), Start.AddDays(6), "Osaka Hotel", "Osaka address", 34.69m, 135.50m, "osaka-hotel")
        ];
        var setup = EmptySetup() with { IsConfigured = true, TripId = Guid.NewGuid(), Revision = 4, Segments = segments };
        using var fixture = await Fixture.CreateAsync(setup);

        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);

        Assert.True(fixture.ViewModel.IsEditing);
        Assert.Equal(segments, fixture.ViewModel.Segments.Select(segment => segment.ToDto()).ToArray());
        Assert.False(fixture.ViewModel.HasError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Saving_without_a_city_shows_validation_and_never_sends_a_save_request(string city)
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        fixture.ViewModel.Segments[0].City = city;

        await fixture.ViewModel.SaveSetupCommand.ExecuteAsync(null);

        Assert.Equal(LocalizationResourceManager.Instance["SetupCityNames"], fixture.ViewModel.ErrorMessage);
        Assert.Empty(fixture.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
    }

    private static BuilderTripSetupDto EmptySetup() =>
        new(false, null, 0, Start, Start.AddDays(6), "japan", "Asia/Tokyo", []);

    [Fact]
    public void Catalog_retry_survives_restart_and_not_modified_until_content_is_saved()
    {
        var state = new MobileSyncStateDto(new(true, true, false, false, false),
            DateTimeOffset.UtcNow.AddDays(1), Guid.NewGuid(), Guid.NewGuid(), "japon", 12, 3, 5, 6, 8);
        var initial = MobileSyncCacheEntry.Observe(null, state, "first");
        Assert.True(initial.Compare(null).RequiresScopeRecovery);
        var next = state with { CatalogVersion = 13 };
        var pending = MobileSyncCacheEntry.Observe(initial, next, "second");
        Assert.True(pending.Compare(state).CatalogChanged);
        Assert.False(pending.Compare(state).ItineraryChanged);
        var json = System.Text.Json.JsonSerializer.Serialize(pending);
        var restarted = System.Text.Json.JsonSerializer.Deserialize<MobileSyncCacheEntry>(json)!;
        Assert.True(restarted.Compare(next).CatalogChanged);
        var newer = MobileSyncCacheEntry.Observe(restarted, next with { DocumentsVersion = 9 }, "third");
        Assert.True(newer.Compare(next).CatalogChanged);
        var saved = newer with { CatalogRefreshPending = false };
        Assert.False(saved.Compare(saved.State).CatalogChanged);
    }

    [Fact]
    public void Catalog_outage_keeps_cached_places_but_applies_expiry_and_trip_updates()
    {
        var state = new MobileSyncStateDto(new(true, true, true, true, false),
            DateTimeOffset.UtcNow.AddDays(1), Guid.NewGuid(), Guid.NewGuid(), "japon", 12, 3, 5, 6, 8);
        var cached = MobileSyncCacheEntry.Observe(null, state, "first");
        var outage = state with
        {
            CatalogAvailable = false, CatalogVersion = 1, FreeCatalogVersion = 1, ItineraryVersion = 4,
            Capabilities = new(false, false, false, false, false), AccessExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
        };
        var unavailable = MobileSyncCacheEntry.Observe(cached, outage, "offline");
        var comparison = unavailable.Compare(state);
        Assert.True(comparison.ItineraryChanged);
        Assert.False(comparison.CatalogChanged);
        Assert.False(comparison.FreeCatalogChanged);
        Assert.False(unavailable.State.Capabilities.CanViewFullMap);
        Assert.Equal(outage.AccessExpiresAtUtc, unavailable.State.AccessExpiresAtUtc);
        Assert.Equal(12, unavailable.State.CatalogVersion);
        Assert.Equal(8, unavailable.State.FreeCatalogVersion);
        var recovery = MobileSyncCacheEntry.Observe(unavailable, state with { CatalogVersion = 3, FreeCatalogVersion = 2 }, "recovered");
        Assert.True(recovery.Compare(unavailable.State).CatalogChanged);
        Assert.True(recovery.Compare(unavailable.State).FreeCatalogChanged);
    }

    [Fact]
    public async Task Yuku_hotel_search_uses_downloaded_places_and_tracks_refresh_by_id()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "paid@example.test", "Builder", false, "paid-token",
            AccessMode: Shared.SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(true, true, true, false, true)));
        var city = new DestinationSummaryDto(Guid.NewGuid(), "Japan", "japon", "Japan", "", "");
        var hotel = new RecommendationDto(Guid.NewGuid(), city.Id, "Sakura Inn", "Hotel", "Tokyo, Japan",
            "Ryokan", ["hotel"], "medium", 35.68m, 139.76m, 60, null, null, Shared.ContentAccessLevel.Free, [], null);
        fixture.Bootstrap.Value = new(DateTimeOffset.UtcNow, city, new(Guid.NewGuid(), "", "", [], [], [], []),
            [hotel, hotel with { Id = Guid.NewGuid(), Neighborhood = "Kyoto, Japan" },
                hotel with { Id = Guid.NewGuid(), Category = "Food", Tags = ["restaurant"] }], [], null);
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var segment = Assert.Single(fixture.ViewModel.Segments);
        segment.City = "Tokyo";
        segment.HotelName = "sak";
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        Assert.Equal(hotel.Id, Assert.Single(segment.HotelSuggestions).RecommendationId);
        fixture.Bootstrap.Value = fixture.Bootstrap.Value with
        {
            Recommendations = [hotel with { Title = "Sakura Ryokan" }]
        };
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        var updated = Assert.Single(segment.HotelSuggestions);
        Assert.Equal(hotel.Id, updated.RecommendationId);
        Assert.Equal("Sakura Ryokan", updated.Name);
        Assert.Equal(0, fixture.Bootstrap.RefreshRequests);
        Assert.Empty(fixture.Api.HotelSearches);

        segment.HotelName = "Kamo";
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        var fallback = Assert.Single(fixture.Api.HotelSearches);
        Assert.Equal("Kamo", fallback.Query);
        Assert.Equal("Tokyo", fallback.City);
        Assert.Empty(segment.HotelSuggestions);
    }

    private sealed class Fixture : IDisposable
    {
        public AuthSessionService Session { get; } = new();
        public TravelCompanionApiClient Api { get; } = new();
        public MobileBootstrapStore Bootstrap { get; } = new();
        public BuilderSetupViewModel ViewModel { get; private set; } = null!;
        private Shell PreviousShell { get; } = Shell.Current;

        public static async Task<Fixture> CreateAsync(BuilderTripSetupDto setup)
        {
            var fixture = new Fixture();
            await fixture.Session.SaveAsync(new(Guid.NewGuid(), "setup@example.test", "Traveler", false, "setup-token", setup.TripId));
            fixture.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
            var sync = new MobileSyncStateStore();
            var store = new BuilderTripStore(fixture.Api, fixture.Session, new(), sync, NullLogger<BuilderTripStore>.Instance);
            fixture.ViewModel = new(fixture.Api, fixture.Session, new(), fixture.Bootstrap, new(), store, new());
            Shell.Current = new();
            return fixture;
        }

        public void Dispose()
        {
            ViewModel.CancelLoading();
            ViewModel.CancelHotelSearches();
            Session.Clear();
            Shell.Current = PreviousShell;
        }
    }
}
