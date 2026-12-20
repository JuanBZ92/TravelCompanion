namespace TravelCompanion.Mobile
{
    // Native Shell is a platform boundary; authentication and routing remain production code.
    public class AppShell : Shell
    {
        public static Func<Services.AuthSessionService, string>? LandingRoute { get; set; }
        public static string GetAuthenticatedLandingRoute(Services.AuthSessionService session) =>
            LandingRoute?.Invoke(session) ?? "//main/schedule";
        public int SessionTabUpdates { get; private set; }
        public void ApplySessionTabs(Services.AuthSessionService _) => SessionTabUpdates++;
        public Task SignOutAsync() => Task.CompletedTask;
    }
}

namespace TravelCompanion.Mobile.Services
{
    public sealed class BiometricUnlockService
    {
        public Task<bool> UnlockAsync(CancellationToken ct) => throw new NotSupportedException();
        public Func<Task<bool>> Availability { get; set; } = () => Task.FromResult(true);
        public Func<Task<bool>> Verification { get; set; } = () => Task.FromResult(true);
        public Func<Task<BiometricUnlockOutcome>>? OutcomeVerification { get; set; }
        public int AvailabilityCalls { get; private set; }
        public int VerificationCalls { get; private set; }

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AvailabilityCalls++;
            return Availability();
        }

        public async Task<BiometricUnlockOutcome> AuthenticateForUnlockAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            VerificationCalls++;
            return OutcomeVerification is not null ? await OutcomeVerification()
                : await Verification() ? BiometricUnlockOutcome.Succeeded : BiometricUnlockOutcome.Rejected;
        }
    }
}
