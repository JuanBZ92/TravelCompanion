using System.Text.Json;

namespace TravelCompanion.Mobile.Services;

public sealed class AnalyticsConsentService(AuthSessionService sessions)
{
    internal enum Status { Unknown, Granted, WithdrawalPending, Withdrawn }
    internal readonly record struct Decision(Status State, Guid Revision);
    internal readonly record struct Snapshot(Guid UserId, long SessionVersion, Decision Choice);

    private readonly object _lock = new();

    public bool IsGranted => Capture()?.Choice.State == Status.Granted;
    public bool WithdrawalPending => Capture()?.Choice.State == Status.WithdrawalPending;

    internal Snapshot? Capture()
    {
        lock (_lock)
        {
            var version = sessions.ContextVersion;
            if (!sessions.HasSession || sessions.CurrentUserId is not { } user) return null;
            var decision = Read(user);
            return sessions.ContextVersion == version ? new(user, version, decision) : null;
        }
    }

    internal bool IsCurrent(Snapshot snapshot) => Capture() == snapshot;

    // Server reads can initialize consent or reduce it. Only an explicit, acknowledged
    // action can undo a local withdrawal, even after a restart or a delayed GET.
    internal bool ApplyProfile(Snapshot beforeRead, bool granted)
    {
        lock (_lock)
        {
            if (!IsCurrent(beforeRead)) return false;
            if (granted && beforeRead.Choice.State == Status.Unknown)
                Write(beforeRead, Status.Granted);
            else if (!granted && beforeRead.Choice.State == Status.Granted)
                Write(beforeRead, Status.Withdrawn);
            else return false;
            return true;
        }
    }

    internal Snapshot? BeginChange(bool granted)
    {
        lock (_lock)
        {
            if (Capture() is not { } current) return null;
            if (granted && current.Choice.State == Status.WithdrawalPending) return null;

            // Fail closed on process death or a lost grant response. A retry may only
            // send a withdrawal, never consent on behalf of the traveler.
            return Write(current, Status.WithdrawalPending);
        }
    }

    internal bool Acknowledge(Snapshot pending, bool granted)
    {
        lock (_lock)
        {
            if (!IsCurrent(pending)) return false;
            Write(pending, granted ? Status.Granted : Status.Withdrawn);
            return true;
        }
    }

    private static Snapshot Write(Snapshot current, Status state)
    {
        var choice = new Decision(state, Guid.NewGuid());
        // One preference keeps the effective permission and its queue revision together.
        Preferences.Default.Set(Key(current.UserId), JsonSerializer.Serialize(choice));
        return current with { Choice = choice };
    }

    private static Decision Read(Guid user)
    {
        var value = Preferences.Default.Get(Key(user), string.Empty);
        if (value.Length == 0) return default;
        try { return JsonSerializer.Deserialize<Decision>(value); }
        catch (JsonException) { return new(Status.WithdrawalPending, Guid.Empty); }
    }

    private static string Key(Guid userId) => $"analytics_decision_{userId:N}";
}
