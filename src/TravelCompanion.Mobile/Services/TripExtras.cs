using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

/// <summary>Visibility for actions on the current trip. Each operation still checks its own permissions.</summary>
internal static class TripExtras
{
    internal static MobileFeatureFlagsDto For(AuthSessionService session) =>
        session.HasSession && session.HasKnownValidAccess && !session.MustChangePassword
        && session.CurrentTripId.HasValue && !session.RequiresTripSetup
        && session.TrialState is not (TrialAccessState.Revoked or TrialAccessState.Expired)
            ? session.Features : new();

    internal static bool JournalExport(AuthSessionService session, bool android, bool hasEntries) =>
        android && hasEntries && For(session) is { Journal: true, JournalPdf: true };
}
