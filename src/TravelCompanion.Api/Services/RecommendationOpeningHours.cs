namespace TravelCompanion.Api.Services;

internal static class RecommendationOpeningHours
{
    internal static bool IsOpenDuring(string openingHours, TimeOnly visitStart, TimeOnly visitEnd) =>
        IsOpenWhenKnown(openingHours, visitStart, visitEnd) == true;

    // Unknown or free-form hours cannot prove either opening or closure.
    internal static bool? IsOpenWhenKnown(string? openingHours, TimeOnly visitStart, TimeOnly visitEnd)
    {
        if (string.IsNullOrWhiteSpace(openingHours)) return null;
        var parsed = false;
        var duration = visitEnd - visitStart;
        foreach (var segment in openingHours.Split([',', ';', '|'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = segment
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .SelectMany(part => part.Split('/', StringSplitOptions.RemoveEmptyEntries))
                .Where(part => part.Contains('-', StringComparison.Ordinal));

            foreach (var part in parts)
            {
                var range = part.Split('-', 2, StringSplitOptions.TrimEntries);
                if (range.Length != 2
                    || !TimeOnly.TryParse(range[0], out var opensAt)
                    || !TimeOnly.TryParse(range[1], out var closesAt))
                {
                    continue;
                }

                parsed = true;
                // TimeOnly subtraction wraps at midnight. Measure both intervals from the
                // most recent opening, including yesterday's for a visit after midnight.
                var elapsed = visitStart - opensAt;
                if (elapsed + duration <= closesAt - opensAt)
                {
                    return true;
                }
            }
        }

        return parsed ? false : null;
    }
}
