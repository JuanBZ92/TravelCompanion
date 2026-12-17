namespace TravelCompanion.Mobile.Services;

public enum BiometricUnlockOutcome { Failed, Succeeded, UsePin, Rejected }

public static class LocalUnlockRouting
{
    public const string ChangePasswordRoute = "//change-password";

    public static bool CanNavigate(AuthSessionService session, string target)
    {
        if (session.HasSession) return true;
        var route = target.TrimStart('/');
        return !route.Equals("main", StringComparison.OrdinalIgnoreCase)
            && !route.StartsWith("main/", StringComparison.OrdinalIgnoreCase);
    }

    public static string StartupRoute(AuthSessionService session, string authenticatedRoute) =>
        !session.HasSession ? "//login"
        : session.MustChangePassword ? ChangePasswordRoute
        : session.RequiresLocalUnlock ? "//biometric-unlock"
        : authenticatedRoute;
}
