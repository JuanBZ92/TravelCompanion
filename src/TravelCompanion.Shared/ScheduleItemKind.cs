namespace TravelCompanion.Shared;

public enum ScheduleItemKind
{
    ManualEvent,
    ConfirmedReservation,
    Recommendation,
    TravelerReservation
}

public static class TravelerReservationPolicy
{
    public const int MaxCodeLength = 80;

    public static bool IsValidCode(string? code) => code is null || code.Length <= MaxCodeLength
        && !code.Any(char.IsControl) && !IsPlannerMarker(code);

    // Imported confirmations stay protected even when the owner is the traveler.
    public static bool CanEdit(ItineraryItemOwner owner, ReservationType type, ScheduleItemKind kind,
        ItineraryFlexibility flexibility, string? code) =>
        owner == ItineraryItemOwner.Traveler && type == ReservationType.Event
        && (kind == ScheduleItemKind.TravelerReservation
            || kind != ScheduleItemKind.ConfirmedReservation && flexibility != ItineraryFlexibility.ConfirmedReservation
                && (string.IsNullOrWhiteSpace(code) || IsPlannerMarker(code)));

    private static bool IsPlannerMarker(string code) => code.Trim().Equals("AI-PLAN", StringComparison.OrdinalIgnoreCase);
}
