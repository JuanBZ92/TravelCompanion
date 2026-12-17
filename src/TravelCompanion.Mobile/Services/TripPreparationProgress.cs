using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed record TripPreparationProgress(bool HasSchedule, int ActivityDays, int Issues,
    string OfflineStatusKey, int DownloadedResources, int DownloadableResources)
{
    public static TripPreparationProgress Create(Guid tripId, TripScheduleDto? schedule,
        OfflineTripManifest? manifest, long? catalogVersion = null, long? documentsVersion = null)
    {
        var matching = schedule?.TripId == tripId;
        if (manifest?.TripId != tripId) manifest = null;
        var days = matching ? schedule!.Items.Where(x => x.Type == ReservationType.Event
            && x.Date >= schedule.StartsOn && x.Date <= schedule.EndsOn).Select(x => x.Date).Distinct().Count() : 0;
        var issues = matching ? ScheduleReviewAnalyzer.Analyze(schedule!.Items, schedule.StartsOn, schedule.EndsOn)
            .Sum(x => x.Issues.Count) : 0;
        var status = StatusKey(matching ? schedule : null, manifest, catalogVersion, documentsVersion);
        return new(matching, days, issues, status,
            manifest?.Resources.Count(x => x.State == "available") ?? 0,
            manifest?.Resources.Count(x => x.State != "external") ?? 0);
    }

    private static string StatusKey(TripScheduleDto? schedule, OfflineTripManifest? manifest,
        long? catalogVersion, long? documentsVersion) =>
        manifest is null ? "OfflineNotPrepared" : !manifest.IsComplete || schedule is null ? "OfflineIncomplete"
            : manifest.HasUpdate(schedule.Revision, catalogVersion, documentsVersion) ? "OfflineUpdate" : "OfflineReady";

    public static string DescribeOffline(Guid tripId, TripScheduleDto? schedule, OfflineTripManifest? manifest,
        long? catalogVersion, long? documentsVersion)
    {
        if (manifest?.TripId != tripId) manifest = null;
        var strings = LocalizationResourceManager.Instance;
        var key = StatusKey(schedule?.TripId == tripId ? schedule : null, manifest, catalogVersion, documentsVersion);
        var text = strings[key];
        if (manifest?.DownloadedAt is { } at) text += $" · {at.ToLocalTime():g}";
        var pending = manifest?.Resources.Where(item => item.State == "pending")
            .Select(item => item.Key switch
            {
                "places" => strings["OfflinePlaces"],
                "documents" => strings["TabDocs"],
                _ => item.Title
            }).ToArray();
        return pending is { Length: > 0 }
            ? text + " · " + string.Format(strings["OfflinePendingResources"], string.Join(", ", pending))
            : text;
    }
}
