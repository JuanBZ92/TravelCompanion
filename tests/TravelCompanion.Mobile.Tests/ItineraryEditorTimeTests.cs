using System.Globalization;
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
