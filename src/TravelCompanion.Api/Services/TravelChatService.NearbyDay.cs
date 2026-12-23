using TravelCompanion.Api.Models;

namespace TravelCompanion.Api.Services;

public sealed partial class TravelChatService
{
    private static bool FitsNearbySlot(Recommendation place, int slot, TimeOnly time)
    {
        var open = RecommendationOpeningHours.IsOpenWhenKnown(place.OpeningHours, time,
            time.AddMinutes(Math.Max(30, place.SuggestedDurationMinutes)));
        // Midday can be a visit. Only use early or late fallback times when the
        // catalog indicates that a place fits, e.g. breakfast or an evening venue.
        return open ?? (slot is 1 or 2 or 3 || MatchesDaySlot(place, slot) || slot == 4 && IsNightlifeDayCandidate(place));
    }

    private static string NearbySlotLabel(int slot, bool english) => slot switch
    {
        0 or 1 => english ? "Morning" : "Mañana",
        2 => english ? "Midday" : "Mediodía",
        3 => english ? "Afternoon" : "Tarde",
        _ => english ? "Evening" : "Noche"
    };

    private static Dictionary<int, ScoredRecommendation> SelectNearbyIdeas(LoadedDayPlanContext plan,
        IReadOnlyList<ScoredRecommendation> ranked, Func<Recommendation, int, bool> eligible,
        IReadOnlyList<(TimeOnly Time, string Title, decimal? Lat, decimal? Lon)> timeline,
        IReadOnlyList<string> cities, IReadOnlyDictionary<Guid, string> cityById, CancellationToken ct)
    {
        int[] slots = plan.ReplacementSlot is { } target ? [target] : [1, 2, 3, 4, 0];
        var options = slots.ToDictionary(slot => slot, slot => ranked.Where(item => eligible(item.Recommendation, slot)).ToList());
        var chosen = new Dictionary<int, ScoredRecommendation>();
        // Without a hotel or visits, start near the middle of the eligible city
        // catalog. A remote outlier should not pull the first stop away from the rest.
        var centers = options.Values.SelectMany(items => items).Select(item => item.Recommendation)
            .DistinctBy(place => place.Id).Where(place => place.Latitude != 0 || place.Longitude != 0)
            .GroupBy(place => cityById[place.Id]).ToDictionary(group => group.Key, group =>
            {
                var middle = group.Count() / 2;
                return (Lat: group.Select(p => p.Latitude).Order().ElementAt(middle),
                    Lon: group.Select(p => p.Longitude).Order().ElementAt(middle));
            });

        bool Fill(int slot, HashSet<int> visited)
        {
            ct.ThrowIfCancellationRequested();
            if (!visited.Add(slot)) return false;
            var anchors = timeline.ToList();
            foreach (var (position, item) in chosen)
            {
                var place = item.Recommendation;
                anchors.Add((DayStopTimes[position], place.Title, place.Latitude, place.Longitude));
            }
            double Distance(Recommendation place)
            {
                var center = centers.GetValueOrDefault(cityById[place.Id]);
                return LargestAdjacentTransfer(anchors, DayStopTimes[slot], place.Latitude, place.Longitude).Distance
                    ?? DayDistance(center.Lat, center.Lon, place.Latitude, place.Longitude) ?? double.MaxValue;
            }
            var next = options[slot].Where(item => !plan.IsExcludedPlace(item.Recommendation))
                .OrderBy(item => cityById[item.Recommendation.Id] == (slot < 3 ? cities[0] : cities[^1]) ? 0 : 1)
                .ThenBy(item => Distance(item.Recommendation))
                .ThenByDescending(item => item.Score)
                .ThenBy(item => item.Recommendation.Id)
                .FirstOrDefault();
            if (next is not null)
            {
                chosen[slot] = next;
                plan.ExcludePlace(next.Recommendation);
                return true;
            }

            // A flexible place may occupy the only slot another place can use.
            // Reassign only provisional ideas, never a saved visit or a visible replacement.
            foreach (var (from, item) in chosen.ToArray())
            {
                if (!options[slot].Contains(item) || !Fill(from, visited)) continue;
                chosen[slot] = item;
                return true;
            }
            return false;
        }

        foreach (var slot in slots)
        {
            Fill(slot, []);
            if (chosen.Count == 3) break;
        }
        return chosen;
    }
}
