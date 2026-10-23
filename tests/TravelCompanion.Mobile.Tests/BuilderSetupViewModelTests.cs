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

    private sealed class Fixture : IDisposable
    {
        public AuthSessionService Session { get; } = new();
        public TravelCompanionApiClient Api { get; } = new();
        public BuilderSetupViewModel ViewModel { get; private set; } = null!;
        private Shell PreviousShell { get; } = Shell.Current;

        public static async Task<Fixture> CreateAsync(BuilderTripSetupDto setup)
        {
            var fixture = new Fixture();
            await fixture.Session.SaveAsync(new(Guid.NewGuid(), "setup@example.test", "Traveler", false, "setup-token", setup.TripId));
            fixture.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
            var sync = new MobileSyncStateStore();
            var store = new BuilderTripStore(fixture.Api, fixture.Session, new(), sync, NullLogger<BuilderTripStore>.Instance);
            fixture.ViewModel = new(fixture.Api, fixture.Session, new(), new(), new(), sync, store, new());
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
