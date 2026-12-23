using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// Only the date, city and optional wall-clock interval cross into the assistant.
// In particular, a map origin isn't a GPS fix or a grant to read a catalog item.
internal sealed record NearbyAssistantRoute(long Version, Guid UserId, Guid TripId, int Revision,
    DateOnly Date, string City, DayGap? Gap)
{
    internal NearbyAssistantRoute? Resolve(AuthSessionService session, TripScheduleDto? schedule, DateTimeOffset now)
    {
        if (Version != session.ContextVersion || !session.CanUseAssistant || !DayMapMarker.CanRead(session)
            || UserId != session.CurrentUserId || TripId != session.CurrentTripId
            || schedule is null || schedule.TripId != TripId || schedule.Revision != Revision
            || Date < schedule.StartsOn || Date > schedule.EndsOn
            || session.IsFreeMapPreview && !FreePlanningPolicy.CanPlanDate(schedule.StartsOn, Date)) return null;
        if (Gap is null) return this;

        // A clock tick can shorten today's gap. Never move it across a booking or to a different day.
        var window = TravelTimeWindowPolicy.Resolve(Date, Gap.Start, Gap.End, [],
            UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, now));
        if (window is null || !DayAgenda.Gaps(schedule, Date, now, minimumMinutes: 1)
            .Any(g => g.Period == Gap.Period && g.Start <= window.StartsAtLocal && g.End >= Gap.End)) return null;
        return this with { Gap = Gap with { Start = window.StartsAtLocal } };
    }

    internal string Prompt()
    {
        var l = LocalizationResourceManager.Instance;
        return Gap is null ? string.Format(l.CurrentCulture, l["RevNearbyDayQuestion"], Date, City)
            : string.Format(l.CurrentCulture, l["RevNearbyGapQuestion"], Date, City, Gap.Range);
    }
}

public sealed partial class TravelChatViewModel
{
    private (NearbyAssistantRoute Route, string Prompt, string Previous)? _nearbyDraft;

    internal void OpenNearbyConversation(NearbyAssistantRoute route)
    {
        if (IsBusy || route.Resolve(sessionService, _assistantSchedule, DateTimeOffset.UtcNow) is not { } valid)
        {
            ErrorMessage = Resource("RevNearbyChanged");
            return;
        }
        ReleaseNearbyDraft();
        _assistantDateSelectedByTraveler = true;
        PlanningDate = valid.Date.ToDateTime(TimeOnly.MinValue);
        City = valid.City;
        _conversationId = null;
        OpenAssistantConversation();
        var prompt = valid.Prompt();
        _nearbyDraft = (valid, prompt, MessageText);
        MessageText = prompt;
    }

    internal void ReleaseNearbyDraft()
    {
        if (_nearbyDraft is not { } draft) return;
        _nearbyDraft = null;
        if (MessageText == draft.Prompt || string.IsNullOrWhiteSpace(MessageText))
            MessageText = draft.Route.Version == sessionService.ContextVersion ? draft.Previous : string.Empty;
    }

    private bool ValidateNearbyDraft()
    {
        if (_nearbyDraft is not { } draft) return true;
        if (DateOnly.FromDateTime(PlanningDate) != draft.Route.Date
            || draft.Route.Resolve(sessionService, _assistantSchedule, DateTimeOffset.UtcNow) is not { } valid)
        {
            ErrorMessage = Resource("RevNearbyChanged");
            return false;
        }
        if (MessageText == draft.Prompt && valid != draft.Route)
        {
            var prompt = valid.Prompt();
            _nearbyDraft = (valid, prompt, draft.Previous);
            MessageText = prompt;
        }
        return true;
    }
}
