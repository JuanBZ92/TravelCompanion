using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TravelCompanion.Shared.Dtos;
using TravelCompanion.Shared;

namespace TravelCompanion.Mobile.Services;

public enum DeviceUnlockMethod { Biometric, Pin }

public sealed class AuthSessionService
{
    public event EventHandler? StateChanged;
    internal event EventHandler? SyncRequested;
    private long _contextVersion;
    private long _accessDenials;
    private long _sessionInvalidationVersion;
    private Task _logoutFinished = Task.CompletedTask;
    private readonly SemaphoreSlim _sessionWriteGate = new(1, 1);
    private readonly object _sessionStateLock = new();
    private const string UserIdKey = "auth_user_id";
    private const string EmailKey = "auth_email";
    private const string EmailVerifiedKey = "auth_email_verified";
    private const string DisplayNameKey = "auth_display_name";
    private const string TripIdKey = "auth_trip_id";
    private const string DestinationNameKey = "auth_destination_name";
    private const string MustChangePasswordKey = "auth_must_change_password";
    private const string BiometricEnabledKey = "auth_biometric_enabled";
    private const string UnlockMethodKeyPrefix = "auth_unlock_method_";
    private const string AccessModeKey = "auth_access_mode";
    private const string ExperienceModeKey = "auth_experience_mode";
    private const string CanEditItineraryKey = "auth_can_edit_itinerary";
    private const string CanSearchGooglePlacesKey = "auth_can_search_google_places";
    private const string HasCuratedDocsKey = "auth_has_curated_docs";
    private const string RequiresTripSetupKey = "auth_requires_trip_setup";
    private const string CanCalculateRoutesKey = "auth_can_calculate_routes";
    private const string AccessExpiresAtUtcKey = "auth_access_expires_at_utc";
    private const string TrialStateKey = "auth_trial_state";
    private const string TrialEditingExpiresAtUtcKey = "auth_trial_editing_expires_at_utc";
    private const string TrialDraftExpiresAtUtcKey = "auth_trial_draft_expires_at_utc";
    private const string TrialAssistantRemainingKey = "auth_trial_assistant_remaining";
    private const string TrialPassPriceKey = "auth_trial_pass_price";
    private const string TrialCurrencyKey = "auth_trial_currency";
    private const string TrialPurchaseUrlKey = "auth_trial_purchase_url";
    private const string TokenKey = "auth_token";
    private const string TokenStorageKey = "auth_token_storage_key";
    private const string StagedTokenPrefix = "auth_token_v2_";
    private const string SignedOutKey = "auth_signed_out";
    private const string FeaturesKey = "auth_mobile_features";
    private static readonly MobileFeatureFlagsDto NoFeatures = new();
    private readonly string? _apiEndpoint;
    private MobileFeatureFlagsDto? _features;

    public AuthSessionService() { }

    public AuthSessionService(TravelCompanionApiClient apiClient)
    {
        _apiEndpoint = apiClient.BaseAddress?.AbsoluteUri;
        if (_apiEndpoint is null || KnownAccessExpiresAtUtc is null || !HasActiveAccess) return;
        var stored = Preferences.Default.Get(FeaturesKey, string.Empty);
        if (stored.Length == 0) return;
        try
        {
            var snapshot = JsonSerializer.Deserialize<FeatureSnapshot>(stored);
            if (snapshot?.Scope == SyncScope && snapshot.Flags is { Revision: >= 0 })
                _features = snapshot.Flags;
        }
        catch (JsonException) { Preferences.Default.Remove(FeaturesKey); }
    }

