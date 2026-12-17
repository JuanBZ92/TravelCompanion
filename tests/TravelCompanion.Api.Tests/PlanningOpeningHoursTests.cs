using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class PlanningOpeningHoursTests
{
    [Theory]
    [InlineData("es-ES")]
    [InlineData("en-US")]
    public void Overnight_visits_must_fit_one_interval_in_both_filter_and_ranking(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            static Recommendation Place(string name, string? hours) => new()
            {
                Title = name, Category = "Culture", Neighborhood = "Tokyo", Description = "",
                OpeningHours = hours, SuggestedDurationMinutes = 60
            };
            var ranker = new DeterministicRecommendationRanker();
            string[] Order(TimeOnly start) => ranker.Rank(new(), [],
                    [Place("Day", "09:00-17:00"), Place("Night", "22:00-02:00"), Place("Unknown", null)],
                    new("Tokyo", DayPlanTestWorld.Start, start, start.AddHours(1), null, null))
                .Select(x => x.Recommendation.Title).ToArray();

            Assert.Equal(["Day", "Unknown", "Night"], Order(new(16, 0)));
            Assert.Equal(["Night", "Unknown", "Day"], Order(new(23, 30)));
            Assert.Equal(["Night", "Unknown", "Day"], Order(new(1, 0)));
            Assert.Equal(["Unknown", "Day", "Night"], Order(new(1, 30)));
            const string night = "22:00-02:00";
            Assert.False(RecommendationOpeningHours.IsOpenDuring("09:00-17:00", new(23, 30), new(0, 30)));
            Assert.True(RecommendationOpeningHours.IsOpenDuring(night, new(23, 30), new(0, 30)));
            Assert.True(RecommendationOpeningHours.IsOpenDuring(night, new(1, 0), new(2, 0)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring(night, new(1, 30), new(2, 30)));
            Assert.True(RecommendationOpeningHours.IsOpenDuring(night, new(22, 0), new(2, 0)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring(night, new(21, 59), new(1, 0)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring(night, new(23, 0), new(2, 1)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring(night, new(1, 0), new(0, 30)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring("21:00-23:59/00:01-03:00", new(23, 30), new(0, 30)));
            Assert.True(RecommendationOpeningHours.IsOpenDuring("bad;09:00-17:00|" + night, new(0, 0), new(2, 0)));
            Assert.False(RecommendationOpeningHours.IsOpenDuring("00:00-00:00", new(0, 0), new(0, 1)));
            Assert.True(RecommendationOpeningHours.IsOpenDuring("00:00-00:00", new(0, 0), new(0, 0)));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData("es-ES")]
    [InlineData("en-US")]
    public async Task Meal_selection_requires_a_full_open_interval_or_an_explicit_meal_tag(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            await using var db = new TravelCompanionDbContext(new DbContextOptionsBuilder<TravelCompanionDbContext>()
                .UseInMemoryDatabase($"meal-hours-{Guid.NewGuid():N}").Options);
            var world = await DayPlanTestWorld.SeedAsync(db, perCity: 0);
            var destination = world.Trip.DestinationId;
            Recommendation Place(string title, string? hours, params string[] tags) => new()
            {
                Id = Guid.NewGuid(), DestinationId = destination, Title = title, Category = "Food",
                Neighborhood = "Tokyo", Description = "", Tags = [.. tags], SuggestedDurationMinutes = 60,
                OpeningHours = hours
            };
            db.Recommendations.AddRange(
                Place("Missing", null),
                Place("Empty", ""),
                Place("Whitespace", "   "),
                Place("Broken", "xx:yy-zz:ww;25:00-26:00"),
                Place("Explicit", null, "breakfast"),
                Place("Morning", "08:00-10:00"),
                Place("Midday", "12:00-14:30"),
                Place("Evening", "19:00-21:00"),
                Place("Late", "08:01-10:00;12:01-14:30;19:01-21:00"),
                Place("Early", "08:00-09:59|12:00-14:29|19:00-20:59"),
                Place("Split", "12:00-13:00/13:00-14:30"),
                Place("Several", "bad-range,06:00-07:00;12:00-14:30/19:00-21:00"),
                Place("Overnight", "19:00-10:00"),
                Place("Short", "19:01-09:59"));
            await db.SaveChangesAsync();

            var planning = new TravelRecommendationPlanningService(db, new DeterministicRecommendationRanker());
            async Task CheckMealAsync(string mode, params string[] expected)
            {
                // Leave the ranking window unset to isolate the planner's meal-specific filter.
                var result = await planning.RankAsync(world.User, [destination], "Tokyo",
                    world.User.TravelPreferenceProfile!, [], new("Tokyo", DayPlanTestWorld.Start, null, null, null, null),
                    mode, null, new HashSet<string>(), default);
                Assert.Equal(expected, result.RankedRecommendations.Select(item => item.Recommendation.Title)
                    .Order(StringComparer.Ordinal));
            }

            await CheckMealAsync(TravelChatResponseModes.FoodBreakfast, "Explicit", "Morning", "Overnight");
            await CheckMealAsync(TravelChatResponseModes.FoodLunch, "Midday", "Several");
            await CheckMealAsync(TravelChatResponseModes.FoodDinner, "Evening", "Overnight", "Several");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
