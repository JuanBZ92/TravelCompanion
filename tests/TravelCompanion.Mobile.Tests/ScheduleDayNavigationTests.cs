using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Schedule localization")]
public sealed class ScheduleDayNavigationTests : IDisposable
{
    private readonly string _originalCulture = LocalizationResourceManager.Instance.CurrentCulture.Name;
    private static readonly DateOnly FirstDate = new(2026, 10, 19);

    [Theory]
    [InlineData(4, 4, true, false)]
    [InlineData(4, 5, true, false)]
    [InlineData(4, 5, false, false)]
    [InlineData(4, 4, false, true)]
    public void Folder_or_expenses_resume_only_within_the_same_session_without_a_requested_day(
        long panelContext, long activeContext, bool requestedDay, bool resume)
    {
        Assert.Equal(resume, ScheduleDayNavigation.CanResumePanel(
            panelContext, activeContext, requestedDay ? FirstDate : null));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(21)]
    public void Trip_weeks_keep_the_selected_date_and_use_the_arriving_city_without_a_hotel(int length)
    {
        var start = new DateOnly(2027, 4, 7);
        var transfer = start.AddDays(length / 2);
        var end = start.AddDays(length - 1);
        var setup = new BuilderTripSetupDto(true, Guid.NewGuid(), 1, start, end, "Japan", "Asia/Tokyo",
            [new("Kyoto", start, transfer, "Kyoto Hotel"), new("Osaka", transfer, end)]);
        var bases = TripDayOverview.DayBases(setup);
        Assert.Equal(length, bases.Count);
        ScheduleDayFilterViewModel[] Filters() => Enumerable.Range(0, length)
            .Select(index => new ScheduleDayFilterViewModel(start.AddDays(index), index + 1, bases[start.AddDays(index)].City))
            .ToArray();
        var days = Filters();
        Assert.Null(ScheduleDayNavigation.Find(days, start, -7));
        for (var index = 0; index < length; index += 7)
        {
            var week = ScheduleDayNavigation.Find(days, start, index);
            Assert.Same(days[index], week);
            Assert.Same(days[index + 6], ScheduleDayNavigation.Find(days, week!.Date, 6));
            Assert.Same(days[0], ScheduleDayNavigation.Find(days, week.Date, -index));
        }
        Assert.Null(ScheduleDayNavigation.Find(days, end, 1));

        var arrival = ScheduleDayNavigation.Find(days, transfer.AddDays(-1), 1)!;
        arrival.IsSelected = true;
        arrival.UpdateStay(bases[transfer].HotelName);
        Assert.Equal("Kyoto Hotel", bases[transfer.AddDays(-1)].HotelName);
        Assert.Equal("Osaka", arrival.City);
        Assert.Equal(arrival.FullDateLabel + " · Osaka", arrival.DisplayDescription);
        Assert.False(arrival.CanOpenMap);
        var refreshed = Filters();
        Assert.Null(ScheduleDayNavigation.ResolveChoice(refreshed, arrival));
        Assert.Same(refreshed[length / 2], ScheduleDayNavigation.Find(refreshed, arrival.Date));
    }

