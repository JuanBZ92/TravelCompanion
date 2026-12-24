using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

internal sealed class ItineraryEditorFixture : IDisposable
{
    private readonly Shell _previousShell = Shell.Current;
    private readonly OfflineCacheService _disk = new();
    public AuthSessionService Session { get; } = new();
    public TravelCompanionApiClient Api { get; } = new();
    public MobileBootstrapStore Bootstrap { get; } = new();
    public BuilderTripSetupDto Setup { get; set; }
    public ItineraryItemEditorViewModel Editor { get; }
    public List<(Guid? Id, ItineraryItemMutationRequest Request)> Writes { get; } = [];
    public ScheduleItemDto? Saved { get; private set; }

    private ItineraryEditorFixture(string zone)
    {
        Setup = new(true, Guid.NewGuid(), 1, new(2027, 5, 10), new(2027, 5, 16), "Japan", zone,
            [new("Tokyo", new(2027, 5, 10), new(2027, 5, 13), "Sakura QA", "Base A, Tokyo"),
             new("Kyoto", new(2027, 5, 13), new(2027, 5, 16), "Kamo QA", "Base B, Kyoto")]);
        Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(Setup);
        Api.SaveItinerary = SaveAsync;
        Editor = NewEditor();
    }

    public static async Task<ItineraryEditorFixture> CreateAsync(string zone = "Asia/Tokyo")
    {
        var fixture = new ItineraryEditorFixture(zone);
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "editor@example.test", "Traveler", false, "test",
            fixture.Setup.TripId, AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
        Shell.Current = new();
        return fixture;
    }

    public ItineraryItemEditorViewModel NewEditor(TimeProvider? clock = null, TripDocumentAttachmentService? attachments = null,
        ReservationDocumentLinkStore? links = null) => new(Api, Session, Bootstrap, new(),
        new(Session, Bootstrap, new(), Api, NullLogger<MapViewModel>.Instance),
        new(Api, Session, _disk, new(), NullLogger<BuilderTripStore>.Instance), new(_disk, Session), new Notifications(),
        new(Session, Api), clock, attachments, links);

    private Task<ItineraryItemMutationResponse?> SaveAsync(Guid? id, ItineraryItemMutationRequest request)
    {
        Writes.Add((id, request));
        Setup = Setup with { Revision = Setup.Revision + 1 };
        Saved = MobileSyncFixture.Item(request.Title, 9) with
        {
            Id = id ?? Guid.NewGuid(), Owner = ItineraryItemOwner.Traveler, Date = request.Date,
            StartsAt = request.StartsAt ?? new TimeOnly(9, 0), EndsAt = request.EndsAt, PeriodKey = request.PeriodKey,
            TimePrecision = request.UseExactTime ? ItineraryTimePrecision.Exact : ItineraryTimePrecision.PeriodOnly,
            DurationMinutes = request.DurationMinutes, TimeZoneId = request.TimeZoneId, ReminderEnabled = request.ReminderEnabled,
            City = request.City ?? "", LocationName = request.LocationName ?? "", Address = request.Address ?? "",
            TransferDestinationCity = request.TransferDestinationCity, RecommendationId = request.RecommendationId,
            PlanningKind = request.IsPersonalReservation == true ? ScheduleItemKind.TravelerReservation
                : request.RecommendationId.HasValue ? ScheduleItemKind.Recommendation : ScheduleItemKind.ManualEvent,
            Flexibility = request.IsPersonalReservation == true ? ItineraryFlexibility.ConfirmedReservation : ItineraryFlexibility.FixedByTraveler,
            ConfirmationCode = request.ConfirmationCode ?? ""
        };
        return Task.FromResult<ItineraryItemMutationResponse?>(new(true, "", Setup.Revision, Saved));
    }

    public void Dispose()
    {
        Editor.CancelPlaceSearches();
        Session.Clear();
        Shell.Current = _previousShell;
    }

    private sealed class Notifications : ILocalReservationNotifications
    {
        public bool PreviewOnly => true;
        public Task<bool> RequestPermissionAsync() => throw new NotSupportedException();
        public Task ReplaceAsync(IReadOnlyList<ReservationReminderDto> reminders) => throw new NotSupportedException();
        public Task ShowTestAsync(string title, string body) => throw new NotSupportedException();
    }
}
