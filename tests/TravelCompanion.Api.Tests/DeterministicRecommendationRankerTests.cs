using System.Globalization;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed class DeterministicRecommendationRankerTests
{
    [Fact]
    public void Rank_prefers_city_match_that_fits_available_window()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile
        {
            UserId = Guid.NewGuid(),
            Interests = ["Food", "Culture"],
            MaxWalkingMinutes = 25
        };
        var context = new TravelPlanningContext(
            "Tokyo",
            new DateOnly(2026, 10, 6),
            new TimeOnly(11, 0),
            new TimeOnly(13, 0),
            120,
            new GeoPointDto(35.665000m, 139.770000m));
        var nearbyFood = CreateRecommendation(
            "Tsukiji Outer Market",
            "Food",
            "Chuo, Tokyo",
            90,
            35.665486m,
            139.770667m);
        var longMuseum = CreateRecommendation(
            "Long Museum Loop",
            "Culture",
            "Chuo, Tokyo",
            180,
            35.665600m,
            139.770700m);
        var otherCity = CreateRecommendation(
            "Kyoto Food Walk",
            "Food",
            "Gion, Kyoto",
            60,
            35.003700m,
            135.778600m);

        var ranked = ranker.Rank(profile, [], [longMuseum, otherCity, nearbyFood], context);

        Assert.Equal(nearbyFood.Id, ranked[0].Recommendation.Id);
        Assert.Contains(ranked[0].PositiveReasons, reason => reason.Contains("tiempo libre", StringComparison.OrdinalIgnoreCase));
        var longMuseumScore = Assert.Single(ranked, scored => scored.Recommendation.Id == longMuseum.Id);
        Assert.Contains(longMuseumScore.NegativeReasons, reason => reason.Contains("justo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Rank_ignores_current_location_when_it_is_far_from_the_destination()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile
        {
            UserId = Guid.NewGuid(),
            Interests = ["Food"],
            MaxWalkingMinutes = 25
        };
        var context = new TravelPlanningContext(
            "Kyoto",
            new DateOnly(2026, 10, 6),
            new TimeOnly(11, 0),
            new TimeOnly(13, 0),
            120,
            new GeoPointDto(40.416775m, -3.703790m));
        var recommendation = CreateRecommendation(
            "Pontocho dinner shortlist",
            "Food",
            "Pontocho, Kyoto",
            90,
            35.003700m,
            135.778600m);

        var ranked = ranker.Rank(profile, [], [recommendation], context);

        Assert.Null(ranked[0].DistanceKm);
        Assert.Null(ranked[0].WalkingMinutes);
    }

    [Fact]
    public void Rank_penalizes_expensive_low_rated_closed_and_diet_conflicting_food()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile
        {
            UserId = Guid.NewGuid(),
            Interests = ["Food"],
            FoodPreferences = ["local food"],
            DietaryRestrictions = ["vegetarian"],
            BudgetLevel = "low",
            MaxWalkingMinutes = 30
        };
        var context = new TravelPlanningContext(
            "Tokyo",
            new DateOnly(2026, 10, 6),
            new TimeOnly(12, 0),
            new TimeOnly(14, 0),
            120,
            new GeoPointDto(35.665000m, 139.770000m));
        var compatibleCafe = CreateRecommendation(
            "Vegetarian Local Cafe",
            "Food",
            "Chuo, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["local food", "vegetarian"],
            priceLevel: "low",
            rating: 4.8,
            openingHours: "09:00-17:00");
        var riskyDinner = CreateRecommendation(
            "Kobe Beef Dinner",
            "Food",
            "Chuo, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["local food", "meat-heavy"],
            priceLevel: "high",
            rating: 3.2,
            openingHours: "18:00-23:00");

        var ranked = ranker.Rank(profile, [], [riskyDinner, compatibleCafe], context);

        Assert.Equal(compatibleCafe.Id, ranked[0].Recommendation.Id);
        var riskyScore = Assert.Single(ranked, scored => scored.Recommendation.Id == riskyDinner.Id);
        Assert.Contains(riskyScore.NegativeReasons, reason => reason.Contains("presupuesto", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(riskyScore.NegativeReasons, reason => reason.Contains("restricciones alimentarias", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(riskyScore.NegativeReasons, reason => reason.Contains("abierto", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(riskyScore.NegativeReasons, reason => reason.Contains("valoracion", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Low_rating_affects_order_without_becoming_a_warning()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile { UserId = Guid.NewGuid() };
        var context = new TravelPlanningContext("Tokyo", new DateOnly(2026, 10, 6),
            null, null, null, null);
        var lowRated = CreateRecommendation("Low rated", "Culture", "Tokyo", 60,
            35.665486m, 139.770667m, rating: 3.2);
        var unrated = CreateRecommendation("Unrated", "Culture", "Tokyo", 60,
            35.665486m, 139.770667m);

        var ranked = ranker.Rank(profile, [], [lowRated, unrated], context);

        Assert.Equal(unrated.Id, ranked[0].Recommendation.Id);
        Assert.Equal(8, ranked[0].Score - ranked[1].Score);
        Assert.Empty(ranked[1].NegativeReasons);
    }

    [Fact]
    public void Rank_penalizes_duplicates_from_existing_reservations()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile
        {
            UserId = Guid.NewGuid(),
            Interests = ["Culture"],
            MaxWalkingMinutes = 30
        };
        var context = new TravelPlanningContext(
            "Tokyo",
            new DateOnly(2026, 10, 6),
            new TimeOnly(13, 0),
            new TimeOnly(15, 0),
            120,
            new GeoPointDto(35.665000m, 139.770000m));
        var duplicate = CreateRecommendation(
            "TeamLab Planets",
            "Culture",
            "Toyosu, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["immersive art"]);
        var freshOption = CreateRecommendation(
            "Small Gallery Walk",
            "Culture",
            "Ginza, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["art"]);
        var reservations = new[]
        {
            CreateReservation("TeamLab Planets", "Toyosu")
        };

        var ranked = ranker.Rank(profile, reservations, [duplicate, freshOption], context);

        Assert.Equal(freshOption.Id, ranked[0].Recommendation.Id);
        var duplicateScore = Assert.Single(ranked, scored => scored.Recommendation.Id == duplicate.Id);
        Assert.Contains(duplicateScore.NegativeReasons, reason => reason.Contains("itinerario", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Rank_uses_tags_for_dislikes()
    {
        var ranker = new DeterministicRecommendationRanker();
        var profile = new TravelPreferenceProfile
        {
            UserId = Guid.NewGuid(),
            Interests = ["Culture"],
            Dislikes = ["shopping"],
            MaxWalkingMinutes = 30
        };
        var context = new TravelPlanningContext(
            "Tokyo",
            new DateOnly(2026, 10, 6),
            new TimeOnly(13, 0),
            new TimeOnly(15, 0),
            120,
            new GeoPointDto(35.665000m, 139.770000m));
        var shoppingTagged = CreateRecommendation(
            "Craft Arcade",
            "Culture",
            "Ginza, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["shopping"]);
        var neutral = CreateRecommendation(
            "Pocket Museum",
            "Culture",
            "Ginza, Tokyo",
            60,
            35.665486m,
            139.770667m,
            ["history"]);

        var ranked = ranker.Rank(profile, [], [shoppingTagged, neutral], context);

        Assert.Equal(neutral.Id, ranked[0].Recommendation.Id);
        var penalized = Assert.Single(ranked, scored => scored.Recommendation.Id == shoppingTagged.Id);
        Assert.Contains(penalized.NegativeReasons, reason => reason.Contains("evitar", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("es-ES")]
    [InlineData("en-US")]
    public void Opening_hours_preserve_scores_and_order_in_both_cultures(string language)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
            var ranker = new DeterministicRecommendationRanker();
            var profile = new TravelPreferenceProfile { UserId = Guid.NewGuid() };
            var cases = new (string? Hours, int Hour, int Minute, int Delta)[]
            {
                (null, 9, 0, 0), ("  ", 9, 0, 0), ("broken-x", 9, 0, -24),
                ("09:00-10:00", 9, 0, 8), ("09:01-11:00", 9, 0, -24),
                ("08:00-09:59", 9, 0, -24), ("08:00-09:00", 9, 0, -24),
                ("bad|07:00-08:00; 12:00-13:00/16:00-18:00", 16, 30, 8),
                ("22:00-02:00", 23, 30, 8), ("22:00-02:00", 1, 0, 8),
                ("22:00-02:00", 12, 0, -24)
            };
            foreach (var (hours, hour, minute, delta) in cases)
            {
                var start = new TimeOnly(hour, minute);
                var context = new TravelPlanningContext("Tokyo", new DateOnly(2026, 10, 6), start, start.AddHours(1), 60, null);
                var baseline = CreateRecommendation("A", "Culture", "Tokyo", 60, 0, 0);
                var item = CreateRecommendation("B", "Culture", "Tokyo", 60, 0, 0, openingHours: hours);
                var ranked = ranker.Rank(profile, [], [item, baseline], context);
                var score = ranked.Single(result => result.Recommendation.Id == item.Id);
                var reference = ranked.Single(result => result.Recommendation.Id == baseline.Id);
                Assert.Equal(delta, score.Score - reference.Score);
                Assert.Same(delta > 0 ? item : baseline, ranked[0].Recommendation);
                Assert.Equal(delta < 0, score.NegativeReasons.Any(reason => reason.Contains("abierto")));
            }
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    private static Recommendation CreateRecommendation(
        string title,
        string category,
        string neighborhood,
        int durationMinutes,
        decimal latitude,
        decimal longitude,
        List<string>? tags = null,
        string priceLevel = "medium",
        double? rating = null,
        string? openingHours = null)
    {
        return new Recommendation
        {
            Id = Guid.NewGuid(),
            DestinationId = Guid.NewGuid(),
            Title = title,
            Category = category,
            Neighborhood = neighborhood,
            Description = $"{title} description",
            Tags = tags ?? [],
            PriceLevel = priceLevel,
            Latitude = latitude,
            Longitude = longitude,
            SuggestedDurationMinutes = durationMinutes,
            Rating = rating,
            OpeningHours = openingHours,
            AccessLevel = ContentAccessLevel.Free
        };
    }

    private static Reservation CreateReservation(string title, string locationName)
    {
        return new Reservation
        {
            Id = Guid.NewGuid(),
            TripId = Guid.NewGuid(),
            Date = new DateOnly(2026, 10, 6),
            StartsAt = new TimeOnly(9, 0),
            Title = title,
            City = "Tokyo",
            LocationName = locationName,
            Address = "Tokyo",
            ConfirmationCode = "TEST",
            Notes = "Test reservation"
        };
    }
}
