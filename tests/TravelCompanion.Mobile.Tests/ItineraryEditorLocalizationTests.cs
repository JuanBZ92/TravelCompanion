using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ItineraryEditorLocalizationTests
{
    [Theory]
    [InlineData("es")]
    [InlineData("en-US")]
    public async Task Editor_translates_the_form_but_keeps_period_keys_and_traveler_text(string culture)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var spanish = culture == "es";
        try
        {
            resources.SetCulture(culture);
            using var fixture = await ItineraryEditorFixture.CreateAsync();
            var editor = fixture.Editor;
            await editor.InitializeManualAsync(new(2027, 5, 13), "midday");
            Assert.Equal(spanish ? "Agregar al itinerario" : "Add to itinerary", editor.EditorTitle);
            Assert.Equal(spanish ? "Agregar" : "Add", editor.SaveButtonText);
            Assert.Equal(spanish ? "Nuevo plan" : "New plan", editor.HeaderTitle);
            Assert.Equal(spanish ? "Lugar (opcional)" : "Place (optional)", editor.PlacePlaceholder);
            Assert.True(editor.ShowTitleSection);
            string[] labels = spanish ? ["Mañana", "Mediodía", "Tarde", "Noche"] : ["Morning", "Midday", "Afternoon", "Evening"];
            Assert.Equal(labels, editor.Periods);
            Assert.Equal(labels[1], editor.SelectedPeriod);
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Equal(spanish ? "Escribe un nombre para el plan." : "Enter a name for your plan.", editor.ErrorMessage);
            editor.TitleText = "Tokyo QA";
            editor.DurationMinutes = "5";
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.StartsWith(spanish ? "La duración" : "Duration", editor.ErrorMessage);
            Assert.Empty(fixture.Writes);

            editor.DurationMinutes = "45";
            editor.SelectedPeriod = labels[3];
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Equal("night", Assert.Single(fixture.Writes).Request.PeriodKey);
            var reopened = fixture.NewEditor();
            await reopened.InitializeExistingAsync(Assert.IsType<ScheduleItemDto>(fixture.Saved));
            Assert.Equal(labels[3], reopened.SelectedPeriod);
            Assert.Equal(spanish ? "Editar evento" : "Edit event", reopened.EditorTitle);
            Assert.Equal(spanish ? "Guardar cambios" : "Save changes", reopened.SaveButtonText);
            Assert.Equal("Tokyo QA", reopened.HeaderTitle);
            Assert.Equal(editor.PlacePlaceholder, reopened.PlacePlaceholder);
            Assert.True(reopened.AllowsManualPlace);

            fixture.Api.SaveItinerary = (_, _) => Task.FromResult<ItineraryItemMutationResponse?>(null);
            await reopened.SaveCommand.ExecuteAsync(null);
            Assert.Contains(spanish ? "Comprueba tu conexión" : "Check your connection", reopened.ErrorMessage);
            Assert.Equal("Tokyo QA", reopened.TitleText);
            Assert.Single(Shell.Current.Navigations);
        }
        finally { resources.SetCulture(previous); }
    }
}
