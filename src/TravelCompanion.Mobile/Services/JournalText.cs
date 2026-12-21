namespace TravelCompanion.Mobile.Services;

public static class JournalText
{
    public static string Get(string key) => LocalizationResourceManager.Instance[key];
    public static string Format(string key, params object[] values) => string.Format(Get(key), values);
    public static string Title(JournalMemory memory) => string.IsNullOrWhiteSpace(memory.Title)
        ? Format("JournalDateTitle", memory.Date.ToString("M")) : memory.Title;
    public static string DisplayTitle(JournalMemory memory) => !string.IsNullOrWhiteSpace(memory.Title)
        ? memory.Title : !string.IsNullOrWhiteSpace(memory.City) ? memory.City : Title(memory);
    public static string DayHeading(DateOnly date, string? city = null, bool includeYear = false)
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        var text = date.ToString(Get("KyotoJournalDayFormat") + (includeYear ? " yyyy" : ""), culture);
        text = char.ToUpper(text[0], culture) + text[1..];
        return string.IsNullOrWhiteSpace(city) ? text : $"{text}   ·   {city}";
    }
    public static string Memories(int count) => Format(count == 1 ? "JournalOneMemory" : "JournalManyMemories", count);
    public static string Photos(int count) => Format(count == 1 ? "JournalOnePhoto" : "JournalManyPhotos", count);

    public static bool HasPendingChanges(JournalMemory memory) => memory.Pending is not null
        || memory.FreePending is not null || memory.DeletePending is not null;

    public static bool ShowSavedOffline(JournalMemory memory, JournalSynchronizationState state, bool editing) =>
        !editing && state == JournalSynchronizationState.Offline && !memory.IsDraft
        && !memory.HasConflict && !memory.Deleted && HasPendingChanges(memory);

    public static string SynchronizationStatus(JournalMemory memory, JournalSynchronizationState state)
    {
        if (memory.HasConflict) return Get("JournalConflict");
        if (memory.IsDraft) return "";
        if (state == JournalSynchronizationState.LocalOnly) return Get("JournalLocalOnly");
        if (!HasPendingChanges(memory)) return memory.Revision > 0 ? Get("JournalSynced") : "";
        return Get(state switch
        {
            JournalSynchronizationState.Synchronizing => "JournalSyncing",
            JournalSynchronizationState.Offline => "JournalSyncOffline",
            JournalSynchronizationState.Failed => "JournalSyncFailed",
            _ => "JournalPending"
        });
    }

    public static bool ShouldRetrySynchronization(JournalMemory memory, JournalSynchronizationState state) =>
        !memory.IsDraft && !memory.HasConflict && HasPendingChanges(memory)
        && state is not (JournalSynchronizationState.Synchronizing or JournalSynchronizationState.Offline
            or JournalSynchronizationState.LocalOnly);
}
