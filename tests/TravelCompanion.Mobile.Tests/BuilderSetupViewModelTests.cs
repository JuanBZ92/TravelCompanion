using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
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

    private static BuilderTripSetupDto FreeSetup() => EmptySetup() with
    {
        TrialAccess = new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null)
            { FreePolicy = FreeAccessPolicy.PersistentFree }
    };

    private static BuilderTripSetupDto Created(BuilderTripSetupDto setup, SaveBuilderTripSetupRequest request) =>
        setup with
        {
            IsConfigured = true, TripId = Guid.NewGuid(), Revision = 1,
            ArrivalDate = request.ArrivalDate, DepartureDate = request.DepartureDate, Segments = request.Segments,
            TrialAccess = setup.TrialAccess is { } trial ? trial with { State = TrialAccessState.Editing } : null
        };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Free_dates_and_hotel_fields_follow_the_remaining_city(int removed)
    {
        using var f = await Fixture.CreateAsync(FreeSetup());
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        Assert.True(vm.IsFree);
        var first = Assert.Single(vm.Segments);
        Assert.True(first.ShowFirstCity);
        Assert.False(first.ShowSegmentDates);
        Assert.False(first.ShowHotelFields);
        Assert.False(first.CanChangeCity);
        first.City = "Kyoto";
        Assert.True(first.CanChangeCity);
        first.ExpandHotelCommand.Execute(null);
        Assert.True(first.ShowHotelFields);
        first.HotelAddress = "Base A";
        vm.AddSegmentCommand.Execute(null);
        Assert.Equal(2, vm.Segments.Count);
        Assert.All(vm.Segments, row => Assert.True(row.ShowSegmentDates));
        Assert.Equal(first.EndsOn.AddDays(1), vm.Segments[1].StartsOn);
        Assert.False(vm.Segments[1].ShowFirstCity);
        vm.Segments[1].City = "Osaka";
        vm.Segments[1].StartsOn = vm.ArrivalDate;
        first.EndsOn = vm.ArrivalDate;
        vm.RemoveSegmentCommand.Execute(vm.Segments[removed]);
        var kept = Assert.Single(vm.Segments);
        Assert.True(kept.ShowFirstCity);
        Assert.False(kept.ShowSegmentDates);
        Assert.Equal(removed == 1, kept.ShowHotelFields);
        Assert.Equal(vm.ArrivalDate, kept.StartsOn);
        Assert.Equal(vm.DepartureDate, kept.EndsOn);
        vm.ArrivalDate = vm.ArrivalDate.AddDays(1);
        vm.DepartureDate = vm.ArrivalDate;
        Assert.Equal(vm.ArrivalDate, kept.StartsOn);
        Assert.Equal(vm.ArrivalDate, kept.EndsOn);
        vm.RemoveSegmentCommand.Execute(kept);
        vm.AddSegmentCommand.Execute(null);
        Assert.Same(kept, Assert.Single(vm.Segments));
        Assert.Equal(LocalizationResourceManager.Instance["SetupTooManyCities"], vm.ErrorMessage);
    }

    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 91, true)]
    [InlineData(true, 92, false)]
    [InlineData(false, 1, true)]
    [InlineData(false, 91, true)]
    [InlineData(false, 92, false)]
    public async Task Trip_respects_inclusive_builder_day_limits(bool free, int days, bool allowed)
    {
        var setup = free ? FreeSetup() : EmptySetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.DepartureDate = f.ViewModel.ArrivalDate.AddDays(days - 1);
        f.ViewModel.Segments[0].City = "Kyoto";
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(allowed ? 1 : 0, f.Api.BuilderSaveRequests.Count);
        if (allowed)
        {
            var city = Assert.Single(f.Api.BuilderSaveRequests[0].Segments);
            Assert.Equal(Start, city.StartsOn);
            Assert.Equal(Start.AddDays(days - 1), city.EndsOn);
        }
        else Assert.Equal(LocalizationResourceManager.Instance["SetupMaxDays"], f.ViewModel.ErrorMessage);
    }

    [Theory]
    [InlineData(true, -2, false)]
    [InlineData(true, -1, true)]
    [InlineData(true, 0, true)]
    [InlineData(true, 1, false)]
    [InlineData(false, -2, false)]
    [InlineData(false, -1, true)]
    [InlineData(false, 0, true)]
    [InlineData(false, 1, false)]
    public async Task Segments_allow_only_contiguous_days_or_a_shared_transfer_day(bool free, int offset, bool allowed)
    {
        var setup = free ? FreeSetup() : EmptySetup();
        using var f = await Fixture.CreateAsync(setup);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        vm.AddSegmentCommand.Execute(null);
        vm.Segments[0].City = "Kyoto";
        vm.Segments[1].City = "Osaka";
        vm.Segments[1].StartsOn = vm.Segments[1].StartsOn.AddDays(offset);
        vm.Segments[1].FinishCityCommand.Execute(null);
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await vm.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(allowed ? 1 : 0, f.Api.BuilderSaveRequests.Count);
        Assert.Equal(!allowed, vm.HasError);
        if (!allowed) Assert.True(vm.Segments[1].ShowCityFields);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Existing_accommodation_remains_visible_and_editable_in_both_modes(bool free)
    {
        var setup = (free ? FreeSetup() : EmptySetup()) with
        {
            IsConfigured = true, TripId = Guid.NewGuid(), Revision = 2,
            Segments = [new("Kyoto", Start, Start.AddDays(6), null, "Manual address")]
        };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var segment = Assert.Single(f.ViewModel.Segments);
        Assert.Equal(free, segment.ShowHotelFields);
        Assert.Equal(!free, segment.ShowHotelSummary);
        Assert.Equal("Manual address", segment.HotelSummary);
        Assert.False(segment.CanAddHotel);
        Assert.False(segment.ShowSegmentDates);
        Assert.Equal(!free, segment.ShowCitySummary);
        Assert.Equal(!free, f.ViewModel.IsPaid);
        segment.ExpandHotelCommand.Execute(null);
        Assert.True(segment.ShowHotelFields);
        Assert.Equal("Manual address", segment.HotelAddress);
        segment.HotelName = "Hotel Kamo";
        segment.FinishHotelCommand.Execute(null);
        Assert.Equal("Hotel Kamo", segment.HotelSummary);
        Assert.Equal(free, segment.ShowHotelFields);
        Assert.Equal("Manual address", segment.ToDto().HotelAddress);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSave"], f.ViewModel.PrimaryButtonText);
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(14, 1)]
    [InlineData(21, 0)]
    public async Task Pass_city_and_hotel_rows_survive_edit_add_remove_save_and_reopen(int days, int remove)
    {
        var start = new DateOnly(2027, 4, 7);
        var setup = EmptySetup() with { ArrivalDate = start, DepartureDate = start.AddDays(days - 1) };
        using var f = await Fixture.CreateAsync(setup);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        Assert.False(vm.IsFree);
        var first = Assert.Single(vm.Segments);
        Assert.True(first.ShowCityFields);
        Assert.True(first.ShowHotelSummary);
        Assert.Equal(LocalizationResourceManager.Instance["KyotoSetupHotel"], first.HotelSummary);
        first.City = "Kyoto";
        first.FinishCityCommand.Execute(null);
        var initialDates = first.DateSummary;
        vm.AddSegmentCommand.Execute(null);
        Assert.NotEqual(initialDates, first.DateSummary);
        Assert.True(first.ShowCitySummary);
        var second = vm.Segments[1];
        Assert.Equal(first.EndsOn.AddDays(1), second.StartsOn);
        second.City = "Osaka";
        foreach (var segment in vm.Segments)
        {
            segment.FinishCityCommand.Execute(null);
            Assert.True(segment.ShowCitySummary);
            segment.ExpandCityCommand.Execute(null);
            Assert.True(segment.ShowCityFields && segment.ShowSegmentDates);
            segment.FinishCityCommand.Execute(null);
            segment.ExpandHotelCommand.Execute(null);
            segment.HotelName = segment.City + " Hotel";
            segment.HotelAddress = segment.City + " Address";
            segment.FinishHotelCommand.Execute(null);
            Assert.True(segment.ShowHotelSummary);
            Assert.Equal(segment.HotelName, segment.HotelSummary);
        }
        vm.RemoveSegmentCommand.Execute(vm.Segments[remove]);
        var kept = Assert.Single(vm.Segments);
        Assert.False(kept.ShowSegmentDates);
        Assert.Equal(initialDates, kept.DateSummary);
        Assert.Equal(remove == 0 ? "Osaka Hotel" : "Kyoto Hotel", kept.HotelSummary);
        var expected = kept.ToDto();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await vm.SaveSetupCommand.ExecuteAsync(null);
        var sent = Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(expected, Assert.Single(sent.Segments));
        var saved = Created(setup, sent) with { TripId = f.Session.CurrentTripId };
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(saved);
        await vm.LoadSetupCommand.ExecuteAsync(null);
        var reopened = Assert.Single(vm.Segments);
        Assert.NotSame(kept, reopened);
        Assert.Equal(expected, reopened.ToDto());
        Assert.True(reopened.ShowCitySummary && reopened.ShowHotelSummary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Offline_entry_keeps_the_address_without_external_search_permission(bool free)
    {
        using var f = await Fixture.CreateAsync(free ? FreeSetup() : EmptySetup());
        f.Session.ApplyCapabilities(new(false, false, true, false, true));
        f.Bootstrap.Refresh = (_, _) => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.Empty(f.ViewModel.SuggestedCities);
        var city = Assert.Single(f.ViewModel.Segments);
        city.City = "Kyoto";
        city.HotelName = "Kamo";
        city.HotelAddress = "Manual address";
        await f.ViewModel.SearchHotelSuggestionsAsync(city);
        Assert.True(city.ShowHotelFields);
        Assert.Equal("Manual address", city.ToDto().HotelAddress);
        Assert.Empty(f.Api.HotelSearches);
        Assert.Equal(LocalizationResourceManager.Instance["SetupNoHotels"], f.ViewModel.StatusMessage);
    }

    [Theory]
    [InlineData("city")]
    [InlineData("name")]
    [InlineData("address")]
    [InlineData("reference")]
    public async Task Setup_reveals_oversized_suggestions_before_writing(string field)
    {
        using var f = await Fixture.CreateAsync(FreeSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var city = Assert.Single(f.ViewModel.Segments);
        city.City = field == "city" ? new string('x', 121) : "Tokyo";
        if (field == "name") city.HotelName = new string('x', 181);
        if (field == "address") city.HotelAddress = new string('x', 301);
        if (field == "reference") city.HotelPlaceId = new string('x', 161);
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(field != "city", city.ShowHotelFields);
        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Equal(LocalizationResourceManager.Instance[field == "city" ? "KyotoSetupCityLimit" : "KyotoSetupHotelLimit"],
            f.ViewModel.ErrorMessage);
    }

    [Theory]
    [InlineData(FreeAccessPolicy.PersistentFree, -1, true)]
    [InlineData(FreeAccessPolicy.TimedTrial, -1, false)]
    [InlineData(FreeAccessPolicy.TimedTrial, 1, true)]
    public async Task Free_setup_uses_actual_editing_policy_and_expiry(FreeAccessPolicy policy, int hours, bool allowed)
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        setup = setup with { TrialAccess = setup.TrialAccess! with
        {
            State = TrialAccessState.Editing, FreePolicy = policy, EditingExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(hours)
        }};
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(allowed ? 1 : 0, f.Api.BuilderSaveRequests.Count);
        Assert.Equal(allowed, f.Session.CanEditItinerary);
    }

    [Fact]
    public async Task Offline_setup_cannot_restore_revoked_editing()
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.Store.SaveAsync(setup);
        f.Session.ApplyTrialAccess(setup.TrialAccess! with { State = TrialAccessState.Revoked });
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.Single(f.ViewModel.Segments).City = "Kyoto";
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(f.Session.CanEditItinerary);
        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Empty(f.Api.HotelSearches);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(0)]
    public async Task Server_denial_or_empty_response_never_opens_the_cached_form(int status)
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.Store.SaveAsync(setup);
        f.Api.FetchBuilderSetup = () => status == 0 ? Task.FromResult<BuilderTripSetupDto?>(null)
            : throw new HttpRequestException("denied", null, (System.Net.HttpStatusCode)status);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.True(f.ViewModel.HasError);
        Assert.Empty(f.ViewModel.Segments);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Fact]
    public async Task Offline_creation_requires_authoritative_read_before_writing()
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.Store.SaveAsync(setup);
        f.Api.FetchBuilderSetup = () => throw new IOException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var city = Assert.Single(f.ViewModel.Segments);
        city.City = "Kyoto";
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.True(f.ViewModel.HasError);
        Assert.Empty(f.Api.BuilderSaveRequests);
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal("Kyoto", Assert.Single(f.Api.BuilderSaveRequests).Segments[0].City);
    }

    [Theory]
    [InlineData(true, "city")]
    [InlineData(true, "capability")]
    [InlineData(true, "session")]
    [InlineData(false, "city")]
    [InlineData(false, "capability")]
    [InlineData(false, "session")]
    [InlineData(false, "close")]
    public async Task Hotel_search_rejects_late_answers_after_a_context_change(bool free, string change)
    {
        using var f = await Fixture.CreateAsync(free ? FreeSetup() : EmptySetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var city = Assert.Single(f.ViewModel.Segments);
        city.City = "Kyoto";
        city.HotelName = "Kamo";
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<IReadOnlyList<PlaceSuggestionDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.Autocomplete = (_, _, _) => { started.SetResult(); return response.Task; };
        var searching = f.ViewModel.SearchHotelSuggestionsAsync(city);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (change == "city") city.City = "Osaka";
        else if (change == "close") city.FinishHotelCommand.Execute(null);
        else if (change == "capability") f.Session.ApplyCapabilities(new(false, false, true, false, true));
        else await f.Session.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Other", false, "other-token"));
        response.SetResult([new("old", "Old hotel", "Old address")]);
        await searching;
        Assert.Empty(city.HotelSuggestions);
        Assert.Empty(city.HotelPlaceId);
        Assert.Single(f.Api.HotelSearches);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lost_creation_response_double_tap_and_offline_retry_confirm_once_without_replay(bool free)
    {
        var setup = free ? FreeSetup() : EmptySetup();
        using var f = await Fixture.CreateAsync(setup);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        var city = Assert.Single(vm.Segments);
        city.City = "Kyoto";
        city.HotelName = "Kamo";
        var pending = new TaskCompletionSource<BuilderTripSetupDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.SaveBuilderSetup = _ => pending.Task;
        var first = vm.SaveSetupCommand.ExecuteAsync(null);
        await vm.SaveSetupCommand.ExecuteAsync(null);
        await vm.CancelCommand.ExecuteAsync(null);
        var confirmed = Created(setup, Assert.Single(f.Api.BuilderSaveRequests));
        pending.SetException(new HttpRequestException("lost"));
        await first;
        Assert.True(vm.HasError);
        Assert.Null(f.Session.CurrentTripId);
        f.Api.FetchBuilderSetup = () => throw new IOException("offline");
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Same(city, Assert.Single(vm.Segments));
        Assert.Equal("Kamo", city.HotelName);
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(confirmed);
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.False(vm.HasError, vm.ErrorMessage);
        Assert.Equal(confirmed.TripId, f.Session.CurrentTripId);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Single(f.Bootstrap.Confirmations);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Uncertain_save_can_repeat_only_after_a_fresh_unchanged_authorized_setup(bool revoked)
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        vm.Segments[0].City = "Kyoto";
        f.Api.SaveBuilderSetup = _ => throw new TaskCanceledException("timeout");
        await vm.SaveSetupCommand.ExecuteAsync(null);
        var reads = 0;
        var fresh = revoked ? setup with { TrialAccess = setup.TrialAccess! with { State = TrialAccessState.Revoked } } : setup;
        f.Api.FetchBuilderSetup = () => { reads++; return Task.FromResult<BuilderTripSetupDto?>(fresh); };
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Created(setup, request));
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.Equal(1, reads);
        Assert.Equal(revoked ? 1 : 2, f.Api.BuilderSaveRequests.Count);
        Assert.Equal(revoked, vm.HasError);
        Assert.Equal(!revoked, f.Session.CanEditItinerary);
        Assert.Equal("Kyoto", vm.Segments[0].City);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_newer_draft_or_another_creation_requires_review_before_discarding_edits(bool changeDraft)
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        var vm = f.ViewModel;
        await vm.LoadSetupCommand.ExecuteAsync(null);
        vm.Segments[0].City = "Kyoto";
        f.Api.SaveBuilderSetup = _ => throw new HttpRequestException("lost");
        await vm.SaveSetupCommand.ExecuteAsync(null);
        var fresh = Created(setup, Assert.Single(f.Api.BuilderSaveRequests));
        if (changeDraft) vm.Segments[0].City = "Osaka";
        else fresh = fresh with { Segments = [fresh.Segments[0] with { City = "Osaka" }] };
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(fresh);
        var prompts = 0;
        Shell.Current.Confirm = () => Task.FromResult(++prompts == 2);
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.Equal(changeDraft ? "Osaka" : "Kyoto", vm.Segments[0].City);
        Assert.Null(f.Session.CurrentTripId);
        await vm.RetryCommand.ExecuteAsync(null);
        Assert.Equal(fresh.TripId, f.Session.CurrentTripId);
        Assert.Equal(fresh.Segments[0].City, vm.Segments[0].City);
        Assert.Equal(2, prompts);
        Assert.Single(f.Api.BuilderSaveRequests);
    }

    [Fact]
    public async Task Reopening_after_lost_creation_refreshes_the_cached_empty_setup()
    {
        var setup = FreeSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        f.Api.SaveBuilderSetup = _ => throw new IOException("lost");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.ViewModel.CancelCommand.ExecuteAsync(null);
        var fresh = Created(setup, Assert.Single(f.Api.BuilderSaveRequests));
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(fresh);
        var reopened = new BuilderSetupViewModel(f.Api, f.Session, new(), f.Bootstrap, new(), f.Store, new());
        await reopened.LoadSetupCommand.ExecuteAsync(null);
        Assert.False(reopened.HasError, reopened.ErrorMessage);
        Assert.True(reopened.IsEditing);
        Assert.Equal("Kyoto", Assert.Single(reopened.Segments).City);
        Assert.Equal(fresh.TripId, f.Session.CurrentTripId);
        Assert.Single(f.Api.BuilderSaveRequests);
    }

    [Theory]
    [InlineData(true, false, "//main/schedule")]
    [InlineData(false, false, "//main/map")]
    [InlineData(false, true, null)]
    public async Task Cancel_returns_to_the_original_tab_with_valid_access(bool editing, bool free, string? route)
    {
        var setup = editing ? TwoWeekSetup() : EmptySetup();
        if (free) setup = setup with { TrialAccess = new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null) };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var closes = 0;
        BuilderSetupNavigation.OnClose = () => { closes++; return Task.CompletedTask; };

        await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.True(f.Session.HasSession);
        Assert.Equal(1, closes);
        if (free) Assert.Empty(Shell.Current.Navigations);
        else Assert.Equal(route, Assert.Single(Shell.Current.Navigations).Route);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Fact]
    public async Task Cancel_after_expired_save_and_retry_returns_to_login_without_saving()
    {
        using var f = await Fixture.CreateAsync(TwoWeekSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].HotelName = "Draft";
        f.Session.ExpireIfCurrent(f.Session.ContextVersion);
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal("Draft", f.ViewModel.Segments[0].HotelName);

        await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.Equal("//login", Assert.Single(Shell.Current.Navigations).Route);
        Assert.False(f.Session.HasSession);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Closing_setup_cannot_navigate_to_a_hidden_tab_or_override_another_session(bool save, bool replace)
    {
        var setup = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.Api.SaveBuilderSetup = _ => Task.FromResult<BuilderTripSetupDto?>(setup with { Revision = 5 });
        var otherTrip = Guid.NewGuid();
        BuilderSetupNavigation.OnClose = async () =>
        {
            f.Session.Clear();
            if (replace)
                await f.Session.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Other", false, "other-token", otherTrip));
        };

        if (save) await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        else await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.Equal(save ? 1 : 0, f.Api.BuilderSaveRequests.Count);
        if (replace)
        {
            Assert.Equal(otherTrip, f.Session.CurrentTripId);
            Assert.Empty(Shell.Current.Navigations);
        }
        else
        {
            Assert.False(f.Session.HasSession);
            Assert.Equal("//login", Assert.Single(Shell.Current.Navigations).Route);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Authorized_free_and_paid_setup_can_create_a_trip(bool free)
    {
        TrialAccessStatusDto? trial = free
            ? new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null)
                { FreePolicy = FreeAccessPolicy.PersistentFree }
            : null;
        var setup = EmptySetup() with { TrialAccess = trial };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Tokyo";
        f.ViewModel.Segments[0].HotelName = "Sakura";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(setup with
        {
            IsConfigured = true, TripId = trip, Revision = 1, Segments = request.Segments,
            TrialAccess = trial is null ? null : trial with { State = TrialAccessState.Editing }
        });

        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);

        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal("Sakura", Assert.Single(f.Api.BuilderSaveRequests).Segments[0].HotelName);
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.Equal(free, f.Session.IsFreeMapPreview);
        Assert.True(f.Session.CanEditItinerary);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("read-only")]
    [InlineData("revoked")]
    [InlineData("during-token-read")]
    public async Task Cached_hotel_draft_survives_denied_save_and_retry_without_sending(string loss)
    {
        var setup = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.NewStore().SaveAsync(setup);
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.True(f.Session.CanEditItinerary);
        var hotel = f.ViewModel.Segments[1];
        hotel.HotelName = "Kamo II";
        if (loss == "expired") f.Session.ExpireIfCurrent(f.Session.ContextVersion);
        else if (loss == "during-token-read")
            SecureStorage.Default.BeforeGet = _ =>
            {
                f.Session.ExpireIfCurrent(f.Session.ContextVersion);
                return Task.CompletedTask;
            };
        else
            f.Session.ApplySyncState(new(new(true, true, loss == "read-only", false, false),
                DateTimeOffset.UtcNow.AddDays(1), setup.TripId, null, null, 1, setup.Revision, 1, 1, 1,
                AccessMode: loss == "read-only" ? SessionAccessMode.BuilderReadOnly : SessionAccessMode.Builder));

        try { await f.ViewModel.SaveSetupCommand.ExecuteAsync(null); }
        finally { SecureStorage.Default.BeforeGet = null; }
        Assert.False(f.Session.CanEditItinerary);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);

        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Same(hotel, f.ViewModel.Segments[1]);
        Assert.Equal("Kamo II", hotel.HotelName);
        Assert.Equal("Base B", hotel.HotelAddress);
        Assert.Equal(LocalizationResourceManager.Instance[f.Session.HasKnownValidAccess
            ? "ItemEditingUnavailable" : "SetupSessionExpired"], f.ViewModel.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Retry_after_transport_failure_rechecks_permission_before_resending_the_draft()
    {
        using var f = await Fixture.CreateAsync(TwoWeekSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        f.Api.SaveBuilderSetup = _ => throw new HttpRequestException("offline");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        f.Session.ExpireIfCurrent(f.Session.ContextVersion);

        await f.ViewModel.RetryCommand.ExecuteAsync(null);

        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal("Kamo II", f.ViewModel.Segments[1].HotelName);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSessionExpired"], f.ViewModel.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
    }

    private static BuilderTripSetupDto TwoWeekSetup() => new(true, Guid.NewGuid(), 4, Start, Start.AddDays(13),
        "Japan", "Asia/Tokyo",
        [new("Tokyo", Start, Start.AddDays(4), "Sakura", "Base A"),
         new("Kyoto", Start.AddDays(4), Start.AddDays(9), "Kamo", "Base B"),
         new("Osaka", Start.AddDays(9), Start.AddDays(13), "Namba", "Base C")]);

    private static HttpRequestException Conflict() => new("revision conflict", null, System.Net.HttpStatusCode.Conflict);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Edit_after_two_planner_windows_verifies_revision_even_if_setup_is_cached(bool warm)
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        var seeded = warm ? f.Store : f.NewStore();
        await seeded.SaveAsync(old);
        var current = old with { Revision = old.Revision + 2 };
        var reads = 0;
        f.Api.FetchBuilderSetup = () => { reads++; return Task.FromResult<BuilderTripSetupDto?>(current); };
        f.Api.SaveBuilderSetup = request => request.ExpectedRevision == current.Revision
            ? Task.FromResult<BuilderTripSetupDto?>(current with { Revision = current.Revision + 1, Segments = request.Segments })
            : throw Conflict();

        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.Equal(1, reads);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        var saved = Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(current.Revision, saved.ExpectedRevision);
        Assert.Equal("Kamo II", saved.Segments[1].HotelName);
        Assert.Equal("Base B", saved.Segments[1].HotelAddress);
        Assert.Equal(old.Segments[2], saved.Segments[2]);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task Cold_edit_can_still_read_saved_bases_when_network_is_unavailable()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.NewStore().SaveAsync(old);
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal(old.Segments, f.ViewModel.Segments.Select(row => row.ToDto()).ToArray());
    }

    [Fact]
    public async Task Revision_only_conflict_retains_draft_and_retries_only_after_a_successful_read_and_explicit_save()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.True(f.ViewModel.HasError);
        Assert.Single(f.Api.BuilderSaveRequests);
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(old with { Revision = 8 });
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(LocalizationResourceManager.Instance["SetupReviewChanges"], f.ViewModel.ErrorMessage);
        Assert.Equal("Kamo II", f.ViewModel.Segments[1].HotelName);
        f.Api.SaveBuilderSetup = request =>
            Task.FromResult<BuilderTripSetupDto?>(old with { Revision = 9, Segments = request.Segments });
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal([4, 8], f.Api.BuilderSaveRequests.Select(request => request.ExpectedRevision).ToArray());
        Assert.Equal("Kamo II", f.Api.BuilderSaveRequests[1].Segments[1].HotelName);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task Changed_bases_cannot_be_overwritten_and_discarding_the_draft_requires_confirmation()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "My draft";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        var remote = old with { Revision = 8, Segments = [old.Segments[0],
            old.Segments[1] with { HotelName = "Another base" }, old.Segments[2]] };
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(remote);
        var prompts = 0;
        Shell.Current.Confirm = () => Task.FromResult(++prompts == 2);
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(1, prompts);
        Assert.Equal("My draft", f.ViewModel.Segments[1].HotelName);
        Assert.Equal(LocalizationResourceManager.Instance["SetupDraftKept"], f.ViewModel.ErrorMessage);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal(2, prompts);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal("Another base", f.ViewModel.Segments[1].HotelName);
        Assert.Empty(Shell.Current.Navigations);
        f.ViewModel.Segments[1].HotelName = "Reviewed";
        f.Api.SaveBuilderSetup = request =>
            Task.FromResult<BuilderTripSetupDto?>(remote with { Revision = 9, Segments = request.Segments });
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(8, f.Api.BuilderSaveRequests[1].ExpectedRevision);
        Assert.Equal("Reviewed", f.Api.BuilderSaveRequests[1].Segments[1].HotelName);
    }

    [Fact]
    public async Task Conflict_after_switching_account_cannot_replace_the_draft_or_save_under_the_new_session()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "My draft";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        var pending = new TaskCompletionSource<BuilderTripSetupDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.FetchBuilderSetup = () => pending.Task;
        var save = f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.Session.SaveAsync(new(Guid.NewGuid(), "b@example.test", "B", false, "second", Guid.NewGuid()));
        pending.SetResult(old with { Revision = 8 });
        await save;
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSessionExpired"], f.ViewModel.ErrorMessage);
    }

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
        Assert.Contains("Tokyo", fixture.ViewModel.SuggestedCities);
        Assert.Contains("Kyoto", fixture.ViewModel.SuggestedCities);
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
        private readonly OfflineCacheService _cache = new();
        public BuilderTripStore Store { get; private set; } = null!;
        public BuilderTripStore NewStore() => new(Api, Session, _cache, new(), NullLogger<BuilderTripStore>.Instance);
        public BuilderSetupViewModel ViewModel { get; private set; } = null!;
        private Shell PreviousShell { get; } = Shell.Current;

        public static async Task<Fixture> CreateAsync(BuilderTripSetupDto setup)
        {
            var fixture = new Fixture();
            var free = setup.TrialAccess?.IsTrial == true;
            await fixture.Session.SaveAsync(new(Guid.NewGuid(), "setup@example.test", "Traveler", false, "setup-token", setup.TripId,
                AccessMode: free ? SessionAccessMode.FreeMapPreview : SessionAccessMode.Builder,
                ExperienceMode: ExperienceMode.SelfServiceBuilder,
                Capabilities: new(!free, true, setup.TrialAccess?.CanEdit ?? true, false, !setup.TripId.HasValue),
                TrialAccess: setup.TrialAccess));
            fixture.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
            fixture.Store = fixture.NewStore();
            fixture.ViewModel = new(fixture.Api, fixture.Session, new(), fixture.Bootstrap, new(), fixture.Store, new());
            Shell.Current = new();
            return fixture;
        }

        public void Dispose()
        {
            BuilderSetupNavigation.OnClose = null;
            ViewModel.CancelLoading();
            ViewModel.CancelHotelSearches();
            Session.Clear();
            Shell.Current = PreviousShell;
        }
    }
}
