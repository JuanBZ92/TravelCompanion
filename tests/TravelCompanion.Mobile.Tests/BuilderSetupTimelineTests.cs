using System.Net;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed partial class BuilderSetupViewModelTests
{
    [Fact]
    public async Task Undated_setup_starts_in_Japan_today_and_keeps_dates_editable()
    {
        using var f = await Fixture.CreateAsync(Blank(true) with { ArrivalDate = null, DepartureDate = null });
        var today = TripAppearance.Today(DateTimeOffset.UtcNow);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.InRange(DateOnly.FromDateTime(f.ViewModel.ArrivalDate), today, TripAppearance.Today(DateTimeOffset.UtcNow));
        Assert.Equal(6, f.ViewModel.NightCount);
        f.ViewModel.ArrivalDate = f.ViewModel.ArrivalDate.AddDays(-2);
        Assert.Equal(8, f.ViewModel.NightCount);
    }

    [Fact]
    public void Corrected_address_drops_the_old_pin_but_keeps_hotel_name_and_new_address()
    {
        var hotel = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start, "Sakura", "First", 35, 139, "test"));
        hotel.HotelAddress = "Second";
        var updated = hotel.ToDto();
        Assert.Equal("Sakura", updated.HotelName);
        Assert.Equal("Second", updated.HotelAddress);
        Assert.Null(updated.HotelPlaceId);
        Assert.Null(updated.HotelLatitude);
        Assert.Null(updated.HotelLongitude);
    }

    [Fact]
    public async Task Single_day_is_zero_nights_and_cannot_split_into_two_stays()
    {
        using var f = await Fixture.CreateAsync(Blank(true) with { DepartureDate = Start });
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.AddSegmentCommand.Execute(null);
        Assert.Equal(0, f.ViewModel.NightCount);
        Assert.Single(f.ViewModel.Segments);
        Assert.Equal(LocalizationResourceManager.Instance["SetupTooManyCities"], f.ViewModel.ErrorMessage);
    }

    [Theory]
    [InlineData(true, 7)]
    [InlineData(false, 14)]
    [InlineData(true, 21)]
    public async Task Nights_and_transfers_survive_saving_a_multi_city_trip(bool free, int days)
    {
        var setup = Blank(free) with { DepartureDate = Start.AddDays(days - 1) };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var vm = f.ViewModel;
        var first = vm.Segments.Single();
        first.City = "Tokyo";
        first.HotelName = "Sakura";
        vm.AddSegmentCommand.Execute(null);
        var second = vm.Segments.Last();
        second.City = "Kyoto";
        var boundary = first.EndsOn;
        Assert.Equal(boundary, second.StartsOn);
        first.TransportIndex = 1;
        first.HasTimes = true;
        first.LeaveTime = new(8, 15, 0);
        first.ArriveTime = new(10, 30, 0);
        vm.AddSegmentCommand.Execute(null);
        vm.Segments.Last().City = "Osaka";
        second.TransportIndex = 2;
        Assert.Equal(boundary, first.EndsOn);
        Assert.Equal(days - 1, vm.NightCount);
        Assert.Equal(vm.NightCount, vm.Segments.Sum(s => (s.EndsOn - s.StartsOn).Days));
        Assert.Equal(LocalizationResourceManager.Instance[free ? "RevSetupFreeTimes" : "RevSetupPaidTimes"], vm.TransferInfo);
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Saved(setup, Guid.NewGuid(), request));
        await vm.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(vm.HasError, vm.ErrorMessage);
        var saved = Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal("Sakura", saved.Segments[0].HotelName);
        Assert.Equal("train", saved.Segments[0].TransportToNextCity);
        Assert.Equal(new TimeOnly(8, 15), saved.Segments[0].TransferDeparture);
        Assert.Equal(new TimeOnly(10, 30), saved.Segments[0].TransferArrival);
        Assert.Equal("bus", saved.Segments[1].TransportToNextCity);
        Assert.Null(saved.Segments[1].TransferDeparture);
        Assert.Null(saved.Segments.Last().TransportToNextCity);
        Assert.Equal(saved.Segments, saved.Segments.Select(BuilderSegmentViewModel.FromDto).Select(s => s.ToDto()));
        Assert.Equal(free, f.Session.IsFreeMapPreview);
    }

    [Theory]
    [InlineData("gap")]
    [InlineData("separate-days")]
    [InlineData("same-city")]
    [InlineData("missing-arrival")]
    [InlineData("backwards")]
    [InlineData("seconds")]
    public async Task Invalid_transfer_stops_before_save_and_keeps_all_inputs(string reason)
    {
        using var f = await Fixture.CreateAsync(Blank(true));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var vm = f.ViewModel;
        var first = vm.Segments.Single();
        first.City = "Kyoto";
        vm.AddSegmentCommand.Execute(null);
        var last = vm.Segments.Last();
        last.City = reason == "same-city" ? first.City : "Osaka";
        if (reason == "gap") last.StartsOn = first.EndsOn.AddDays(2);
        if (reason == "separate-days") last.StartsOn = first.EndsOn.AddDays(1);
        last.HotelName = "Synthetic inn";
        first.TransportIndex = 2;
        first.HasTimes = true;
        first.LeaveTime = new(9, 0, reason == "seconds" ? 15 : 0);
        first.ArriveTime = reason == "missing-arrival" ? null : new TimeSpan(reason == "backwards" ? 8 : 11, 0, 0);
        await vm.SaveSetupCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);
        Assert.Equal("Synthetic inn", last.HotelName);
        Assert.Equal(2, first.TransportIndex);
        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Removing_a_city_clears_the_transport_that_went_there_only()
    {
        using var f = await Fixture.CreateAsync(TwoWeekSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var vm = f.ViewModel;
        vm.Segments[0].TransportIndex = 3;
        vm.Segments[1].TransportIndex = 2;
        vm.RemoveSegmentCommand.Execute(vm.Segments.Last());
        Assert.Equal("flight", vm.Segments[0].ToDto().TransportToNextCity);
        Assert.Null(vm.Segments.Last().ToDto().TransportToNextCity);
        Assert.False(vm.Segments.Last().HasNextCity);
        Assert.Equal(vm.DepartureDate, vm.Segments.Last().EndsOn);
    }

    [Theory]
    [InlineData("es", "1 noche", "Tren")]
    [InlineData("en-US", "1 night", "Train")]
    public async Task Timeline_relabels_without_changing_the_selected_transport(string locale, string nights, string train)
    {
        var original = LocalizationResourceManager.Instance.CurrentCulture.Name;
        using var f = await Fixture.CreateAsync(Blank(false));
        try
        {
            await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
            f.ViewModel.AddSegmentCommand.Execute(null);
            var first = f.ViewModel.Segments.First();
            first.TransportIndex = 1;
            f.ViewModel.Segments.Last().StartsOn = first.StartsOn.AddDays(1);
            LocalizationResourceManager.Instance.SetCulture(locale);
            f.ViewModel.RefreshLabels();
            Assert.Equal(nights, first.NightSummary);
            Assert.Equal(train, first.TransportCaption);
            Assert.Equal("train", first.ToDto().TransportToNextCity);
        }
        finally { LocalizationResourceManager.Instance.SetCulture(original); }
    }

    [Theory]
    [InlineData(true, "SetupSearchUnavailable")]
    [InlineData(false, "SetupNoResults")]
    public async Task Free_hotel_search_distinguishes_an_outage_from_a_valid_empty_search(bool outage, string status)
    {
        using var f = await Fixture.CreateAsync(Blank(true));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var segment = f.ViewModel.Segments.Single();
        segment.City = "Kyoto";
        segment.HotelName = "Synthetic inn";
        segment.HotelAddress = "Base";
        f.Api.Autocomplete = (_, _, _) => outage
            ? throw new HttpRequestException("Provider unavailable", null, HttpStatusCode.ServiceUnavailable)
            : Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([]);
        await f.ViewModel.SearchHotelSuggestionsAsync(segment);
        Assert.Equal(PlaceAutocompleteMode.Hotel, Assert.Single(f.Api.HotelSearches).Mode);
        Assert.Equal(LocalizationResourceManager.Instance[status], f.ViewModel.StatusMessage);
        Assert.Equal("Synthetic inn", segment.ToDto().HotelName);
        Assert.Equal("Base", segment.ToDto().HotelAddress);
        Assert.True(f.Session.IsFreeMapPreview);
    }
}