    // Non-secret storage slot changes on every login, even for the same user and trip.
    // Keep global display settings independent of the catalog's language-specific cache.
    internal string SyncScope
    {
        get
        {
            lock (_sessionStateLock)
            {
                var slot = Preferences.Default.Get(TokenStorageKey, TokenKey);
                var scope = $"{_apiEndpoint}|{slot}|{CurrentUserId}|{CurrentTripId}";
                return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope)));
            }
        }
    }

    // A denied response can arrive while a different endpoint is revalidating this
    // session. Keep the edit context stable, but reject replies sent before the denial.
    internal long AccessDenials { get { lock (_sessionStateLock) return _accessDenials; } }
    internal long PlacePhotoVersion { get; private set; }
    internal bool HasFeatureSettings { get { lock (_sessionStateLock) return _features is not null; } }

    internal bool HasActiveAccess => HasSession && HasKnownValidAccess
        && (!IsTrial || (TrialState is not (TrialAccessState.Expired or TrialAccessState.Revoked or TrialAccessState.NoAccess)
            && (FreePolicy == FreeAccessPolicy.PersistentFree || TrialDraftExpiresAtUtc is not { } expiry || expiry > DateTimeOffset.UtcNow)));

    public MobileFeatureFlagsDto Features
    {
        get
        {
            lock (_sessionStateLock)
                return HasActiveAccess ? _features ?? NoFeatures : NoFeatures;
        }
    }

    private void SetFeatures(MobileFeatureFlagsDto? flags)
    {
        _features = flags is { Revision: >= 0 } ? flags : null;
        if (_features is null || _apiEndpoint is null) Preferences.Default.Remove(FeaturesKey);
        else Preferences.Default.Set(FeaturesKey, JsonSerializer.Serialize(new FeatureSnapshot(SyncScope, _features)));
    }

    private sealed record FeatureSnapshot(string Scope, MobileFeatureFlagsDto Flags);

    public bool HasSession => !Preferences.Default.Get(SignedOutKey, false) && CurrentUserId.HasValue;
    public long ContextVersion { get { lock (_sessionStateLock) return _contextVersion; } }
    public bool MustChangePassword => Preferences.Default.Get(MustChangePasswordKey, false);
    public SessionAccessMode AccessMode
    {
        get
        {
            var value = Preferences.Default.Get(AccessModeKey, SessionAccessMode.Trip.ToString());
            return Enum.TryParse<SessionAccessMode>(value, out var mode) ? mode : SessionAccessMode.Trip;
        }
    }

    internal string CatalogCachePrefix => AccessMode is SessionAccessMode.FreeMapPreview or SessionAccessMode.BuilderReadOnly
        ? "free-selection-" : string.Empty;
    public bool IsFreeMapPreview => AccessMode == SessionAccessMode.FreeMapPreview;
    public ExperienceMode ExperienceMode
    {
        get
        {
            var value = Preferences.Default.Get(ExperienceModeKey, TravelCompanion.Shared.Dtos.ExperienceMode.CuratedPremium.ToString());
            return Enum.TryParse<ExperienceMode>(value, out var mode) ? mode : TravelCompanion.Shared.Dtos.ExperienceMode.CuratedPremium;
        }
    }
    public bool IsBuilder => ExperienceMode == TravelCompanion.Shared.Dtos.ExperienceMode.SelfServiceBuilder;
    private bool CanUseCapabilities => HasSession && HasKnownValidAccess && AccessMode != SessionAccessMode.BuilderReadOnly;
    public bool CanUseAssistant => CanUseCapabilities
        && (CanEditItinerary || ExperienceMode == TravelCompanion.Shared.Dtos.ExperienceMode.CuratedPremium && !IsFreeMapPreview);
    public bool IsTrial => IsFreeMapPreview && Preferences.Default.ContainsKey(TrialStateKey);
    public FreeAccessPolicy FreePolicy => (FreeAccessPolicy)Preferences.Default.Get("auth_free_policy", 0);
    public int DayImprovementsRemaining => Preferences.Default.Get("auth_day_improvements_remaining", 0);
    public TrialAccessState? TrialState => Enum.TryParse<TrialAccessState>(
        Preferences.Default.Get(TrialStateKey, string.Empty), out var state) ? state : null;
    public DateTimeOffset? TrialEditingExpiresAtUtc => ReadTimestamp(TrialEditingExpiresAtUtcKey);
    public DateTimeOffset? TrialDraftExpiresAtUtc => ReadTimestamp(TrialDraftExpiresAtUtcKey);
    public int TrialAssistantRequestsRemaining => Preferences.Default.Get(TrialAssistantRemainingKey, 0);
    public decimal TrialPassPrice => decimal.TryParse(
        Preferences.Default.Get(TrialPassPriceKey, "24.99"),
        System.Globalization.NumberStyles.Number,
        System.Globalization.CultureInfo.InvariantCulture,
        out var price) ? price : 24.99m;
    public string TrialCurrency => Preferences.Default.Get(TrialCurrencyKey, "EUR");
    public string? TrialPurchaseUrl => Preferences.Default.Get(TrialPurchaseUrlKey, string.Empty) is { Length: > 0 } url ? url : null;
    public bool CanEditItinerary => CanUseCapabilities
        && ExperienceMode != TravelCompanion.Shared.Dtos.ExperienceMode.CuratedPremium
        && Preferences.Default.Get(CanEditItineraryKey, IsBuilder)
        && (!IsTrial
            || TrialState == TrialAccessState.NotStarted
            || FreePolicy == FreeAccessPolicy.PersistentFree && TrialState == TrialAccessState.Editing
            || TrialEditingExpiresAtUtc is { } editingExpiry && editingExpiry > DateTimeOffset.UtcNow);
    public bool CanSearchGooglePlaces => CanUseCapabilities && Preferences.Default.Get(CanSearchGooglePlacesKey, !IsFreeMapPreview);
    public bool HasCuratedDocs => CanUseCapabilities && !IsFreeMapPreview && Preferences.Default.Get(HasCuratedDocsKey, !IsBuilder);
    public bool RequiresTripSetup => Preferences.Default.Get(RequiresTripSetupKey, IsBuilder && !CurrentTripId.HasValue);
    public bool CanCalculateRoutes => CanUseCapabilities && !IsFreeMapPreview && Preferences.Default.Get(CanCalculateRoutesKey, true);
    public DateTimeOffset? KnownAccessExpiresAtUtc
    {
        get
        {
            var value = Preferences.Default.Get(AccessExpiresAtUtcKey, string.Empty);
            return DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var expiresAt)
                ? expiresAt
                : null;
        }
    }
    public bool HasKnownValidAccess => KnownAccessExpiresAtUtc is not { } expiresAt || expiresAt > DateTimeOffset.UtcNow;
    public DeviceUnlockMethod PreferredUnlockMethod => CurrentUserId is { } userId
        && Enum.TryParse<DeviceUnlockMethod>(Preferences.Default.Get(UnlockMethodKey(userId), string.Empty), out var method)
        && Enum.IsDefined(method) ? method : DeviceUnlockMethod.Biometric;

    // The legacy flag controls the existing default; an explicit choice always
    // requires verification, including when the user chooses PIN instead of biometrics.
    public bool RequiresLocalUnlock => HasSession && !MustChangePassword
        && (Preferences.Default.Get(BiometricEnabledKey, false)
            || CurrentUserId is { } userId && Preferences.Default.ContainsKey(UnlockMethodKey(userId)));

    public bool IsBiometricEnabled
    {
        get => RequiresLocalUnlock && PreferredUnlockMethod == DeviceUnlockMethod.Biometric;
        set => SetUnlockMethod(value ? DeviceUnlockMethod.Biometric : DeviceUnlockMethod.Pin);
    }

    public void SetUnlockMethod(DeviceUnlockMethod method)
    {
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        lock (_sessionStateLock)
        {
            if (!HasSession || CurrentUserId is not { } userId) return;
            Preferences.Default.Set(UnlockMethodKey(userId), method.ToString());
            Interlocked.Increment(ref _contextVersion);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void DeleteUnlockPreference(Guid userId) => Preferences.Default.Remove(UnlockMethodKey(userId));

    private static string UnlockMethodKey(Guid userId) => UnlockMethodKeyPrefix + userId.ToString("N");

    public Guid? CurrentUserId
    {
        get
        {
            var value = Preferences.Default.Get(UserIdKey, string.Empty);
            return Guid.TryParse(value, out var userId) ? userId : null;
        }
    }

    public string? CurrentEmail
    {
        get
        {
            var value = Preferences.Default.Get(EmailKey, string.Empty);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    public string? CurrentDisplayName
    {
        get
        {
            var value = Preferences.Default.Get(DisplayNameKey, string.Empty);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    public bool EmailVerified => Preferences.Default.Get(EmailVerifiedKey, false);

    public Guid? CurrentTripId
    {
        get
        {
            var value = Preferences.Default.Get(TripIdKey, string.Empty);
            return Guid.TryParse(value, out var tripId) ? tripId : null;
        }
    }

    public string? CurrentDestinationName
    {
        get
        {
            var value = Preferences.Default.Get(DestinationNameKey, string.Empty);
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }
    }

    public async Task SaveAsync(AuthSessionDto session) => await SaveCoreAsync(session, null, default);

    public async Task<bool> SaveIfCurrentAsync(AuthSessionDto session, long expectedContextVersion) =>
        await SaveIfCurrentAsync(session, expectedContextVersion, default).ConfigureAwait(false) is not null;

    // A continuation must follow the exact session it published, even on re-entry to the same trip.
    internal Task<long?> SaveIfCurrentAsync(AuthSessionDto session, long expectedContextVersion, CancellationToken ct) =>
        SaveCoreAsync(session, expectedContextVersion, ct);

    private async Task<long?> SaveCoreAsync(AuthSessionDto session, long? expectedContextVersion, CancellationToken ct)
    {
        long invalidation;
        Task logoutFinished;
        lock (_sessionStateLock)
        {
            invalidation = _sessionInvalidationVersion;
            logoutFinished = _logoutFinished;
        }
        // A new login must not replace the outgoing credential during revocation or cache cleanup.
        await logoutFinished.WaitAsync(ct).ConfigureAwait(false);
        await _sessionWriteGate.WaitAsync(ct).ConfigureAwait(false);
        string? stagedKey = null;
        try
        {
            lock (_sessionStateLock)
            {
                if (ct.IsCancellationRequested || invalidation != _sessionInvalidationVersion
                    || expectedContextVersion.HasValue && expectedContextVersion.Value != _contextVersion) return null;
            }
            stagedKey = StagedTokenPrefix + Guid.NewGuid().ToString("N");
            // Publish the pointer and profile together only after encrypted token persistence.
            // An obsolete secure-storage continuation never overwrites the active token slot.
            await SecureStorage.Default.SetAsync(stagedKey, session.Token).ConfigureAwait(false);
            string previousKey;
            long publishedVersion;
            lock (_sessionStateLock)
            {
                if (ct.IsCancellationRequested || invalidation != _sessionInvalidationVersion
                    || expectedContextVersion.HasValue && expectedContextVersion.Value != _contextVersion)
                {
                    return null;
                }
                previousKey = Preferences.Default.Get(TokenStorageKey, TokenKey);
                PublishSession(session, stagedKey);
                publishedVersion = _contextVersion;
                stagedKey = null;
            }
            RemoveTokenQuietly(previousKey);
            if (previousKey != TokenKey) RemoveTokenQuietly(TokenKey);
            if (publishedVersion == ContextVersion) StateChanged?.Invoke(this, EventArgs.Empty);
            if (publishedVersion == ContextVersion) SyncRequested?.Invoke(this, EventArgs.Empty);
            return publishedVersion;
        }
        finally
        {
            if (stagedKey is not null) RemoveTokenQuietly(stagedKey);
            _sessionWriteGate.Release();
        }
    }

    private static void RemoveTokenQuietly(string key)
    {
        try { SecureStorage.Default.Remove(key); }
        catch (Exception error) { ClientDiagnostics.Record("auth_token_cleanup_failed", exception: error); }
    }

    private void PublishSession(AuthSessionDto session, string storageKey)
    {
        SetFeatures(null);
        PlacePhotoVersion = 0;
        // A sync 401 for the retired Free credential can race with confirmed pass recovery.
        // Never carry that credential's expiry over to the newly issued paid token.
        if (CurrentUserId != session.UserId || CurrentTripId != session.TripId
            || IsFreeMapPreview && session.AccessMode == SessionAccessMode.Builder
                && session.TrialAccess is { IsTrial: false, State: TrialAccessState.Paid })
            Preferences.Default.Remove(AccessExpiresAtUtcKey);
        Preferences.Default.Set(UserIdKey, session.UserId.ToString());
        Preferences.Default.Set(EmailKey, session.Email);
        Preferences.Default.Set(EmailVerifiedKey, session.EmailVerified);
        Preferences.Default.Set(DisplayNameKey, session.DisplayName);
        if (session.TripId.HasValue)
        {
            Preferences.Default.Set(TripIdKey, session.TripId.Value.ToString());
        }
        else
        {
            Preferences.Default.Remove(TripIdKey);
        }

        if (!string.IsNullOrWhiteSpace(session.DestinationName))
        {
            Preferences.Default.Set(DestinationNameKey, session.DestinationName);
        }
        else
        {
            Preferences.Default.Remove(DestinationNameKey);
        }

        Preferences.Default.Set(MustChangePasswordKey, session.MustChangePassword);
        Preferences.Default.Set(AccessModeKey, session.AccessMode.ToString());
        Preferences.Default.Set(ExperienceModeKey, session.ExperienceMode.ToString());
        Preferences.Default.Set(CanEditItineraryKey, session.Capabilities?.CanEditItinerary ?? session.AccessMode == SessionAccessMode.Builder);
        Preferences.Default.Set(CanSearchGooglePlacesKey, session.Capabilities?.CanSearchGooglePlaces ?? session.AccessMode != SessionAccessMode.FreeMapPreview);
        Preferences.Default.Set(HasCuratedDocsKey, session.Capabilities?.HasCuratedDocs ?? session.AccessMode == SessionAccessMode.Trip);
        Preferences.Default.Set(RequiresTripSetupKey, session.Capabilities?.RequiresTripSetup ?? false);
        Preferences.Default.Set(CanCalculateRoutesKey, session.Capabilities?.CanCalculateRoutes ?? session.AccessMode != SessionAccessMode.FreeMapPreview);
        Preferences.Default.Set(
            BiometricEnabledKey,
            session.AccessMode != SessionAccessMode.FreeMapPreview && !session.MustChangePassword);
        ApplyTrialAccess(session.TrialAccess);
        Preferences.Default.Set(TokenStorageKey, storageKey);
        Preferences.Default.Set(SignedOutKey, false);
        Interlocked.Increment(ref _contextVersion);
    }

    public async Task<string?> GetTokenAsync()
    {
        string storageKey;
        long context;
        lock (_sessionStateLock)
        {
            if (!HasSession) return null;
            storageKey = Preferences.Default.Get(TokenStorageKey, TokenKey);
            context = _contextVersion;
        }
        try
        {
            var token = await SecureStorage.Default.GetAsync(storageKey).ConfigureAwait(false);
            lock (_sessionStateLock)
                return HasSession && context == _contextVersion
                    && storageKey == Preferences.Default.Get(TokenStorageKey, TokenKey) ? token : null;
        }
        catch
        {
            return null;
        }
    }

    public void MarkPasswordChanged()
    {
        lock (_sessionStateLock)
        {
            Preferences.Default.Set(MustChangePasswordKey, false);
            Preferences.Default.Set(BiometricEnabledKey, true);
        }
    }

    public void ApplyCapabilities(TravelerCapabilitiesDto capabilities)
    {
        lock (_sessionStateLock)
        {
            Preferences.Default.Set(CanEditItineraryKey, capabilities.CanEditItinerary);
            Preferences.Default.Set(CanSearchGooglePlacesKey, capabilities.CanSearchGooglePlaces);
            Preferences.Default.Set(HasCuratedDocsKey, capabilities.HasCuratedDocs);
            Preferences.Default.Set(RequiresTripSetupKey, capabilities.RequiresTripSetup);
            Preferences.Default.Set(CanCalculateRoutesKey, capabilities.CanCalculateRoutes);
        }
    }

    // A denial of the entire included-document list supersedes older in-flight sync responses.
    internal void DenyCuratedDocumentsIfCurrent(long expectedVersion)
    {
        lock (_sessionStateLock)
        {
            if (!HasSession || expectedVersion != _contextVersion) return;
            _accessDenials++;
            Preferences.Default.Set(HasCuratedDocsKey, false);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    // The route endpoint denies this capability independently of the catalog.
    internal void DenyRoutesIfCurrent(long expectedVersion)
    {
        lock (_sessionStateLock)
        {
            if (expectedVersion != _contextVersion || !CanCalculateRoutes) return;
            _accessDenials++;
            Preferences.Default.Set(CanCalculateRoutesKey, false);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
        if (ContextVersion == expectedVersion) SyncRequested?.Invoke(this, EventArgs.Empty);
    }

    internal void ExpireIfCurrent(long expectedVersion)
    {
        lock (_sessionStateLock)
        {
            if (!HasSession || expectedVersion != _contextVersion) return;
            _accessDenials++;
            SetFeatures(null);
            Preferences.Default.Set(AccessExpiresAtUtcKey, DateTimeOffset.UnixEpoch.ToString("O"));
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void HideFeaturesIfCurrent(long expectedVersion)
    {
        lock (_sessionStateLock)
        {
            if (!HasSession || expectedVersion != _contextVersion) return;
            _accessDenials++;
            SetFeatures(null);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ApplySyncState(MobileSyncStateDto state) => TryApplySyncState(state, ContextVersion, AccessDenials);

    internal long? TryApplySyncState(MobileSyncStateDto state, long expectedVersion, long expectedDenials)
    {
        long applied;
        lock (_sessionStateLock)
        {
            if (!HasSession || expectedVersion != _contextVersion || expectedDenials != _accessDenials
                || state.TripId.HasValue && state.TripId != CurrentTripId) return null;
            if (state.AccessMode.HasValue)
                Preferences.Default.Set(AccessModeKey, state.AccessMode.Value.ToString());
            ApplyCapabilities(state.Capabilities);
            Preferences.Default.Set(AccessExpiresAtUtcKey, state.AccessExpiresAtUtc.ToString("O"));
            // A feature-only change must not interrupt login, trip setup or an active edit.
            var trial = state.TrialAccess;
            var sameTrial = trial?.IsTrial == true && TrialState == trial.State
                && TrialEditingExpiresAtUtc == trial.EditingExpiresAtUtc && TrialDraftExpiresAtUtc == trial.DraftExpiresAtUtc
                && FreePolicy == trial.FreePolicy && TrialAssistantRequestsRemaining == trial.AssistantRequestsRemaining
                && DayImprovementsRemaining == trial.DayImprovementsRemaining;
            ApplyTrialAccess(trial, advanceVersion: !sameTrial);
            SetFeatures(HasActiveAccess && state.TripId == CurrentTripId ? state.Features : null);
            PlacePhotoVersion = state.PlacePhotoVersion;
            applied = _contextVersion;
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
        return applied;
    }

    public void ApplyTrialAccess(TrialAccessStatusDto? trial) => ApplyTrialAccess(trial, advanceVersion: true);

    private void ApplyTrialAccess(TrialAccessStatusDto? trial, bool advanceVersion)
    {
        lock (_sessionStateLock)
        {
            if (trial is null || !trial.IsTrial)
            {
                ClearTrialAccess();
                return;
            }

            Preferences.Default.Set(TrialStateKey, trial.State.ToString());
            Preferences.Default.Set("auth_free_policy", (int)trial.FreePolicy);
            Preferences.Default.Set("auth_day_improvements_remaining", trial.DayImprovementsRemaining);
            SetTimestamp(TrialEditingExpiresAtUtcKey, trial.EditingExpiresAtUtc);
            SetTimestamp(TrialDraftExpiresAtUtcKey, trial.DraftExpiresAtUtc);
            Preferences.Default.Set(TrialAssistantRemainingKey, trial.AssistantRequestsRemaining);
            Preferences.Default.Set(TrialPassPriceKey, trial.PassPrice.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Preferences.Default.Set(TrialCurrencyKey, trial.Currency);
            Preferences.Default.Set(TrialPurchaseUrlKey, trial.PurchaseUrl ?? string.Empty);
            Preferences.Default.Set(CanEditItineraryKey, trial.CanEdit);
            if (!HasActiveAccess && _features is not null) SetFeatures(null);
            if (advanceVersion) Interlocked.Increment(ref _contextVersion);
        }
    }

    public void MarkTripConfigured(Guid tripId, string? destinationName = null)
    {
        bool changed;
        lock (_sessionStateLock)
        {
            changed = CurrentTripId != tripId;
            if (changed) SetFeatures(null);
            Preferences.Default.Set(TripIdKey, tripId.ToString());
            Preferences.Default.Set(RequiresTripSetupKey, false);
            if (!string.IsNullOrWhiteSpace(destinationName))
            {
                Preferences.Default.Set(DestinationNameKey, destinationName);
            }
            Interlocked.Increment(ref _contextVersion);
        }
        if (changed)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
            SyncRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    public void MarkTripDeleted()
    {
        lock (_sessionStateLock)
        {
            SetFeatures(null);
            Preferences.Default.Remove(TripIdKey);
            Preferences.Default.Set(RequiresTripSetupKey, true);
            Interlocked.Increment(ref _contextVersion);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
        SyncRequested?.Invoke(this, EventArgs.Empty);
    }

    internal async Task LogoutAsync(long expectedContextVersion, Func<Guid?, Task> resetContent,
        Func<string, CancellationToken, Task> revoke)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string storageKey;
        Guid? userId;
        lock (_sessionStateLock)
        {
            if (expectedContextVersion != _contextVersion || !HasSession) return;
            storageKey = Preferences.Default.Get(TokenStorageKey, TokenKey);
            userId = CurrentUserId;
            BeginLogout();
            _logoutFinished = finished.Task;
        }

        var revocation = TryRevokeAsync(storageKey, revoke);
        try
        {
            await resetContent(userId);
        }
        finally
        {
            try
            {
                await revocation;
                ClearCore(beginLogout: false);
            }
            finally { finished.SetResult(); }
        }
    }

    private static async Task TryRevokeAsync(string storageKey, Func<string, CancellationToken, Task> revoke)
    {
        try
        {
            // This read is only for revocation. Ordinary reads must still reject the signed-out session.
            var token = await SecureStorage.Default.GetAsync(storageKey)
                .WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(token)) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await revoke(token, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch
        {
            // Storage failure or an offline server cannot prevent local logout.
        }
    }

    public void BeginLogout()
    {
        lock (_sessionStateLock)
        {
            // Persist before navigation/native cleanup: a killed process must reopen at PIN.
            Preferences.Default.Set(SignedOutKey, true);
            SetFeatures(null);
            Preferences.Default.Remove(BiometricEnabledKey);
            Interlocked.Increment(ref _contextVersion);
            _sessionInvalidationVersion++;
        }
    }

    public void Clear() => ClearCore(beginLogout: true);

    private void ClearCore(bool beginLogout)
    {
        lock (_sessionStateLock)
        {
            if (beginLogout) BeginLogout();
            Preferences.Default.Remove(UserIdKey);
            Preferences.Default.Remove(EmailKey);
            Preferences.Default.Remove(EmailVerifiedKey);
            Preferences.Default.Remove(DisplayNameKey);
            Preferences.Default.Remove(TripIdKey);
            Preferences.Default.Remove(DestinationNameKey);
            Preferences.Default.Remove(MustChangePasswordKey);
            Preferences.Default.Remove(BiometricEnabledKey);
            Preferences.Default.Remove(AccessModeKey);
            Preferences.Default.Remove(ExperienceModeKey);
            Preferences.Default.Remove(CanEditItineraryKey);
            Preferences.Default.Remove(CanSearchGooglePlacesKey);
            Preferences.Default.Remove(HasCuratedDocsKey);
            Preferences.Default.Remove(RequiresTripSetupKey);
            Preferences.Default.Remove(CanCalculateRoutesKey);
            Preferences.Default.Remove(AccessExpiresAtUtcKey);
            ClearTrialAccess();
            var activeTokenKey = Preferences.Default.Get(TokenStorageKey, TokenKey);
            RemoveTokenQuietly(activeTokenKey);
            Preferences.Default.Remove(TokenStorageKey);
            RemoveTokenQuietly(TokenKey);
            Interlocked.Increment(ref _contextVersion);
        }
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static DateTimeOffset? ReadTimestamp(string key) =>
        DateTimeOffset.TryParse(
            Preferences.Default.Get(key, string.Empty),
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out var value) ? value : null;

    private static void SetTimestamp(string key, DateTimeOffset? value)
    {
        if (value.HasValue) Preferences.Default.Set(key, value.Value.ToString("O"));
        else Preferences.Default.Remove(key);
    }

    private static void ClearTrialAccess()
    {
        Preferences.Default.Remove(TrialStateKey);
        Preferences.Default.Remove(TrialEditingExpiresAtUtcKey);
        Preferences.Default.Remove("auth_free_policy");
        Preferences.Default.Remove("auth_day_improvements_remaining");
        Preferences.Default.Remove(TrialDraftExpiresAtUtcKey);
        Preferences.Default.Remove(TrialAssistantRemainingKey);
        Preferences.Default.Remove(TrialPassPriceKey);
        Preferences.Default.Remove(TrialCurrencyKey);
        Preferences.Default.Remove(TrialPurchaseUrlKey);
    }
}
