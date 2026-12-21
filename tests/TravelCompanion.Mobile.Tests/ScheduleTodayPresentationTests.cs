using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ScheduleTodayPresentationTests
{
    [Theory]
    [InlineData(ItineraryItemOwner.Yuku)]
    [InlineData(ItineraryItemOwner.Traveler)]
    public void Assigned_activity_keeps_its_detail_and_journal_target_regardless_of_owner(ItineraryItemOwner owner)
    {
        var recommendation = CreateRecommendation("Cafe", "cafe");
        var date = new DateOnly(2026, 10, 1);
        var item = new ScheduleItemDto(Guid.NewGuid(), recommendation.Id, ReservationType.Event,
            date, new TimeOnly(9, 0), null, null, "Cafe", "Tokyo", "Cafe", "Address", "", "Editorial",
            null, null, null, null, null, null, ScheduleItemKind.Recommendation, owner) { PeriodKey = "morning" };
        var found = ScheduleActivityLookup.FindAssignedItem([item], date, "morning", recommendation.Id);
        Assert.Same(item, found);
        var activity = new TodayLocationViewModel(recommendation, 4m, true, found);
        Assert.Same(item, activity.AssignedItem);
        Assert.Equal(owner == ItineraryItemOwner.Traveler, activity.CanEdit);
        Assert.Equal(owner == ItineraryItemOwner.Traveler, activity.CanRemove);
        Assert.Null(ScheduleActivityLookup.FindAssignedItem([item], date.AddDays(1), "morning", recommendation.Id));
        Assert.Null(ScheduleActivityLookup.FindAssignedItem([item], date, "night", recommendation.Id));
        Assert.Null(ScheduleActivityLookup.FindAssignedItem([item], date, "morning", Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Guardado desde Travel Assistant.", true)]
    [InlineData("  Guardado desde Travel Assistant.  ", true)]
    [InlineData("Pedir mesa junto a la ventana", false)]
    [InlineData(null, false)]
    public void Only_automatic_provenance_is_hidden_from_personal_notes(string? notes, bool expected)
    {
        Assert.Equal(expected, ItineraryNotePreview.IsAssistantPlaceholder(notes));
    }

    [Theory]
    [InlineData("Guardado desde Travel Assistant.")]
    [InlineData("  Guardado desde Travel Assistant.  ")]
    public void Curated_notes_replace_assistant_placeholder(string placeholder)
    {
        Assert.Equal("Comentario curado", ItineraryNotePreview.Resolve(placeholder, " Comentario curado "));
        Assert.Equal(new string('a', 179) + "…", ItineraryNotePreview.Resolve(placeholder, new string('a', 240)));
        Assert.Equal(placeholder, ItineraryNotePreview.Resolve(placeholder, null));
        Assert.Equal(placeholder, ItineraryNotePreview.Resolve(placeholder, "   "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Editorial_preview_is_used_only_when_personal_note_is_empty(string? personal)
    {
        var longNote = new string('a', 240);
        Assert.Equal(new string('a', 179) + "…", ItineraryNotePreview.Resolve(personal, longNote));
        Assert.Equal("Short note", ItineraryNotePreview.Resolve(personal, "Short note"));
        Assert.Equal("Personal note", ItineraryNotePreview.Resolve("Personal note", longNote));
    }

    [Theory]
    [InlineData("morning")]
    [InlineData("midday")]
    [InlineData("afternoon")]
    [InlineData("night")]
    public void Empty_periods_use_the_same_invitation_only_when_editable(string period)
    {
        ScheduleTodaySectionViewModel Empty(bool editable) =>
            new(1, new DateOnly(2027, 4, 8), period, period, "", [], [], editable);
        Assert.Equal(LocalizationResourceManager.Instance["KyotoAddPlan"], Empty(true).EmptyTitle);
        Assert.Equal(LocalizationResourceManager.Instance["TodayEmptyTitle"], Empty(false).EmptyTitle);
    }

    [Fact]
    public void Traveler_activity_uses_edited_title_and_personal_notes_and_can_be_edited()
    {
        var recommendation = CreateRecommendation("Catalog name", "cafe");
        var item = new ScheduleItemDto(Guid.NewGuid(), recommendation.Id, ReservationType.Event,
            new DateOnly(2026, 10, 1), new TimeOnly(9, 0), null, null,
            "My breakfast", "Tokyo", "Cafe", "Address", "", "Ask for oat milk",
            null, null, null, null, null, null, ScheduleItemKind.Recommendation,
            ItineraryItemOwner.Traveler, ItineraryItemSource.YukuRecommendation, ItineraryTimePrecision.PeriodOnly);
        var activity = new TodayLocationViewModel(recommendation, 4m, true, item);
        Assert.Equal("My breakfast", activity.Title);
        Assert.Equal("Ask for oat milk", activity.Notes);
        Assert.True(activity.HasNotes);
        Assert.True(activity.CanEdit);
        var reservation = new TodayReservationViewModel(item);
        Assert.Equal(activity.Notes, reservation.Notes);
        Assert.True(reservation.HasNotes);
        Assert.False(new TodayLocationViewModel(recommendation, 4m).CanEdit);
        Assert.False(new TodayLocationViewModel(recommendation, 4m).HasNotes);
    }

    [Fact]
    public void Assigned_recommendation_is_rendered_as_a_curated_location()
    {
        var recommendation = new RecommendationDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Ramen One",
            "Food",
            "Tokyo, Japan",
            "Curated ramen stop.",
            ["food", "ramen"],
            "medium",
            35.67m,
            139.76m,
            60,
            4.2,
            null,
            ContentAccessLevel.Free,
            [],
            1.2m);
        var dto = new TodayRecommendationDto(
            recommendation,
            1.2m,
            "Seleccionada para este bloque",
            false,
            null,
            "Tarde",
            IsAssigned: true);

        var viewModel = new TodayLocationViewModel(dto);

        Assert.True(viewModel.IsAssigned);
        Assert.False(viewModel.HasAssignmentLabel);
        Assert.Equal(string.Empty, viewModel.AssignmentLabel);
        Assert.False(viewModel.CanDismiss);
        Assert.False(viewModel.CanMarkVisited);
        Assert.False(viewModel.CanRemove);
        Assert.False(viewModel.HasVisitStatus);
        Assert.Equal("Ramen", viewModel.RefinedCategory);
        Assert.DoesNotContain("Food", viewModel.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Automatic_recommendation_uses_specific_tag_and_keeps_visit_action()
    {
        var recommendation = new RecommendationDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Tempura Kondo",
            "Food",
            "Ginza, Tokyo",
            "Tempura recomendado.",
            ["food", "tempura", "reservation recommended"],
            "high",
            35.67m,
            139.76m,
            90,
            4.3,
            null,
            ContentAccessLevel.Free,
            [],
            0.8m);
        var dto = new TodayRecommendationDto(
            recommendation,
            0.8m,
            "Encaja con noche",
            false,
            null,
            "Noche");

        var viewModel = new TodayLocationViewModel(dto);

        Assert.Equal("Tempura", viewModel.RefinedCategory);
        Assert.StartsWith("Tempura ·", viewModel.Detail);
        Assert.True(viewModel.CanMarkVisited);
        Assert.False(viewModel.HasRankReason);
    }

    [Fact]
    public void Traveler_owned_recommendation_can_be_removed_from_paid_itinerary()
    {
        var recommendation = CreateRecommendation("Sushi Test", "sushi");
        var item = new ScheduleItemDto(
            Guid.NewGuid(), recommendation.Id, ReservationType.Event,
            new DateOnly(2026, 10, 1), new TimeOnly(12, 0), null, null,
            recommendation.Title, "Tokyo", recommendation.Title, recommendation.Neighborhood,
            string.Empty, string.Empty, null, null, null, null, null, null,
            ScheduleItemKind.Recommendation, ItineraryItemOwner.Traveler,
            ItineraryItemSource.YukuRecommendation, ItineraryTimePrecision.PeriodOnly);

        var viewModel = new TodayLocationViewModel(
            recommendation,
            0.5m,
            isAssigned: true,
            assignedItem: item);

        Assert.True(viewModel.CanRemove);
        Assert.False(viewModel.CanDismiss);
    }

    [Fact]
    public void Empty_paid_or_premium_block_is_labeled_libre()
    {
        var section = new ScheduleTodaySectionViewModel(
            1,
            new DateOnly(2026, 10, 1),
            "morning",
            "Mañana",
            "Texto temporal del backend",
            [],
            []);

        Assert.False(section.HasContent);
        Assert.Equal(LocalizationResourceManager.Instance["UXAuditFreeBlock"], section.Description);
        Assert.True(section.HasDescription);
    }

    [Fact]
    public void Generated_loaded_message_is_hidden_for_a_populated_block()
    {
        var section = new ScheduleTodaySectionViewModel(
            1,
            new DateOnly(2026, 10, 1),
            "midday",
            "Medio día",
            "Medio día: ya tenes Tonkatsu Suzuki cargado.",
            [new TodayLocationViewModel(CreateRecommendation("Tonkatsu Suzuki", "tonkatsu"), 0.5m, true)],
            []);

        Assert.True(section.HasContent);
        Assert.Equal(string.Empty, section.Description);
        Assert.False(section.HasDescription);
    }

    [Theory]
    [InlineData("Mañana", "Mañana del día 1 en Tokyo.")]
    [InlineData("Tarde", "Tarde del día 10 en Osaka.")]
    public void Generic_demo_day_caption_is_hidden(string period, string description)
    {
        var section = new ScheduleTodaySectionViewModel(
            1, new DateOnly(2026, 10, 1), "morning", period, description,
            [new TodayLocationViewModel(CreateRecommendation("Plan", "culture"), 0.5m, true)], []);

        Assert.False(section.HasDescription);
        Assert.False(section.ShowDescription);
    }

    [Fact]
    public void Assigned_recommendation_created_from_schedule_fallback_is_visible()
    {
        var item = new ScheduleItemDto(
            Guid.NewGuid(), Guid.NewGuid(), ReservationType.Event,
            new DateOnly(2026, 10, 1), new TimeOnly(19, 30), null, null,
            "Cena local", "Tokyo", "Cena local", "Asakusa, Tokyo",
            string.Empty, "Guardado desde Travel Assistant.",
            null, null, null, null, null, null,
            ScheduleItemKind.Recommendation, ItineraryItemOwner.Traveler,
            ItineraryItemSource.YukuRecommendation, ItineraryTimePrecision.PeriodOnly,
            Latitude: 35.71m, Longitude: 139.79m,
            DurationMinutes: 90);
        var fallback = ScheduleRecommendationFallback.Create(item);

        var location = new TodayLocationViewModel(fallback, null, true, item);

        Assert.Equal("Cena local", location.Title);
        Assert.True(location.IsAssigned);
        Assert.True(location.CanRemove);
    }

    [Fact]
    public void Curated_description_remains_visible_for_a_populated_block()
    {
        const string curatedDescription = "Después del museo, almuerzo tranquilo en Ginza.";
        var section = new ScheduleTodaySectionViewModel(
            1,
            new DateOnly(2026, 10, 1),
            "midday",
            "Medio día",
            curatedDescription,
            [new TodayLocationViewModel(CreateRecommendation("Tonkatsu Suzuki", "tonkatsu"), 0.5m, true)],
            []);

        Assert.Equal(curatedDescription, section.Description);
        Assert.True(section.HasDescription);
    }

    [Theory]
    [InlineData("es", "Entrada · domingo 27 de septiembre · 15:00\nSalida · jueves 1 de octubre · 11:00",
        "Entrada 27/9 15:00 · salida 1/10 11:00")]
    [InlineData("en-US", "Check-in · Sunday, September 27 · 15:00\nCheck-out · Thursday, October 1 · 11:00",
        "Check-in 27/9 15:00 · check-out 1/10 11:00")]
    public void Hotel_stay_shows_separate_localized_check_in_and_check_out_dates(string culture, string detail, string compact)
    {
        var stay = new ScheduleItemDto(
            Guid.NewGuid(), null, ReservationType.Lodging,
            new DateOnly(2026, 9, 27), new TimeOnly(15, 0),
            new DateOnly(2026, 10, 1), new TimeOnly(11, 0),
            "Estadía en YUKU Hotel", "Tokyo", "YUKU Hotel", "Shinjuku, Tokyo",
            "HTL-DEMO", string.Empty, null, null, null, null, null, null);

        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            Assert.Equal(detail, ScheduleStayDateFormatter.Detailed(stay));
            var card = new TodayReservationViewModel(stay);
            Assert.Equal(compact, card.TimeLabel);
            Assert.Equal("YUKU Hotel", card.DisplayTitle);
            Assert.Equal(18, card.DisplayTitleFontSize);
            Assert.False(card.ShowSupplementalContent);
        }
        finally { resources.SetCulture(previous); }
    }

    private static RecommendationDto CreateRecommendation(string title, string tag) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        title,
        "Food",
        "Tokyo, Japan",
        "Descripcion curada.",
        ["food", tag],
        "medium",
        35.67m,
        139.76m,
        60,
        4.2,
        null,
        ContentAccessLevel.Free,
        [],
        0.5m);
}
