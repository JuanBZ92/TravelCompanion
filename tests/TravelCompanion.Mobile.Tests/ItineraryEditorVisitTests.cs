using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ItineraryEditorVisitTests
{
    private static RecommendationDto Place() => new(Guid.NewGuid(), Guid.NewGuid(), "Temple QA", "Temple",
        "Kyoto, Japan", "Synthetic", [], "low", 35, 136, 90, null, null, ContentAccessLevel.Free, [], null);

    [Theory]
    [InlineData("Gion, Kyoto, Japan", 13, "Kyoto")]
    [InlineData("Kyoto, Japan", 13, "Kyoto")]
    [InlineData("Kyoto Gardens, Japan", 10, "Tokyo")]
    public async Task Undated_map_pin_defaults_to_the_matching_leg_or_the_arrival_day(
        string neighborhood, int day, string city)
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await f.Editor.InitializeAsync(Place() with { Neighborhood = neighborhood });
        Assert.Equal(new DateTime(2027, 5, day), f.Editor.Date);
        Assert.Equal(city, f.Editor.CurrentCity);
    }

    [Theory]
    [InlineData("es", "Agregar al viaje", "Guardar visita", "Mañana")]
    [InlineData("en-US", "Add to trip", "Save visit", "Morning")]
    public async Task Map_visit_preserves_place_identity_and_returns_to_the_saved_day(
        string culture, string title, string save, string period)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            using var f = await ItineraryEditorFixture.CreateAsync();
            var editor = f.Editor;
            var place = Place();
            await editor.InitializeAsync(place, new(2027, 5, 14));
            Assert.Equal(title, editor.EditorTitle);
            Assert.Equal(save, editor.SaveButtonText);
            Assert.True(editor.ShowPlaceSummary);
            Assert.False(editor.ShowPlaceFields);
            Assert.Equal(place.Title, editor.TitleText);
            Assert.Equal(place.Neighborhood, editor.PlaceSummary);
            Assert.Equal("90", editor.DurationMinutes);
            Assert.Equal("afternoon", Assert.Single(editor.PeriodOptions, p => p.IsSelected).Key);
            editor.ChangePlaceCommand.Execute(null);
            Assert.True(editor.ShowPlaceFields);
            Assert.True(editor.HasLinkedPlace);
            editor.Date = new(2027, 5, 15);
            editor.SelectPeriodCommand.Execute("morning");
            Assert.Equal(period, Assert.Single(editor.PeriodOptions, p => p.IsSelected).Label);
            editor.DurationMinutes = "75";
            editor.Notes = "QA note";
            await editor.SaveCommand.ExecuteAsync(null);
            var visit = Assert.Single(f.Writes).Request;
            Assert.Equal(place.Id, visit.RecommendationId);
            Assert.Equal("morning", visit.PeriodKey);
            Assert.Equal("QA note", visit.Notes);
            Assert.Equal(75, visit.DurationMinutes);
            Assert.Equal(new DateOnly(2027, 5, 15), visit.Date);
            Assert.Equal(visit.Date, f.Saved?.Date);
            var navigation = Assert.Single(Shell.Current.Navigations);
            Assert.Equal("//main/schedule", navigation.Route);
            Assert.Equal(visit.Date, navigation.Parameters["InitialDate"]);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Changing_the_linked_place_allows_a_manual_visit_without_the_previous_id_or_coordinates()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await f.Editor.InitializeAsync(Place(), new(2027, 5, 14));
        f.Editor.ChangePlaceCommand.Execute(null);
        f.Editor.LocationName = "Manual place";
        f.Editor.Address = "Manual address";
        f.Editor.TitleText = "Manual visit";
        Assert.False(f.Editor.ShowPlaceSummary);
        Assert.True(f.Editor.ShowTitleInput);
        await f.Editor.SaveCommand.ExecuteAsync(null);
        var visit = Assert.Single(f.Writes).Request;
        Assert.Null(visit.RecommendationId);
        Assert.Null(visit.GooglePlaceId);
        Assert.Null(visit.Latitude);
        Assert.Null(visit.Longitude);
        Assert.Equal("Manual place", visit.LocationName);
        Assert.Equal("Manual address", visit.Address);
        Assert.Equal("Manual visit", visit.Title);
    }

    [Fact]
    public async Task Cancelling_a_map_visit_neither_saves_nor_opens_another_tab()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await f.Editor.InitializeAsync(Place(), new(2027, 5, 14));
        await f.Editor.CancelCommand.ExecuteAsync(null);
        Assert.Empty(f.Writes);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Double_tap_on_a_map_visit_sends_one_request()
    {
        using var f = await ItineraryEditorFixture.CreateAsync();
        await f.Editor.InitializeAsync(Place(), new(2027, 5, 14));
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<ItineraryItemMutationResponse?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        f.Api.SaveItinerary = (_, _) =>
        {
            ++calls;
            started.TrySetResult();
            return response.Task;
        };
        var first = f.Editor.SaveCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = f.Editor.SaveCommand.ExecuteAsync(null);
        response.SetResult(new(true, "", f.Setup.Revision + 1, MobileSyncFixture.Item("Temple QA", 9)));
        await Task.WhenAll(first, second);
        Assert.Equal(1, calls);
        Assert.Single(Shell.Current.Navigations);
    }
}
