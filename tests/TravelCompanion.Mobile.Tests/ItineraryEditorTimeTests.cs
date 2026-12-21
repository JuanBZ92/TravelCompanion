using System.Globalization;
using System.Text.Json;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ItineraryEditorTimeTests
{
    private static readonly DateOnly TravelDay = new(2027, 5, 13);
    private static readonly DateTimeOffset BeforeTrip = new(2027, 5, 10, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Isolated_preview_does_not_request_permission_or_claim_delivery()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        await fixture.Editor.InitializeManualAsync(TravelDay, "morning");
        await fixture.Editor.TestReminderCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["ItemReminderPreviewOnly"], fixture.Editor.ReminderHint);
        Assert.Equal(fixture.Editor.ReminderHint, fixture.Editor.StatusMessage);
        Assert.True(string.IsNullOrEmpty(fixture.Editor.ErrorMessage));
    }

    [Theory]
    [InlineData("es", "Zona horaria del plan", "Avisos previstos")]
    [InlineData("en-US", "Plan time zone", "Expected reminders")]
    public async Task Train_keeps_Tokyo_time_while_reminders_follow_the_phone(string culture, string label, string hint)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            using var fixture = await ItineraryEditorFixture.CreateAsync();
            var editor = fixture.Editor;
            await editor.InitializeManualAsync(TravelDay, "morning");
            editor.TitleText = "Tokyo → Kyoto";
            editor.UseExactTime = true;
            editor.Time = new(9, 0, 0);
            editor.DurationMinutes = "135";
            editor.ReminderEnabled = true;
            editor.RefreshReminderPreview(BeforeTrip, TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris"));
            Assert.StartsWith(label, editor.ReservationTimeZoneLabel);
            Assert.StartsWith(hint, editor.ReminderPreview);
            Assert.Contains("Europe/Paris", editor.ReminderPreview);
            Assert.Contains(Local(12, 23, 0), editor.ReminderPreview);
            Assert.Contains(Local(13, 1, 15), editor.ReminderPreview);
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.False(editor.HasError, editor.ErrorMessage);
            var creation = Assert.Single(fixture.Writes);
            Assert.Null(creation.Id);
            AssertTrain(creation.Request);
            Assert.Null(creation.Request.TransferDestinationCity);
            Assert.True(creation.Request.ReminderEnabled);
            var saved = Assert.IsType<ScheduleItemDto>(fixture.Saved);

            var reopened = fixture.NewEditor();
            await reopened.InitializeExistingAsync(saved);
            reopened.RefreshReminderPreview(BeforeTrip, TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
            Assert.Contains("America/New_York", reopened.ReminderPreview);
            Assert.Contains(Local(12, 17, 0), reopened.ReminderPreview);
            Assert.Contains(Local(12, 19, 15), reopened.ReminderPreview);
            Assert.Contains("Asia/Tokyo", reopened.ReservationTimeZoneLabel);
            Assert.Equal(TravelDay, DateOnly.FromDateTime(reopened.Date));
            Assert.Equal(new TimeSpan(9, 0, 0), reopened.Time);
            Assert.Equal("135", reopened.DurationMinutes);
            reopened.RefreshReminderPreview(new DateTimeOffset(2027, 5, 12, 21, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
            Assert.DoesNotContain(Local(12, 21, 0), reopened.ReminderPreview);
            Assert.Contains(Local(12, 23, 15), reopened.ReminderPreview);
            reopened.RefreshReminderPreview(new DateTimeOffset(2027, 5, 12, 23, 15, 0, TimeSpan.Zero), TimeZoneInfo.Utc);
            Assert.Equal(resources["ItemNoUpcomingReminder"], reopened.ReminderPreview);
            reopened.TitleText += " QA";
            reopened.ReminderEnabled = false;
            Assert.Empty(reopened.ReminderPreview);
            await reopened.SaveCommand.ExecuteAsync(null);
            Assert.False(reopened.HasError, reopened.ErrorMessage);
            Assert.Equal(2, fixture.Writes.Count);
            var edit = fixture.Writes[1];
            Assert.Equal(saved.Id, edit.Id);
            AssertTrain(edit.Request);
            Assert.False(edit.Request.ReminderEnabled);
        }
        finally { resources.SetCulture(previous); }
    }

    [Theory]
    [InlineData("es", "Traslado de Tokyo a Kyoto")]
    [InlineData("en-US", "Transfer from Tokyo to Kyoto")]
    public async Task Explicit_transfer_survives_reload_can_move_and_can_be_removed(string culture, string label)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            using var fixture = await ItineraryEditorFixture.CreateAsync();
            var editor = fixture.Editor;
            await editor.InitializeManualAsync(TravelDay, "night");
            Assert.True(editor.CanChooseTransfer);
            Assert.False(editor.IsTransfer);
            Assert.Equal(label, editor.TransferChoiceLabel);
            editor.TitleText = "Train 7";
            editor.IsTransfer = true;
            Assert.True(editor.ShowTransferTimes);
            Assert.False(editor.IsOrdinaryPlan);
            Assert.True(editor.UseExactTime);
            editor.Time = new(9, 0, 0);
            editor.ArrivalTime = new(11, 15, 0);
            editor.ReminderEnabled = true;
            editor.RefreshReminderPreview(BeforeTrip, TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris"));
            Assert.Contains(Local(12, 23, 0), editor.ReminderPreview);
            Assert.Contains(Local(13, 1, 15), editor.ReminderPreview);
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.False(editor.HasError, editor.ErrorMessage);
            var creation = Assert.Single(fixture.Writes).Request;
            AssertTrain(creation);
            Assert.Equal("Tokyo", creation.City);
            Assert.Equal("Kyoto", creation.TransferDestinationCity);
            Assert.Equal("morning", creation.PeriodKey);
            Assert.Equal(ItineraryFlexibility.FixedByTraveler, creation.Flexibility);

            var item = JsonSerializer.Deserialize<ScheduleItemDto>(JsonSerializer.Serialize(fixture.Saved))!;
            var reopened = fixture.NewEditor();
            await reopened.InitializeExistingAsync(item);
            Assert.True(reopened.IsTransfer);
            Assert.Equal(label, reopened.TransferChoiceLabel);
            Assert.Equal(new TimeSpan(11, 15, 0), reopened.ArrivalTime);
            reopened.Time = new(15, 0, 0);
            reopened.ArrivalTime = new(17, 35, 0);
            await reopened.SaveCommand.ExecuteAsync(null);
            Assert.False(reopened.HasError, reopened.ErrorMessage);
            var move = fixture.Writes[1];
            Assert.Equal(item.Id, move.Id);
            Assert.Equal("Kyoto", move.Request.TransferDestinationCity);
            Assert.Equal("afternoon", move.Request.PeriodKey);
            Assert.Equal(new TimeOnly(15, 0), move.Request.StartsAt);
            Assert.Equal(new TimeOnly(17, 35), move.Request.EndsAt);
            Assert.Equal(155, move.Request.DurationMinutes);

            var ordinary = fixture.NewEditor();
            await ordinary.InitializeExistingAsync(fixture.Saved!);
            ordinary.IsTransfer = false;
            await ordinary.SaveCommand.ExecuteAsync(null);
            Assert.False(ordinary.HasError, ordinary.ErrorMessage);
            var remove = fixture.Writes[2];
            Assert.Equal(item.Id, remove.Id);
            Assert.Null(remove.Request.TransferDestinationCity);
            Assert.Equal("Train 7", remove.Request.Title);
            Assert.Equal(move.Request.EndsAt, remove.Request.EndsAt);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Arrival_day_uses_second_base_and_invalid_transfer_is_never_silently_downgraded()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var segments = fixture.Setup.Segments;
        fixture.Setup = fixture.Setup with { Segments = [segments[1] with { HotelName = null }, segments[0]] };
        var days = TripDayOverview.DayBases(fixture.Setup);
        Assert.Equal("Kyoto", days[TravelDay].City);
        Assert.Null(days[TravelDay].HotelName);
        Assert.Equal("Sakura QA", days[TravelDay.AddDays(-1)].HotelName);
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(TravelDay.AddDays(-1), "morning");
        Assert.False(editor.CanChooseTransfer);
        editor.Date = TravelDay.ToDateTime(TimeOnly.MinValue);
        Assert.True(editor.CanChooseTransfer);
        editor.IsTransfer = true;
        editor.TitleText = "Train";
        editor.Time = new(9, 0, 0);
        editor.ArrivalTime = new(8, 59, 0);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["ItemTransferTimeInvalid"], editor.ErrorMessage);
        editor.ArrivalTime = new(11, 15, 0);
        editor.Date = editor.Date.AddDays(1);
        Assert.False(editor.CanChooseTransfer);
        Assert.False(editor.ShowTransferTimes);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["ItemTransferDayInvalid"], editor.ErrorMessage);
        Assert.Empty(fixture.Writes);
        editor.Date = editor.Date.AddDays(-1);
        await editor.SaveCommand.ExecuteAsync(null);
        AssertTrain(Assert.Single(fixture.Writes).Request);
    }

    [Theory]
    [InlineData("es", "Editar traslado", "Tren de prueba", "Avisarme antes de salir")]
    [InlineData("en-US", "Edit transfer", "Test bus", "Remind me before departure")]
    public async Task Transfer_keeps_the_traveler_title_and_real_cities_without_inventing_station_names(
        string culture, string expectedTitle, string vehicleTitle, string reminder)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            using var fixture = await ItineraryEditorFixture.CreateAsync();
            var editor = fixture.Editor;
            await editor.InitializeManualAsync(TravelDay, "morning");
            editor.TitleText = vehicleTitle;
            editor.IsTransfer = true;
            editor.Time = new(10, 15, 0);
            editor.ArrivalTime = new(10, 45, 0);
            Assert.Equal("Tokyo", editor.TransferOrigin);
            Assert.Equal("Kyoto", editor.TransferDestination);
            Assert.False(editor.ShowPlaceArea);
            editor.ToggleTransferPlaceCommand.Execute(null);
            Assert.True(editor.ShowPlaceArea);
            editor.ToggleTransferPlaceCommand.Execute(null);
            Assert.True(editor.CanChooseReminder);
            Assert.Equal(reminder, editor.ReminderQuestion);
            editor.ReminderEnabled = true;
            await editor.SaveCommand.ExecuteAsync(null);
            var request = Assert.Single(fixture.Writes).Request;
            Assert.Equal(vehicleTitle, request.Title);
            Assert.Equal("Tokyo", request.City);
            Assert.Equal("Kyoto", request.TransferDestinationCity);
            Assert.True(string.IsNullOrEmpty(request.LocationName));
            Assert.True(string.IsNullOrEmpty(request.Address));
            Assert.Equal(30, request.DurationMinutes);
            Assert.Equal("Asia/Tokyo", request.TimeZoneId);
            Assert.True(request.ReminderEnabled);
            var restored = fixture.NewEditor();
            await restored.InitializeExistingAsync(Assert.IsType<ScheduleItemDto>(fixture.Saved));
            Assert.Equal(expectedTitle, restored.EditorTitle);
            Assert.Equal(vehicleTitle, restored.TitleText);
            Assert.Equal("Tokyo", restored.TransferOrigin);
            Assert.Equal("Kyoto", restored.TransferDestination);
            Assert.True(restored.ReminderEnabled);
            restored.ArrivalTime = new(10, 0, 0);
            Assert.False(restored.CanChooseReminder);
            Assert.Empty(restored.ReminderPreview);
            await restored.CancelCommand.ExecuteAsync(null);
            Assert.Single(fixture.Writes);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Moving_the_transfer_rebuilds_both_city_labels_and_never_previews_an_invalid_day()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var segments = fixture.Setup.Segments;
        var next = TravelDay.AddDays(2);
        fixture.Setup = fixture.Setup with
        {
            Segments = [segments[0], segments[1] with { EndsOn = next }, new("Osaka", next, next.AddDays(1))]
        };
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(TravelDay, "morning");
        editor.TitleText = "Trip QA";
        editor.IsTransfer = true;
        editor.ReminderEnabled = true;
        Assert.Equal("Tokyo", editor.TransferOrigin);
        Assert.Equal("Kyoto", editor.TransferDestination);
        editor.Date = editor.Date.AddDays(1);
        Assert.True(editor.TransferDayInvalid);
        Assert.Empty(editor.TransferOrigin);
        Assert.Empty(editor.TransferDestination);
        Assert.False(editor.CanChooseReminder);
        Assert.Empty(editor.ReminderPreview);
        editor.Date = next.ToDateTime(TimeOnly.MinValue);
        Assert.Equal("Kyoto", editor.TransferOrigin);
        Assert.Equal("Osaka", editor.TransferDestination);
        Assert.True(editor.CanChooseReminder);
        await editor.SaveCommand.ExecuteAsync(null);
        var transfer = Assert.Single(fixture.Writes).Request;
        Assert.Equal(next, transfer.Date);
        Assert.Equal("Kyoto", transfer.City);
        Assert.Equal("Osaka", transfer.TransferDestinationCity);
    }

    [Theory]
    [InlineData("Europe/Paris", "Europe/Paris")]
    [InlineData(null, "Asia/Tokyo")]
    public async Task Editing_uses_stored_zone_or_trip_zone_for_legacy_items(string? stored, string expected)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var editor = fixture.Editor;
        await editor.InitializeExistingAsync(MobileSyncFixture.Item("Train", 1) with
        {
            Date = TravelDay, TimeZoneId = stored, Owner = ItineraryItemOwner.Traveler
        });
        Assert.Contains(expected, editor.ReservationTimeZoneLabel);
        await editor.SaveCommand.ExecuteAsync(null);
        var edit = Assert.Single(fixture.Writes).Request;
        Assert.Equal(expected, edit.TimeZoneId);
        Assert.Equal(TravelDay, edit.Date);
        Assert.Equal(new TimeOnly(1, 0), edit.StartsAt);
    }

    [Theory]
    [InlineData("Unknown/Zone", 0)]
    [InlineData("", 0)]
    [InlineData("Asia/Tokyo", -1)]
    [InlineData("Asia/Tokyo", 1440)]
    public async Task Invalid_exact_time_does_not_send_even_without_reminders(string zone, int minutes)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync(zone);
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(TravelDay, "morning");
        editor.TitleText = "Train";
        editor.Time = TimeSpan.FromMinutes(minutes);
        editor.UseExactTime = true;
        await AssertBlockedAsync(editor, fixture);
        editor.ReminderEnabled = true;
        Assert.Equal(LocalizationResourceManager.Instance["ItemUnknownTimeZone"], editor.ReminderPreview);
        editor.UseExactTime = false;
        Assert.Empty(editor.ReminderPreview);
        await editor.SaveCommand.ExecuteAsync(null);
        var flexible = Assert.Single(fixture.Writes).Request;
        Assert.False(flexible.UseExactTime);
        Assert.False(flexible.ReminderEnabled);
        Assert.Null(flexible.TimeZoneId);
        Assert.Null(flexible.StartsAt);
    }

    [Theory]
    [InlineData(3, 28)]
    [InlineData(10, 31)]
    public async Task Nonexistent_or_ambiguous_time_blocks_save_until_corrected(int month, int day)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync("Europe/Paris");
        var date = new DateOnly(2027, month, day);
        fixture.Setup = fixture.Setup with { ArrivalDate = date, DepartureDate = date, Segments = [new("Paris", date, date)] };
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(date, "morning");
        editor.TitleText = "Train";
        editor.UseExactTime = true;
        editor.ReminderEnabled = true;
        editor.Time = new(2, 30, 0);
        await AssertBlockedAsync(editor, fixture);
        editor.Time = new(3, 30, 0);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        Assert.Equal(new TimeOnly(3, 30), Assert.Single(fixture.Writes).Request.StartsAt);
    }

    [Fact]
    public async Task Invalid_existing_zone_is_not_silently_replaced_by_a_valid_trip_zone()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var editor = fixture.Editor;
        await editor.InitializeExistingAsync(MobileSyncFixture.Item("Train", 9) with
        {
            Date = TravelDay, TimeZoneId = "Unknown/Zone", Owner = ItineraryItemOwner.Traveler
        });
        Assert.True(editor.HasError);
        await AssertBlockedAsync(editor, fixture);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Offline_or_wrong_trip_setup_cannot_lend_its_zone_to_a_new_plan(bool offline)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(TravelDay, "morning");
        editor.UseExactTime = true;
        var visibleZone = editor.ReservationTimeZoneLabel;
        Assert.Contains("Asia/Tokyo", visibleZone);
        editor.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(editor.ReservationTimeZoneLabel))
                visibleZone = editor.ReservationTimeZoneLabel;
        };
        fixture.Api.FetchBuilderSetup = () => offline
            ? throw new HttpRequestException("offline")
            : Task.FromResult<BuilderTripSetupDto?>(fixture.Setup with { TripId = Guid.NewGuid(), TimeZoneId = "Europe/Paris" });
        await editor.InitializeManualAsync(TravelDay, "morning");
        Assert.True(editor.HasError);
        Assert.Empty(visibleZone);
        editor.TitleText = "Train";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.True(editor.HasError);
        Assert.Empty(fixture.Writes);
    }

    private static async Task AssertBlockedAsync(ItineraryItemEditorViewModel editor, ItineraryEditorFixture fixture)
    {
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(LocalizationResourceManager.Instance["ItemUnknownTimeZone"], editor.ErrorMessage);
        Assert.Empty(fixture.Writes);
        Assert.Empty(Shell.Current.Navigations);
    }

    private static string Local(int day, int hour, int minute) =>
        new DateTime(2027, 5, day, hour, minute, 0).ToString("f", CultureInfo.CurrentUICulture);

    private static void AssertTrain(ItineraryItemMutationRequest request)
    {
        Assert.Equal("Asia/Tokyo", request.TimeZoneId);
        Assert.Equal(TravelDay, request.Date);
        Assert.Equal(new TimeOnly(9, 0), request.StartsAt);
        Assert.Equal(new TimeOnly(11, 15), request.EndsAt);
        Assert.Equal(135, request.DurationMinutes);
        Assert.False(string.IsNullOrWhiteSpace(request.IdempotencyKey));
    }
}
