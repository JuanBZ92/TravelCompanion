using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// Bound to the exact Free session shown when the offer opened. A trip is optional.
internal sealed class PassActivation(AuthSessionService session, TravelCompanionApiClient api)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly Guid? _user = session.CurrentUserId;
    private readonly Guid? _trip = session.CurrentTripId;
    private readonly string _scope = session.SyncScope;

    // SyncScope includes the server, token slot, owner and trip. Persist only an opaque
    // operation ID, so a restart can check the same operation once the PIN is entered again.
    private string PendingKey => "pass_activation_" + _scope;
    private Guid? Pending => Guid.TryParseExact(Preferences.Default.Get(PendingKey, ""), "N", out var id) ? id : null;
    public bool Current => session.HasSession && session.IsFreeMapPreview && !session.MustChangePassword
        && _user.HasValue && _user == session.CurrentUserId && _trip == session.CurrentTripId
        && _scope == session.SyncScope;
    private bool MayRedeem => session.HasKnownValidAccess && session.TrialState is not
        (TrialAccessState.Revoked or TrialAccessState.Expired or TrialAccessState.NoAccess)
        && (session.FreePolicy == FreeAccessPolicy.PersistentFree || session.TrialDraftExpiresAtUtc is not { } end
            || end > DateTimeOffset.UtcNow);
    public bool Available => Current && (MayRedeem || Pending.HasValue);
    public bool NeedsRecovery => Current && Pending.HasValue;

    public static bool IsValidPin(string pin) => pin.Length is 4 or 6 && pin != "0000" && pin.All(char.IsAsciiDigit);

    public async Task<(PassStatus Status, long? Version)> ActivateAsync(string pin, CancellationToken ct)
    {
        if (!IsValidPin(pin)) return (PassStatus.InvalidPin, null);
        if (!await Gate.WaitAsync(0, ct)) return (PassStatus.Stale, null);
        try
        {
            // Loading city counts may refresh the Free trial on the same token before
            // submission. Once submitted, reject even a same-trip context change.
            var version = session.ContextVersion;
            bool IsCurrent() => !ct.IsCancellationRequested && session.ContextVersion == version && Current;
            if (!IsCurrent()) return (PassStatus.Stale, null);
            var token = await session.GetTokenAsync();
            if (!IsCurrent()) return (PassStatus.Stale, null);
            if (string.IsNullOrWhiteSpace(token)) return (PassStatus.Unauthorized, null);

            var pending = Pending;
            var activationId = pending ?? Guid.NewGuid();
            var request = new RedeemTravelPassRequest(pin, activationId, _trip, _user);
            PassResponse? response = null;
            if (pending.HasValue)
                response = await api.RedeemTravelPassAsync(token, request, recover: true, ct);

            // Only a new user submission and an explicit "unconfirmed" permit another
            // redemption. A failed transport never triggers a blind second redemption.
            if (response is null || response.Status == PassStatus.Unconfirmed)
            {
                if (!IsCurrent()) return (PassStatus.Stale, null);
                if (!MayRedeem) return (PassStatus.Expired, null);
                Preferences.Default.Set(PendingKey, activationId.ToString("N"));
                response = await api.RedeemTravelPassAsync(token, request, recover: false, ct);
                if (!IsCurrent()) return (PassStatus.Stale, null);
                if (response.Status is PassStatus.Uncertain or PassStatus.Unauthorized)
                    response = await api.RedeemTravelPassAsync(token, request, recover: true, ct);
                else if (response.Status != PassStatus.Confirmed)
                    Preferences.Default.Remove(PendingKey);
            }

            if (!IsCurrent()) return (PassStatus.Stale, null);
            if (response.Status != PassStatus.Confirmed) return (response.Status, null);
            if (response.Session is not
                {
                    AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
                    TrialAccess: { State: TrialAccessState.Paid, IsTrial: false },
                    Capabilities: { } capabilities, MustChangePassword: false
                } paid || paid.UserId != _user || paid.TripId != _trip || capabilities.RequiresTripSetup != !_trip.HasValue
                || string.IsNullOrWhiteSpace(paid.Token) || paid.Token == token)
                return (PassStatus.Conflict, null);

            // SaveIfCurrentAsync also checks the session after the secure-storage await.
            var applied = await session.SaveIfCurrentAsync(paid, version, ct);
            if (applied is null) return (PassStatus.Stale, null);
            Preferences.Default.Remove(PendingKey);
            return (PassStatus.Confirmed, applied);
        }
        finally { Gate.Release(); }
    }
}
