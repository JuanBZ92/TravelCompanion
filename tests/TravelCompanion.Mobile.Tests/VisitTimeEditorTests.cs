using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class VisitTimeEditorTests
{
    private static readonly DateOnly Day = new(2027, 5, 10);
    private static readonly RecommendationDto Place = new(Guid.NewGuid(), Guid.NewGuid(), "Museum", "culture",
        "Tokyo, Japan", "Synthetic", [], "low", 35, 139, 90, null, null, ContentAccessLevel.Free, [], null);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 5, 9, 20, 0, 0, TimeSpan.Zero); // 05:00 in Japan
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static TripScheduleDto Schedule(ItineraryEditorFixture f, int revision, params ScheduleItemDto[] items) =>
        new(f.Setup.TripId!.Value, "Test", "Japan", Day, Day.AddDays(6), items, revision);
    private static ScheduleItemDto Busy(int hour, TimeOnly until) => MobileSyncFixture.Item("Booked", hour) with
        { Date = Day, EndsAt = until, TimeZoneId = "Asia/Tokyo", PlanningKind = ScheduleItemKind.ConfirmedReservation };

    private static ScheduleItemDto Committed(ItineraryItemMutationRequest request) =>
        MobileSyncFixture.Item(request.Title, 9) with
        {
            Date = request.Date, StartsAt = request.StartsAt!.Value, EndsAt = request.EndsAt,
            TimeZoneId = request.TimeZoneId, DurationMinutes = request.DurationMinutes, RecommendationId = request.RecommendationId,
            PlanningKind = ScheduleItemKind.Recommendation, Owner = ItineraryItemOwner.Traveler, PeriodKey = request.PeriodKey
        };

    private static async Task<ItineraryItemEditorViewModel> OpenAsync(ItineraryEditorFixture f, Clock clock,
        params ScheduleItemDto[] items)
    {
        f.Setup = f.Setup with { Schedule = Schedule(f, 1, items) };
        var editor = f.NewEditor(clock);
        await editor.InitializePlaceAsync(Place);
        Assert.False(editor.HasError, editor.ErrorMessage);
        return editor;
    }

    private static void Pick(ItineraryItemEditorViewModel editor, Func<VisitChoice, bool> predicate) =>
        editor.ChooseVisitCommand.Execute(editor.Choices.First(predicate));

    private static void SelectVisit(ItineraryItemEditorViewModel editor, VisitSlot slot, bool booking = false)
    {
        if (editor.Step == VisitStep.Day) Pick(editor, c => c.Day == DateOnly.FromDateTime(slot.Start));
        if (editor.Step == VisitStep.Period) Pick(editor, c => c.Period == slot.Period);
        Pick(editor, c => c.Slot == slot);
        Pick(editor, c => c.Booking == booking);
        Assert.Equal(VisitStep.Review, editor.Step);
    }

    private static Task ConfirmAsync(ItineraryItemEditorViewModel editor, VisitSlot slot)
    {
        SelectVisit(editor, slot);
        return editor.SaveCommand.ExecuteAsync(null);
    }

    private static async Task UseFreeAsync(ItineraryEditorFixture f) =>
        await f.Session.SaveAsync(new(Guid.NewGuid(), "free@example.invalid", "Free", false, "local", f.Setup.TripId,
            AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.FreePreview,
            Capabilities: new(false, true, true, false, false),
            TrialAccess: new(true, TrialAccessState.Editing, null, null, 2, 0, "USD", null)
                { FreePolicy = FreeAccessPolicy.PersistentFree }));

    [Theory]
    [InlineData("es", "Kioto", "Té y café", "Vie", "Vas a estar en Kioto del 13 al 16 de mayo.")]
    [InlineData("en-US", "Kyoto", "Tea & coffee", "Fri", "You’ll be in Kyoto from May 13 to May 16.")]
    public async Task Cafe_guide_uses_the_actual_stay_and_expands_only_the_remaining_dates(
        string language, string city, string category, string weekday, string hint)
    {
        var resources = LocalizationResourceManager.Instance;
        var original = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(language);
            using var f = await ItineraryEditorFixture.CreateAsync();
            f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
            var editor = f.NewEditor(new Clock());
            await editor.InitializePlaceAsync(Place with
            {
                Title = "Kissa Aoi", Category = "Tea", Neighborhood = "Kyoto, Higashiyama, Japan",
                SuggestedDurationMinutes = 45
            });
            Assert.Equal(ExploreFilter.Tea, editor.Heading.Kind);
            Assert.Equal("Kissa Aoi", editor.Heading.Name);
            Assert.Equal($"{city} · Higashiyama", editor.Heading.Location);
            Assert.Equal(category, editor.Heading.Category);
            Assert.Equal("45 min", editor.Heading.Duration);
            Assert.Equal(hint, editor.GuideCopy);
            Assert.Equal(3, editor.DisplayChoices.Count);
            var middle = Assert.Single(editor.DisplayChoices, d => d.Suggested);
            Assert.Equal((weekday, "14", city), (middle.Weekday, middle.DayNumber, middle.Detail));
            Assert.Empty(editor.ExtraDays);
            Assert.Contains("7", editor.ToggleDaysText);
            editor.ShowAllDaysCommand.Execute(null);
            Assert.True(editor.AllDays);
            Assert.Equal(resources["VisitOnlySuggested"], editor.ToggleDaysText);
            Assert.Equal(4, editor.ExtraDays.Count);
            Assert.Equal(7, editor.DisplayChoices.Concat(editor.ExtraDays).Select(d => d.Day).Distinct().Count());
            editor.ShowAllDaysCommand.Execute(null);
            Assert.Empty(editor.ExtraDays);
            editor.ChooseVisitCommand.Execute(middle);
            Assert.Equal(VisitStep.Day, editor.Step); // An old card cannot advance the new grid.
            Pick(editor, d => d.Day == middle.Day);
            Assert.Equal(resources["VisitTeaHint"], editor.GuideCopy);
            Assert.Equal(["08:00 – 12:00", "12:00 – 15:00", "15:00 – 20:00", "20:00 – 23:00"],
                editor.DisplayChoices.Select(d => d.Detail));
            Pick(editor, d => d.Suggested);
            Assert.Equal(3, editor.DisplayChoices.Count);
            Assert.All(editor.DisplayChoices, t =>
            {
                Assert.Equal(t.Slot!.Start.ToString("HH:mm"), t.Label);
                Assert.Equal(TimeSpan.FromMinutes(45), t.Slot.End - t.Slot.Start);
                Assert.Equal("afternoon", t.Slot.Period);
                Assert.False(t.Picked);
            });
            Assert.True(editor.DisplayChoices[1].Suggested);
            Assert.NotNull(editor.FlexibleChoice);
            editor.ChooseVisitCommand.Execute(editor.FlexibleChoice);
            Assert.Equal([false, true], editor.DisplayChoices.Select(c => c.Booking!.Value));
            Pick(editor, d => d.Booking == true);
            Assert.Null(editor.FlexibleChoice);
            Assert.True(editor.NeedsBookingTime);
            var time = Assert.Single(editor.DisplayChoices, d => d.Suggested);
            editor.ChooseVisitCommand.Execute(time);
            Assert.Equal(VisitStep.Review, editor.Step);
            Assert.Equal([VisitStep.Day, VisitStep.Period, VisitStep.Time, VisitStep.Booking],
                editor.DisplayChoices.Select(d => d.Edit!.Value));
            Assert.Contains(time.Label, editor.SuccessSummary);
            Assert.Contains(resources["VisitWithBooking"], editor.SuccessSummary);
            Pick(editor, d => d.Edit == VisitStep.Time);
            Assert.Equal(time.Label, Assert.Single(editor.DisplayChoices, t => t.Picked).Label);
            editor.PreviousVisitStep();
            Assert.Empty(f.Writes);
            await editor.SaveCommand.ExecuteAsync(null);
            var receipt = Assert.IsType<VisitReceipt>(Assert.Single(Shell.Current.Navigations).Parameters["VisitReceipt"]);
            Assert.True(receipt.IsCurrent(f.Session));
            Assert.Equal(editor.SuccessSummary, receipt.Summary);
            Assert.Equal(editor.Heading, receipt.Heading);
            f.Session.Clear();
            Assert.False(receipt.IsCurrent(f.Session));
        }
        finally { resources.SetCulture(original); }
    }

    [Theory]
    [InlineData("es", "Podés agregar visitas en Tokio del 10 al 12 de mayo.")]
    [InlineData("en-US", "You can add visits in Tokyo from May 10 to May 12.")]
    public async Task Free_describes_the_editable_dates_without_shortening_the_stay(string language, string hint)
    {
        var resources = LocalizationResourceManager.Instance;
        var original = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(language);
            using var f = await ItineraryEditorFixture.CreateAsync();
            await UseFreeAsync(f);
            var editor = await OpenAsync(f, new());
            Assert.Equal(hint, editor.GuideCopy);
            Assert.Equal(3, editor.DisplayChoices.Count);
            Assert.False(editor.CanShowAllDays);
        }
        finally { resources.SetCulture(original); }
    }

    [Fact]
    public async Task Free_exposes_only_eligible_dates_even_when_the_place_city_is_later_in_the_trip()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await UseFreeAsync(f);
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock());
        await editor.InitializePlaceAsync(Place with { Neighborhood = "Kyoto, Japan" });
        Assert.False(editor.CanShowAllDays);
        editor.ShowAllDaysCommand.Execute(null);
        Assert.Empty(editor.ExtraDays);
        Assert.Equal(3, editor.DisplayChoices.Count);
        Assert.All(editor.DisplayChoices, d => Assert.InRange(d.Day!.Value, Day, Day.AddDays(2)));
        Assert.Equal(LocalizationResourceManager.Instance["VisitChooseDay"], editor.GuideCopy);
        Pick(editor, d => d.Day == Day.AddDays(2));
        editor.PreviousVisitStep();
        Assert.Equal(Day.AddDays(2), Assert.Single(editor.DisplayChoices, d => d.Picked).Day);
    }

    [Fact]
    public async Task Returning_from_a_later_day_reveals_its_card_and_cancelling_a_custom_clock_keeps_the_booking()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock());
        var day = Day.AddDays(5);
        await editor.InitializePlaceAsync(Place, day, gap: DayAgenda.OccupiedPeriod(day, "night"));
        Assert.Equal(VisitStep.Time, editor.Step);
        var slot = editor.Slots.First();
        SelectVisit(editor, slot, booking: true);
        Pick(editor, c => c.Edit == VisitStep.Day);
        Assert.True(editor.AllDays);
        Assert.Equal(day, Assert.Single(editor.ExtraDays, c => c.Picked).Day);
        editor.PreviousVisitStep();
        Pick(editor, c => c.Edit == VisitStep.Time);
        editor.PickAnotherTimeCommand.Execute(null);
        editor.Time = new(20, 15, 0);
        editor.PreviousVisitStep();
        Assert.Equal(VisitStep.Review, editor.Step);
        Assert.Equal(slot.Start.TimeOfDay, editor.Time);
        editor.PreviousVisitStep();
        Assert.Equal(VisitStep.Booking, editor.Step);
        Assert.True(Assert.Single(editor.DisplayChoices, c => c.Picked).Booking);
        Assert.Empty(f.Writes);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task City_and_explicit_day_respect_the_free_window_without_restricting_the_pass(bool free, bool explicitDay)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        if (free) await UseFreeAsync(f);
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock());
        var fourth = Day.AddDays(3);
        await editor.InitializePlaceAsync(Place with { Neighborhood = "Kyoto, Japan", CitySlug = "kyoto" },
            explicitDay ? fourth : null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        Assert.Equal(free ? Day.AddDays(2) : Day.AddDays(6), DateOnly.FromDateTime(editor.MaximumDate));
        var expected = free ? Day : fourth;
        Assert.Equal(expected, DateOnly.FromDateTime(editor.Date));
        Assert.NotEmpty(editor.Slots);
        Assert.All(editor.Slots, slot => Assert.Equal(expected, DateOnly.FromDateTime(slot.Start)));
        await ConfirmAsync(editor, editor.Slots[0]);
        Assert.Equal(expected, Assert.Single(f.Writes).Request.Date);
    }

    [Fact]
    public async Task Editing_review_day_then_back_keeps_all_answers_before_confirmation()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        Assert.False(editor.CanGoBack);
        var slot = editor.Slots.First();
        SelectVisit(editor, slot, booking: true);
        var review = editor.Choices.ToArray();
        Pick(editor, c => c.Edit == VisitStep.Day);
        Assert.True(editor.CanGoBack);
        editor.PreviousVisitStepCommand.Execute(null);
        Assert.Equal(VisitStep.Review, editor.Step);
        Assert.Equal(review, editor.Choices);
        Assert.Empty(f.Writes);
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(Day, saved.Date);
        Assert.Equal(slot.Period, saved.PeriodKey);
        Assert.Equal(TimeOnly.FromDateTime(slot.Start), saved.StartsAt);
        Assert.True(saved.IsPersonalReservation);
    }

    [Fact]
    public async Task Retry_loading_a_google_visit_preserves_its_locality_and_the_original_trip_moment()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = f.NewEditor(new Clock());
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var calls = 0;
        f.Api.FetchBuilderSetup = () => ++calls == 1
            ? throw new HttpRequestException() : Task.FromResult<BuilderTripSetupDto?>(f.Setup);
        var day = Day.AddDays(4);
        var gap = new DayGap("night", day.ToDateTime(new(20, 0)), day.ToDateTime(new(23, 0)));
        var google = Place with { Id = Guid.Empty, Provider = "Google", ProviderPlaceId = "osaka-test",
            Locality = "Osaka", Neighborhood = "Street, Japan" };
        await editor.InitializePlaceAsync(google, day, gap: gap);
        Assert.True(editor.ShowRetry);
        await editor.RetryPlaceCommand.ExecuteAsync(null);
        Assert.Equal(VisitStep.Time, editor.Step);
        Assert.Equal("Kyoto", editor.CurrentCity);
        await ConfirmAsync(editor, editor.Slots.First());
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(("osaka-test", "Osaka", day, "night"),
            (saved.GooglePlaceId, saved.City, saved.Date, saved.PeriodKey));
    }

    [Fact]
    public async Task Changing_a_day_from_review_preserves_the_booking_and_requests_a_replacement_for_a_conflict()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var tomorrow = Day.AddDays(1);
        var editor = await OpenAsync(f, new(), Busy(8, new(10, 0)) with { Date = tomorrow });
        SelectVisit(editor, editor.Slots.First(), true);
        Pick(editor, c => c.Edit == VisitStep.Day);
        Pick(editor, c => c.Day == tomorrow);
        Assert.Equal(VisitStep.Time, editor.Step);
        Assert.True(editor.IsPersonalReservation);
        Pick(editor, c => c.Slot is not null);
        Assert.Equal(VisitStep.Review, editor.Step);
        Assert.Empty(f.Writes);
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.True(saved.IsPersonalReservation);
        Assert.Equal(tomorrow, saved.Date);
        Assert.Equal(new TimeOnly(10, 0), saved.StartsAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Guided_visit_returns_to_time_only_for_a_booking_and_preserves_a_flexible_moment(bool booking)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        Assert.True(editor.CanShowAllDays);
        editor.ShowAllDaysCommand.Execute(null);
        Pick(editor, c => c.Day == Day.AddDays(5));
        Assert.Equal(4, editor.Choices.Count);
        Assert.Single(editor.Choices, choice => choice.Suggested);
        Pick(editor, c => c.Period == "afternoon");
        Pick(editor, c => c.Slot is null);
        Pick(editor, c => c.Booking == booking);
        if (booking)
        {
            Assert.True(editor.NeedsBookingTime);
            Assert.Equal(LocalizationResourceManager.Instance["VisitExactRequired"], editor.Question);
            Assert.All(editor.Choices, choice => Assert.NotNull(choice.Slot));
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Empty(f.Writes);
            Pick(editor, c => c.Slot is not null);
        }
        Assert.Equal(VisitStep.Review, editor.Step);
        Assert.False(editor.CanKeepPlace);
        Assert.Empty(f.Writes);
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(booking, saved.UseExactTime);
        Assert.Equal(booking, saved.StartsAt.HasValue);
        Assert.Equal(booking, saved.IsPersonalReservation == true);
        Assert.Equal("afternoon", saved.PeriodKey);
        Assert.Equal(Day.AddDays(5), saved.Date);
    }

    [Fact]
    public async Task A_restaurant_requires_an_explicit_day_and_cancelling_the_guide_cannot_write()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock());
        await editor.InitializePlaceAsync(Place with { Category = "Food" });
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Empty(f.Writes);
        Pick(editor, choice => choice.Day == Day);
        Assert.Equal("midday", Assert.Single(editor.Choices, choice => choice.Suggested).Period);
        editor.PreviousVisitStep();
        Assert.Equal(VisitStep.Day, editor.Step);
        await editor.CancelCommand.ExecuteAsync(null);
        Assert.Empty(f.Writes);
    }

    [Fact]
    public async Task Free_revalidates_manual_date_and_allows_the_last_editable_day()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await UseFreeAsync(f);
        var editor = await OpenAsync(f, new());
        Assert.DoesNotContain(editor.Choices, choice => choice.Day > Day.AddDays(2));
        Pick(editor, c => c.Day == Day.AddDays(2));
        Pick(editor, c => c.Period == "morning");
        Pick(editor, c => c.Slot is not null);
        Pick(editor, c => c.Booking == false);
        editor.Date = Day.AddDays(3).ToDateTime(TimeOnly.MinValue);
        Assert.Empty(editor.Slots);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["FreePlanningLockedDay"], editor.ErrorMessage);
        Assert.Empty(f.Writes);
        editor.Date = Day.AddDays(2).ToDateTime(TimeOnly.MinValue);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(Day.AddDays(2), Assert.Single(f.Writes).Request.Date);
    }

    [Fact]
    public async Task Elapsed_free_days_keep_the_undated_save_available_without_a_visit()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await UseFreeAsync(f);
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock { Now = new Clock().Now.AddDays(3) });
        await editor.InitializePlaceAsync(Place);
        Assert.Empty(editor.Slots);
        Assert.False(editor.CanChooseTime);
        Assert.True(editor.CanKeepPlace);
        Assert.Equal(LocalizationResourceManager.Instance["FreePlanningLockedDay"], editor.ErrorMessage);
        await editor.KeepPlaceCommand.ExecuteAsync(null);
        Assert.True(new FavoritesService(f.Session, f.Api).IsFavorite(Place.Id));
        Assert.Empty(f.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Only_confirming_the_review_posts_the_full_interval(bool free)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        if (free) await UseFreeAsync(f);
        var editor = await OpenAsync(f, new(), Busy(7, new(9, 15)));
        Assert.True(editor.Slots.Count >= 2);
        var first = editor.Slots[0];
        Assert.Equal(new TimeOnly(9, 15), TimeOnly.FromDateTime(first.Start));
        Assert.Equal(TimeSpan.FromMinutes(90), first.End - first.Start);
        Shell.Current.Confirm = () => throw new InvalidOperationException("No prompt expected.");
        SelectVisit(editor, first);
        Assert.Empty(f.Writes);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        var saved = Assert.Single(f.Writes).Request;
        Assert.True(saved.UseExactTime);
        Assert.Equal(new TimeOnly(9, 15), saved.StartsAt);
        Assert.Equal(new TimeOnly(10, 45), saved.EndsAt);
        Assert.Equal(90, saved.DurationMinutes);
        Assert.Equal("Asia/Tokyo", saved.TimeZoneId);
        Assert.Equal(f.Setup.TripId, saved.ExpectedTripId);
        Assert.Equal(Place.Id, saved.RecommendationId);
        Assert.False(saved.ConfirmOverlap);
        Assert.Equal(1, saved.ExpectedRevision);
        Assert.NotEmpty(saved.IdempotencyKey);
        var landing = Assert.Single(Shell.Current.Navigations);
        Assert.Equal("//main/schedule", landing.Route);
        Assert.Equal(Day, landing.Parameters["InitialDate"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Quick_add_can_be_undone_when_the_refreshed_agenda_closes_its_sheet(bool booking)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        Guid? undoTarget = null;
        f.Bootstrap.OnScheduleItemUpdated = (item, revision) =>
        {
            undoTarget = RecentItineraryAddition.Find(f.Session, Schedule(f, revision, item))?.ItemId;
            editor.StopSheet();
        };
        SelectVisit(editor, editor.Slots[0], booking);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Single(f.Writes);
        Assert.Equal(f.Saved!.Id, undoTarget);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Personal_plan_from_empty_results_prefills_the_chosen_interval_and_returns_to_its_day()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var clock = new Clock();
        var date = Day.AddDays(1);
        var visit = Busy(8, new(9, 30)) with { Date = date, EndsOn = date, StartsAt = new(8, 45) };
        f.Setup = f.Setup with { Schedule = Schedule(f, 1, visit) };
        var gap = DayAgenda.Gaps(f.Setup.Schedule, date, clock.Now).First();
        var editor = f.NewEditor(clock);
        await editor.InitializeManualAsync(date, gap.Period, gap: gap);
        Assert.True(editor.UseExactTime);
        Assert.Equal("45", editor.DurationMinutes);
        editor.TitleText = "Personal plan";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        var request = Assert.Single(f.Writes).Request;
        Assert.Equal(new TimeOnly(8, 0), request.StartsAt);
        Assert.Equal(new TimeOnly(8, 45), request.EndsAt);
        Assert.Equal(date, Assert.Single(Shell.Current.Navigations).Parameters["InitialDate"]);
    }

    [Fact]
    public async Task Occupied_morning_keeps_one_add_action_and_accepts_a_visit_on_either_side()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var clock = new Clock();
        var cafe = Busy(8, new(9, 30)) with { StartsAt = new(8, 45), DurationMinutes = 45 };
        var date = Day.AddDays(1);
        f.Setup = f.Setup with { Schedule = Schedule(f, 1, cafe with { Date = date, EndsOn = date }) };
        var rows = DayAgenda.Build(f.Setup.Schedule, date, clock.Now);
        var timeline = DayAgenda.Timeline(rows, true, clock.Now.DateTime);
        Assert.Equal(cafe.Id, timeline[0].Item!.Id);
        Assert.Equal("morning", Assert.Single(timeline, r => r.IsAdd).AddPeriod);
        Assert.Equal(["midday", "afternoon", "night"], timeline.Where(r => r.IsGap).Select(r => r.Gap!.Period));
        var intervals = DayAgenda.Intervals(rows, "morning");
        Assert.Equal(["08:00 – 08:45", "09:30 – 12:00"], intervals.Select(g => g.Range));
        Assert.All(intervals, gap => Assert.Equal(TripDayOverview.PeriodLabel("morning"), gap.Label));

        foreach (var gap in intervals)
        {
            var editor = f.NewEditor(clock);
            await editor.InitializePlaceAsync(Place with { Id = Guid.NewGuid(), SuggestedDurationMinutes = 45 }, date, gap: gap);
            Assert.NotEmpty(editor.Slots);
            Assert.All(editor.Slots, slot => Assert.True(slot.Start >= gap.Start && slot.End <= gap.End));
            await ConfirmAsync(editor, editor.Slots[0]);
            Assert.False(editor.HasError, editor.ErrorMessage);
            var request = f.Writes.Last().Request;
            Assert.Equal(date, request.Date);
            Assert.Equal("morning", request.PeriodKey);
            Assert.Equal(TimeOnly.FromDateTime(gap.Start), request.StartsAt);
            f.Setup = f.Setup with { Schedule = Schedule(f, f.Setup.Revision, [.. f.Setup.Schedule!.Items, f.Saved!]) };
        }
        var updated = DayAgenda.Build(f.Setup.Schedule!, date, clock.Now);
        var after = DayAgenda.Timeline(updated, true, clock.Now.DateTime);
        Assert.Equal(3, after.Count(r => r.IsStop));
        Assert.Single(after, r => r.IsAdd);
        Assert.Equal("10:15 – 12:00", Assert.Single(DayAgenda.Intervals(updated, "morning")).Range);
    }

    [Fact]
    public async Task Nearby_options_intersect_the_chosen_interval_and_release_it_when_switching_days()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        f.Setup = f.Setup with { Schedule = Schedule(f, 1, Busy(7, new(9, 15))) };
        var editor = f.NewEditor(new Clock());
        var gap = new DayGap("morning", Day.ToDateTime(new(9, 30)), Day.ToDateTime(new(11, 45)));
        await editor.InitializePlaceAsync(Place, Day, gap: gap);
        Assert.Equal(gap.Start, Assert.Single(editor.Slots).Start);
        editor.PickAnotherTimeCommand.Execute(null);
        editor.Date = Day.AddDays(1).ToDateTime(TimeOnly.MinValue);
        Assert.True(editor.Slots.Count >= 2);
        Assert.Equal(new TimeOnly(8, 0), TimeOnly.FromDateTime(editor.Slots[0].Start));
    }

    [Fact]
    public async Task Manual_time_requires_the_full_visit_to_fit_the_selected_period_after_switching_days()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new(), Busy(7, new(23, 30)));
        Assert.True(editor.NoSlots);
        Pick(editor, c => c.Day == Day.AddDays(1));
        Pick(editor, c => c.Period == "morning");
        editor.PickAnotherTimeCommand.Execute(null);
        editor.Time = new(11, 45, 0);
        editor.ApplyCustomTimeCommand.Execute(null);
        Assert.Equal(VisitStep.Time, editor.Step);
        Assert.Equal(string.Format(LocalizationResourceManager.Instance["VisitFitHint"], 90), editor.ErrorMessage);
        Assert.Empty(f.Writes);
        editor.Time = new(10, 30, 0);
        editor.ApplyCustomTimeCommand.Execute(null);
        Pick(editor, c => c.Booking == false);
        await editor.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(f.Writes).Request;
        Assert.Equal(Day.AddDays(1), saved.Date);
        Assert.Equal(new TimeOnly(12, 0), saved.EndsAt);
        Assert.Equal(saved.Date, Assert.Single(Shell.Current.Navigations).Parameters["InitialDate"]);
    }

    [Theory]
    [InlineData("out-of-trip")]
    [InlineData("elapsed")]
    [InlineData("overlap")]
    [InlineData("overnight")]
    public async Task Invalid_or_elapsed_slot_never_posts(string reason)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var clock = new Clock();
        var editor = await OpenAsync(f, clock, Busy(7, new(9, 20)));
        Pick(editor, c => c.Day == Day);
        Pick(editor, c => c.Period == (reason == "overnight" ? "night" : "morning"));
        editor.PickAnotherTimeCommand.Execute(null);
        editor.Time = reason switch
        {
            "overnight" => new(23, 30, 0),
            "overlap" => new(8, 30, 0),
            _ => new(10, 30, 0)
        };
        if (reason == "out-of-trip") editor.Date = Day.AddDays(9).ToDateTime(TimeOnly.MinValue);
        if (reason == "elapsed") clock.Now = clock.Now.AddHours(8);
        editor.ApplyCustomTimeCommand.Execute(null);
        var expected = reason == "overnight" ? string.Format(LocalizationResourceManager.Instance["VisitFitHint"], 90)
            : LocalizationResourceManager.Instance["VisitSlotTaken"];
        Assert.Equal(expected, editor.ErrorMessage);
        Assert.Equal(VisitStep.Time, editor.Step);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Empty(f.Writes);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_the_trip_saving_without_date_keeps_an_existing_favorite_and_never_creates_a_visit(bool alreadySaved)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        f.Setup = f.Setup with { Schedule = Schedule(f, 1) };
        var editor = f.NewEditor(new Clock { Now = new Clock().Now.AddDays(10) });
        await editor.InitializePlaceAsync(Place);
        Assert.False(editor.CanChooseTime);
        Assert.Equal(LocalizationResourceManager.Instance["VisitOnlyUpcoming"], editor.ErrorMessage);
        var favorites = new FavoritesService(f.Session, f.Api);
        if (alreadySaved) await favorites.SaveAsync(Place.Id);
        var requests = 0;
        f.Api.SaveFavorite = (_, _, adding) =>
        {
            Assert.True(adding);
            requests++;
            return Task.FromResult(ApiCallStatus.TransientFailure);
        };
        var dismissed = false;
        editor.DismissSheet = () => dismissed = true;
        await editor.KeepPlaceCommand.ExecuteAsync(null);
        Assert.True(dismissed);
        Assert.Equal(alreadySaved ? 0 : 1, requests);
        Assert.True(favorites.IsFavorite(Place.Id));
        Assert.Empty(f.Writes);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_server_conflict_refreshes_the_actual_day_without_forcing_creation(bool overlap)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        var calls = 0;
        f.Api.SaveItinerary = (_, request) =>
        {
            Assert.False(request.ConfirmOverlap);
            calls++;
            f.Setup = f.Setup with { Revision = 2, Schedule = Schedule(f, 2, Busy(7, new(13, 0))) };
            return Task.FromResult<ItineraryItemMutationResponse?>(new(false, "", 2, HasOverlap: overlap));
        };
        Shell.Current.Confirm = () => Task.FromResult(true);
        await ConfirmAsync(editor, editor.Slots[0]);
        Assert.Equal(1, calls);
        Assert.True(editor.NoSlots);
        Assert.True(editor.HasError);
        editor.PreviousVisitStep();
        Pick(editor, c => c.Period == "midday");
        Assert.Equal(new TimeOnly(13, 0), TimeOnly.FromDateTime(editor.Slots[0].Start));
        Assert.Empty(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Double_tap_and_lost_ack_reuse_the_key_leaving_one_numbered_stop(bool newerRevision)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var keys = new List<string>();
        var committed = new Dictionary<string, ScheduleItemDto>();
        f.Api.SaveItinerary = async (_, request) =>
        {
            keys.Add(request.IdempotencyKey);
            if (!committed.TryGetValue(request.IdempotencyKey, out var item))
            {
                item = committed[request.IdempotencyKey] = Committed(request);
                f.Setup = f.Setup with { Revision = newerRevision ? 3 : 2,
                    Schedule = Schedule(f, newerRevision ? 3 : 2, item) };
            }
            if (keys.Count == 1) { await release.Task; throw new HttpRequestException("Acknowledgement lost."); }
            return new(true, "", f.Setup.Revision, item) { CreationRevision = 2 };
        };
        var slot = editor.Slots[0];
        var submission = ConfirmAsync(editor, slot);
        try { await editor.SaveCommand.ExecuteAsync(null); }
        finally { release.SetResult(); }
        await submission.WaitAsync(TimeSpan.FromSeconds(4));
        Assert.True(editor.ShowRetry);
        Assert.Equal(LocalizationResourceManager.Instance["VisitPending"], editor.ErrorMessage);
        await editor.RetryPlaceCommand.ExecuteAsync(null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        Assert.Equal(2, keys.Count);
        Assert.Equal(keys[0], keys[1]);
        var only = Assert.Single(committed).Value;
        var schedule = f.Setup.Schedule!;
        var row = Assert.Single(DayAgenda.Build(schedule, Day, new Clock().Now), r => r.IsStop);
        Assert.Equal(1, row.Stop!.Number);
        Assert.Equal(only.Id, row.Item!.Id);
        var undo = RecentItineraryAddition.Find(f.Session, schedule);
        if (newerRevision) Assert.Null(undo);
        else Assert.Equal(only.Id, undo?.ItemId);
        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal(Day, navigation.Parameters["InitialDate"]);
        Assert.Equal(!newerRevision, navigation.Parameters.ContainsKey("VisitReceipt"));
    }

    [Fact]
    public async Task Unconfirmed_booking_returns_to_the_saved_day_without_a_misleading_receipt()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        f.Api.SaveItinerary = (_, request) => Task.FromResult<ItineraryItemMutationResponse?>(
            new(true, "", 2, Committed(request)) { CreationRevision = 2 });
        SelectVisit(editor, editor.Slots[0], booking: true);
        await editor.SaveCommand.ExecuteAsync(null);

        var navigation = Assert.Single(Shell.Current.Navigations);
        Assert.Equal(Day, navigation.Parameters["InitialDate"]);
        Assert.False(navigation.Parameters.ContainsKey("VisitReceipt"));
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("logout")]
    [InlineData("other-login")]
    [InlineData("other-trip")]
    [InlineData("expire")]
    [InlineData("read-only")]
    public async Task A_response_after_cancellation_or_access_change_cannot_publish_or_navigate(string reason)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        var editor = await OpenAsync(f, new());
        var reply = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        f.Api.SaveItinerary = async (_, request) =>
        {
            calls++;
            await reply.Task;
            return new(true, "", 2, Committed(request));
        };
        var operation = ConfirmAsync(editor, editor.Slots[0]);
        Assert.Equal(1, calls);
        Assert.False(editor.ShowRetry);
        Assert.Equal(LocalizationResourceManager.Instance["VisitSaving"], editor.VisitBusyText);
        if (reason == "cancel") editor.StopSheet();
        if (reason == "logout") f.Session.Clear();
        if (reason == "other-login") await f.Session.SaveAsync(new(Guid.NewGuid(), "other@example.invalid", "Other",
            false, "other", f.Setup.TripId, AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
        if (reason == "other-trip") f.Session.MarkTripConfigured(Guid.NewGuid());
        if (reason == "expire") f.Session.ExpireIfCurrent(f.Session.ContextVersion);
        if (reason == "read-only") f.Session.ApplySyncState(new(new(true, false, false, false, false),
            DateTimeOffset.UtcNow.AddDays(1), f.Setup.TripId, null, null, 1, 1, 1, 1, 1,
            AccessMode: SessionAccessMode.BuilderReadOnly));
        reply.SetResult();
        await operation.WaitAsync(TimeSpan.FromSeconds(4));
        Assert.Empty(f.Bootstrap.Confirmations);
        Assert.Empty(Shell.Current.Navigations);
    }
}