    [Theory]
    [InlineData("es", "abril", "mayo", "Sáb")]
    [InlineData("en-US", "April", "May", "Sat")]
    public void Crossing_month_and_city_boundaries_updates_the_accessible_date_in_both_directions(
        string culture, string firstMonth, string nextMonth, string saturday)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        var start = new DateOnly(2027, 4, 24);
        var days = Enumerable.Range(0, 14)
            .Select(i => new ScheduleDayFilterViewModel(start.AddDays(i), i + 1, i < 7 ? "Kyoto" : "Osaka"))
            .ToArray();
        var firstMay = ScheduleDayNavigation.Find(days, new DateOnly(2027, 4, 30), 1)!;
        Assert.Equal(new DateOnly(2027, 5, 1), firstMay.Date);
        Assert.Equal(8, firstMay.TripDayNumber);
        Assert.Equal("1", firstMay.NumberLabel);
        Assert.Equal(saturday, firstMay.WeekdayLabel);
        Assert.Contains(nextMonth, firstMay.SelectedDescription(null));
        Assert.EndsWith(" · Osaka", firstMay.SelectedDescription(null));
        var lastApril = ScheduleDayNavigation.Find(days, firstMay.Date, -1)!;
        Assert.Equal("30", lastApril.NumberLabel);
        Assert.Contains(firstMonth, lastApril.SelectedDescription(null));
        Assert.EndsWith(" · Kyoto", lastApril.SelectedDescription(null));
    }

    [Theory]
    [InlineData(ItineraryItemOwner.Traveler)]
    [InlineData(ItineraryItemOwner.Yuku)]
    public void Manual_and_curated_agendas_keep_fixed_bookings_distinct_from_flexible_ideas(ItineraryItemOwner owner)
    {
        var date = FirstDate.AddDays(7);
        var booking = new ScheduleItemDto(Guid.NewGuid(), null, ReservationType.Event, date,
            new(12, 30), date, new(13, 30), "Lunch", "Osaka", "Restaurant", "", "", "",
            null, null, null, null, null, null, ScheduleItemKind.ConfirmedReservation, owner,
            Flexibility: ItineraryFlexibility.ConfirmedReservation);
        var idea = booking with
        {
            Id = Guid.NewGuid(), Title = "Garden", StartsAt = new(9, 0), EndsAt = null,
            PlanningKind = ScheduleItemKind.Recommendation, TimePrecision = ItineraryTimePrecision.PeriodOnly,
            Flexibility = ItineraryFlexibility.Flexible, PeriodKey = "morning",
            RecommendationId = Guid.NewGuid(), ItemSource = ItineraryItemSource.YukuRecommendation
        };
        var trip = new TripScheduleDto(Guid.NewGuid(), "QA", "Japan", FirstDate, FirstDate.AddDays(13), [idea, booking]);
        var selected = ScheduleDayNavigation.Find(Days(14), FirstDate, 7)!;
        Assert.Equal([booking, idea], TripDayOverview.DayPlans(trip, selected.Date));
        Assert.Same(booking, TripDayOverview.FirstBooking(trip, selected.Date));
        Assert.Equal("12:30", TripDayOverview.PlanTimeLabel(booking, selected.Date));
        Assert.Equal(LocalizationResourceManager.Instance["UXAuditPeriodMorning"], TripDayOverview.PlanTimeLabel(idea, selected.Date));
        Assert.Null(TripDayOverview.Hotel(trip, selected.Date));
        Assert.Empty(TripDayOverview.DayPlans(trip, selected.Date.AddDays(-1)));
    }

    [Fact]
    public void Adjacent_selection_returns_the_real_day_objects_and_stops_at_both_trip_limits()
    {
        var days = Days(3);

        Assert.Null(ScheduleDayNavigation.Find(days, FirstDate, -1));
        Assert.Same(days[1], ScheduleDayNavigation.Find(days, FirstDate, 1));
        Assert.Same(days[0], ScheduleDayNavigation.Find(days, FirstDate.AddDays(1), -1));
        Assert.Same(days[2], ScheduleDayNavigation.Find(days, FirstDate.AddDays(1), 1));
        Assert.Null(ScheduleDayNavigation.Find(days, FirstDate.AddDays(2), 1));
        Assert.Same(days[2], ScheduleDayNavigation.Find(days, FirstDate.AddDays(2)));
    }

    [Fact]
    public void One_day_and_missing_selection_do_not_invent_neighbors_or_move_outside_the_trip()
    {
        var days = Days(1);

        Assert.Same(days[0], ScheduleDayNavigation.Find(days, FirstDate));
        Assert.Null(ScheduleDayNavigation.Find(days, FirstDate, -1));
        Assert.Null(ScheduleDayNavigation.Find(days, FirstDate, 1));
        Assert.Null(ScheduleDayNavigation.Find(days, null));
        Assert.Null(ScheduleDayNavigation.Find(days, FirstDate.AddDays(1), -1));
        Assert.Null(ScheduleDayNavigation.Find([], FirstDate));
    }

    [Fact]
    public void Center_uses_the_hotel_name_and_falls_back_to_city_without_losing_the_selected_date()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate.AddDays(1), 2, "Tokyo");

        Assert.Equal("20/10 · Yuku Hotel", day.SelectedLabel("  Yuku Hotel  "));
        Assert.Equal("20/10 · Tokyo", day.SelectedLabel(null));
        Assert.Equal("20/10 · Tokyo", day.SelectedLabel("  "));
        day.UpdateCity("Kyoto");
        Assert.Equal("20/10 · Kyoto", day.SelectedLabel(null));
        Assert.Equal("20/10 · Yuku Hotel", day.SelectedLabel("Yuku Hotel"));
    }

    [Theory]
    [InlineData("es", "Requiere pase")]
    [InlineData("en-US", "Pass required")]
    public void Locked_days_have_plain_dates_and_a_localized_accessible_description(string culture, string access)
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "", isLocked: true);

        LocalizationResourceManager.Instance.SetCulture(culture);
        Assert.Equal("19/10", day.SelectedLabel(null));
        Assert.Equal("19/10 · Hotel", day.SelectedLabel("Hotel"));
        Assert.Equal("D1", day.DayLabel);
        Assert.DoesNotContain("🔒", day.FullDateLabel);
        Assert.Equal("19", day.NumberLabel);
        Assert.Equal($"{day.FullDateLabel} · {access}", day.DisplayDescription);
        Assert.True(day.IsLocked);
        Assert.False(day.IsSelected);
    }

    [Theory]
    [InlineData("es", "octubre")]
    [InlineData("en-US", "October")]
    public void Accessible_description_has_the_full_localized_date_and_preserves_the_hotel_name(
        string culture, string month)
    {
        LocalizationResourceManager.Instance.SetCulture(culture);
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");

        Assert.Contains(month, day.FullDateLabel);
        Assert.Contains("2026", day.FullDateLabel);
        Assert.Equal(day.FullDateLabel + " · ホテル Yuku", day.SelectedDescription("ホテル Yuku"));
        Assert.Equal(day.FullDateLabel + " · Tokyo", day.SelectedDescription(null));
    }

    [Fact]
    public void Thirty_day_trip_accepts_a_direct_choice_without_selecting_intermediate_days()
    {
        var days = Days(30);
        days[0].IsSelected = true;

        Assert.Same(days[29], ScheduleDayNavigation.ResolveChoice(days, days[29]));
        Assert.Same(days[11], ScheduleDayNavigation.ResolveChoice(days, days[11]));
        Assert.Same(days[0], Assert.Single(days, day => day.IsSelected));
        Assert.Equal(FirstDate.AddDays(29), days[29].Date);
        Assert.Same(days[28], ScheduleDayNavigation.Find(days, days[29].Date, -1));
        Assert.Null(ScheduleDayNavigation.Find(days, days[29].Date, 1));
    }

    [Fact]
    public void Choice_rejects_missing_outside_and_old_trip_objects_even_when_the_date_matches()
    {
        var days = Days(30);
        var staleTripDay = new ScheduleDayFilterViewModel(days[29].Date, 30, "Kyoto");
        var outside = new ScheduleDayFilterViewModel(FirstDate.AddDays(30), 31, "Tokyo");

        Assert.Null(ScheduleDayNavigation.ResolveChoice(days, null));
        Assert.Null(ScheduleDayNavigation.ResolveChoice(days, staleTripDay));
        Assert.Null(ScheduleDayNavigation.ResolveChoice(days, outside));
        Assert.Null(ScheduleDayNavigation.ResolveChoice([], days[0]));
        Assert.Same(days[29], ScheduleDayNavigation.ResolveChoice(days.Select(day => day), days[29]));
    }

    [Fact]
    public void Locked_day_remains_navigable_without_losing_its_access_indicator()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate.AddDays(29), 30, "Tokyo", isLocked: true);

        Assert.Same(day, ScheduleDayNavigation.ResolveChoice([day], day));
        day.IsSelected = true;
        day.UpdateStay("Yuku Hotel");
        Assert.True(day.IsLocked);
        Assert.DoesNotContain("🔒", day.DisplayLabel);
        Assert.EndsWith(LocalizationResourceManager.Instance["KyotoDayRequiresPass"], day.DisplayDescription);
        Assert.Contains("Yuku Hotel", day.DisplayLabel);
    }

    [Fact]
    public void Selected_tile_shows_the_stay_and_collapses_to_date_while_preserving_its_metadata()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");
        var collapsedWidth = day.ItemWidth;
        day.UpdateStay("  ホテル Yuku  ");
        Assert.Equal(day.DateLabel, day.DisplayLabel);
        Assert.Equal(day.FullDateLabel, day.DisplayDescription);

        day.IsSelected = true;
        Assert.True(day.ItemWidth > collapsedWidth);
        Assert.Equal(day.DateLabel + " · ホテル Yuku", day.DisplayLabel);
        Assert.Equal(day.FullDateLabel + " · ホテル Yuku", day.DisplayDescription);
        day.IsSelected = false;
        Assert.Equal(collapsedWidth, day.ItemWidth);
        Assert.Equal(day.DateLabel, day.DisplayLabel);
        Assert.Equal(day.FullDateLabel, day.DisplayDescription);
        day.UpdateStay("Kyoto Hotel");
        day.IsSelected = true;
        Assert.Contains("Kyoto Hotel", day.DisplayLabel);
        day.UpdateStay(null);
        day.UpdateCity("Kyoto");
        Assert.Equal(day.DateLabel + " · Kyoto", day.DisplayLabel);
        Assert.Equal(day.FullDateLabel + " · Kyoto", day.DisplayDescription);
    }

    [Fact]
    public void Selection_and_place_changes_notify_the_visible_tile_bindings()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");
        var changes = new List<string?>();
        day.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        day.IsSelected = true;
        Assert.Contains(nameof(day.ItemWidth), changes);
        Assert.Contains(nameof(day.DisplayLabel), changes);
        Assert.Contains(nameof(day.DisplayDescription), changes);
        Assert.Contains(nameof(day.BackgroundColor), changes);
        changes.Clear();
        day.UpdateStay("Hotel");
        Assert.Contains(nameof(day.DisplayLabel), changes);
        Assert.Contains(nameof(day.DisplayDescription), changes);
        changes.Clear();
        day.UpdateStay(" Hotel ");
        Assert.Empty(changes);
        day.UpdateStay(null);
        changes.Clear();
        day.UpdateCity("Kyoto");
        Assert.Contains(nameof(day.City), changes);
        Assert.Contains(nameof(day.DisplayLabel), changes);
        Assert.Contains(nameof(day.DisplayDescription), changes);
        Assert.Contains("Kyoto", day.DisplayLabel);
    }

    [Fact]
    public void Map_action_is_available_only_for_the_selected_day_with_an_allowed_stay()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");
        var changes = new List<string?>();
        day.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        day.UpdateStay("Hotel", canOpenMap: true);
        Assert.False(day.CanOpenMap);
        day.IsSelected = true;
        Assert.True(day.CanOpenMap);
        Assert.Contains(nameof(day.CanOpenMap), changes);
        changes.Clear();
        day.UpdateStay("Hotel", canOpenMap: false);
        Assert.False(day.CanOpenMap);
        Assert.Contains(nameof(day.CanOpenMap), changes);
        day.UpdateStay("Hotel", canOpenMap: true);
        day.IsSelected = false;
        Assert.False(day.CanOpenMap);
        Assert.Equal(day.DateLabel, day.DisplayLabel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Enlarged_text_grows_the_tile_without_changing_its_date_place_selection_or_access(bool selected)
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Kyoto", isSelected: selected, isLocked: true);
        day.UpdateStay("ホテル Yuku", canOpenMap: true);
        var originalWidth = day.ItemWidth;
        var originalLabel = day.DisplayLabel;
        var originalDescription = day.DisplayDescription;
        var originalMapAccess = day.CanOpenMap;

        day.UpdateTextScale(3);

        Assert.True(day.ItemWidth > originalWidth);
        Assert.Equal(FirstDate, day.Date);
        Assert.Equal("Kyoto", day.City);
        Assert.True(day.IsLocked);
        Assert.Equal(selected, day.IsSelected);
        Assert.Equal(originalMapAccess, day.CanOpenMap);
        Assert.Equal(originalLabel, day.DisplayLabel);
        Assert.Equal(originalDescription, day.DisplayDescription);
        day.UpdateTextScale(1);
        Assert.Equal(originalWidth, day.ItemWidth);
    }

    [Fact]
    public void Scale_updates_notify_layout_once_and_selection_keeps_the_current_scaled_width()
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");
        var changes = new List<string?>();
        day.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        day.UpdateTextScale(2);
        Assert.Equal(nameof(day.ItemWidth), Assert.Single(changes));
        changes.Clear();
        day.UpdateTextScale(2);
        Assert.Empty(changes);
        var scaledWidth = day.ItemWidth;
        day.IsSelected = true;
        Assert.True(day.ItemWidth >= scaledWidth);
        day.IsSelected = false;
        Assert.Equal(scaledWidth, day.ItemWidth);
        day.UpdateTextScale(3);
        Assert.True(day.ItemWidth > scaledWidth);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(-2)]
    public void Invalid_or_smaller_text_scales_restore_normal_layout_without_repeated_notifications(double scale)
    {
        var day = new ScheduleDayFilterViewModel(FirstDate, 1, "Tokyo");
        var originalWidth = day.ItemWidth;
        day.UpdateTextScale(2);
        var changes = new List<string?>();
        day.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        day.UpdateTextScale(scale);

        Assert.True(double.IsFinite(day.ItemWidth));
        Assert.Equal(originalWidth, day.ItemWidth);
        Assert.Equal(nameof(day.ItemWidth), Assert.Single(changes));
        changes.Clear();
        day.UpdateTextScale(scale);
        Assert.Empty(changes);
    }

    private static ScheduleDayFilterViewModel[] Days(int count) => Enumerable.Range(0, count)
        .Select(index => new ScheduleDayFilterViewModel(FirstDate.AddDays(index), index + 1, "Tokyo")).ToArray();

    public void Dispose() => LocalizationResourceManager.Instance.SetCulture(_originalCulture);
}
