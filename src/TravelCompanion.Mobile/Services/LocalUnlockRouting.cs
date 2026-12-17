namespace TravelCompanion.Mobile.Services;

public enum BiometricUnlockOutcome { Failed, Succeeded, UsePin, Rejected }

public static class LocalUnlockRouting
{
    public const string ChangePasswordRoute = "//change-password";

    public static string StartupRoute(AuthSessionService session, string authenticatedRoute) =>
        !session.HasSession ? "//login"
        : session.MustChangePassword ? ChangePasswordRoute
        : session.RequiresLocalUnlock ? "//biometric-unlock"
        : authenticatedRoute;
}
