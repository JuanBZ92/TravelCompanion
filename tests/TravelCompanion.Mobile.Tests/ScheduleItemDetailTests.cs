using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ScheduleItemDetailTests
{
    [Fact]
    public async Task Paid_route_uses_the_arrival_hotel_and_rejects_mismatched_trip_or_lost_permission()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var session = fixture.Session;
        var disk = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(disk, session);
        var detail = new ScheduleItemDetailViewModel(fixture.Api, session, fixture.Bootstrap, disk,
            new(disk, session, fixture.Api, links), links);
        var builder = new BuilderTripStore(fixture.Api, session, disk, new(), NullLogger<BuilderTripStore>.Instance);
        var item = MobileSyncFixture.Item("Lunch", 12) with
        {
            Date = fixture.Setup.Segments[1].StartsOn, StartsAt = new(12, 30), Owner = ItineraryItemOwner.Traveler,
            Latitude = 35, Longitude = 135, PlanningKind = ScheduleItemKind.ConfirmedReservation
        };
        var trip = new TripScheduleDto(session.CurrentTripId!.Value, "QA", "Japan",
            fixture.Setup.ArrivalDate!.Value, fixture.Setup.DepartureDate!.Value, [item]);
        var snapshot = new MobileBootstrapDto(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "Japan", "japan", "Japan", "", ""),
            new(session.CurrentUserId!.Value, "", "QA", [], [], [], []), [], [], trip);
        detail.ScheduleItem = item;
        Assert.Equal(LocalizationResourceManager.Instance["DayActivityReservation"], detail.ReservationTypeLabel);
        Assert.True(detail.CanEditItem);
        Assert.True(detail.CanPlanRoute);
        fixture.Bootstrap.Value = snapshot with { Schedule = trip with { TripId = Guid.NewGuid() } };
        Assert.Null(await detail.GetRouteContextAsync(builder));
        fixture.Bootstrap.Value = snapshot;
        var context = await detail.GetRouteContextAsync(builder);
        Assert.NotNull(context);
        Assert.Equal(fixture.Setup.Segments[1].HotelName, context.Value.Hotel?.Name);
        Assert.Equal(item.Id, Assert.Single(context.Value.Schedule.Items).Id);
        detail.ScheduleItem = item with { TimePrecision = ItineraryTimePrecision.PeriodOnly };
        Assert.False(detail.CanPlanRoute);
        detail.ScheduleItem = item with { Latitude = null, Longitude = null, Address = "Local street" };
        Assert.True(detail.CanOpenMaps);
        Assert.False(detail.CanPlanRoute);
        detail.ScheduleItem = item with { Owner = ItineraryItemOwner.Yuku };
        Assert.False(detail.CanEditItem);
        session.ApplyCapabilities(new(true, true, true, false, false, false));
        Assert.False(detail.CanPlanRoute);
        Assert.Null(await detail.GetRouteContextAsync(builder));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Revoked_catalog_access_hides_both_downloaded_and_remote_links_but_keeps_personal_files(bool downloaded)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var session = fixture.Session;
        session.ApplyCapabilities(new(true, true, true, true, false, true));
        var disk = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(disk, session);
        var documents = new TripDocumentStore(disk, session, fixture.Api, links);
        var item = MobileSyncFixture.Item("Reservation", 12);
        var detail = new ScheduleItemDetailViewModel(fixture.Api, session, fixture.Bootstrap, disk, documents, links)
            { ScheduleItem = item };
        var file = await documents.AttachAsync(new MemoryStream("%PDF-1.7 test"u8.ToArray()), "catalog.pdf");
        const string url = "/trip-files/catalog.pdf";
        await disk.SaveAsync($"personal-documents-{session.CurrentUserId:N}-{session.CurrentTripId:N}",
            new List<LocalTripDocument> { file with { SourceUrl = url } });
        var own = await documents.AttachAsync(new MemoryStream("%PDF-1.7 note"u8.ToArray()), "personal.pdf");
        await links.SetAsync(new(item.Id, downloaded ? file.Id : null, downloaded ? null : url, file.Title));
        await detail.RefreshLinkedDocumentAsync();
        Assert.True(detail.HasLinkedDocument);
        Assert.Equal(file.Title, detail.LinkedDocumentTitle);
        session.ApplyCapabilities(new(true, true, true, false, false, true));
        detail.CheckEditorialAccess();
        Assert.False(detail.HasLinkedDocument);
        Assert.Empty(detail.LinkedDocumentTitle);
        var opens = Launcher.OpenFileCalls;
        await detail.OpenLinkedDocumentCommand.ExecuteAsync(null);
        Assert.Equal(opens, Launcher.OpenFileCalls);
        string[] labels = [];
        Shell.Current.SelectAction = (_, options) => { labels = options; return Task.FromResult(options[0]); };
        await detail.LinkDocumentCommand.ExecuteAsync(null);
        Assert.Contains(own.Title, Assert.Single(labels));
        Assert.Equal(own.Id, (await links.GetAsync(item.Id))?.LocalDocumentId);
        Assert.Equal(own.Title, detail.LinkedDocumentTitle);

        session.MarkTripConfigured(Guid.NewGuid());
        Assert.False(detail.HasLinkedDocument);
        Assert.Empty(detail.LinkedDocumentTitle);
        Assert.False(detail.CanLinkDocument);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Document_choices_reject_a_different_trip_and_recheck_permission_after_the_sheet(bool sameTrip)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var session = fixture.Session;
        session.ApplyCapabilities(new(true, true, true, true, false, true));
        var disk = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(disk, session);
        var item = MobileSyncFixture.Item("Reservation", 12);
        var detail = new ScheduleItemDetailViewModel(fixture.Api, session, fixture.Bootstrap, disk,
            new(disk, session, fixture.Api, links), links) { ScheduleItem = item };
        await disk.SaveAsync($"mobile-docs-{session.CurrentTripId}-{session.CurrentUserId}",
            new TravelDocsDto(sameTrip ? session.CurrentTripId!.Value : Guid.NewGuid(), "QA", "Japan",
                item.Date, item.Date, null, [], [new(Guid.NewGuid(), TravelDocumentCategory.Other, "Ticket", "", "/file", 0)], []));
        string[] labels = [];
        Shell.Current.SelectAction = (_, options) =>
        {
            labels = options;
            session.ApplyCapabilities(new(true, true, true, false, false, true));
            return Task.FromResult(options[0]);
        };
        await detail.LinkDocumentCommand.ExecuteAsync(null);
        if (sameTrip) Assert.Contains("Ticket", Assert.Single(labels));
        else Assert.Empty(labels);
        Assert.Null(await links.GetAsync(item.Id));
    }

    [Theory]
    [InlineData("es", "Evento", "Dirección no disponible", "Mapa de", "Volver", "Abrir ubicación en Google Maps")]
    [InlineData("en-US", "Event", "Address not available", "Map of", "Back", "Open location in Google Maps")]
    public async Task Detail_and_map_labels_follow_language_and_preserve_traveler_text(
        string culture, string type, string emptyAddress, string map, string back, string openMaps)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var previousServices = MauiProgram.Services;
        try
        {
            resources.SetCulture(culture);
            using var fixture = await ItineraryEditorFixture.CreateAsync();
            var disk = new OfflineCacheService();
            var links = new ReservationDocumentLinkStore(disk, fixture.Session);
            using var services = new ServiceCollection()
                .AddSingleton(new JournalStore(disk, fixture.Session, fixture.Api)).BuildServiceProvider();
            MauiProgram.Services = services;
            var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, disk,
                new(disk, fixture.Session, fixture.Api, links), links);
            var item = MobileSyncFixture.Item("Tren 新幹線", 9) with
            {
                City = "Tokyo", TransferDestinationCity = "Kyoto", EndsAt = new(11, 15),
                Address = "", ConfirmationCode = "QA", Owner = ItineraryItemOwner.Traveler,
                Notes = "Buscar el vagón 3", Latitude = null, Longitude = null,
                Type = ReservationType.Event, PlanningKind = ScheduleItemKind.ManualEvent
            };
            detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = item });
            await detail.RefreshJournalAsync();
            Assert.Equal(type, detail.ReservationTypeLabel);
            Assert.Equal(item.Title, detail.ScheduleItem!.Title);
            Assert.Equal(item.Notes, detail.NotesText);
            Assert.Equal(emptyAddress, detail.AddressText);
            Assert.False(detail.HasAddress);
            Assert.False(detail.CanOpenMaps);
            await detail.OpenMapsCommand.ExecuteAsync(null); // The test launcher throws on any call.
            Assert.Equal($"{map} {item.Title}", detail.MapDescription);
            Assert.Equal(back, resources["UxBack"]);
            Assert.Equal(openMaps, resources["UxOpenMaps"]);
            Assert.Equal(culture == "es" ? "Archivo" : "File", resources["UxFileActionLabel"]);
            Assert.Equal(culture == "es" ? "Vincular o cambiar documento" : "Link or change document", resources["UxLinkDocument"]);
            Assert.Equal(culture == "es" ? "Código: QA" : "Code: QA", detail.ReservationReferenceLabel);
            Assert.Contains("09:00 - 11:15", detail.ReservationTimeLabel);
            Assert.Equal(culture == "es" ? "Traslado de Tokyo a Kyoto" : "Transfer from Tokyo to Kyoto", detail.TransferLabel);

            detail.ScheduleItem = item with { Address = "東京駅", TransferDestinationCity = null,
                TimePrecision = ItineraryTimePrecision.PeriodOnly, PeriodKey = "morning" };
            Assert.Equal("東京駅", detail.AddressText);
            Assert.True(detail.HasAddress);
            Assert.True(detail.CanOpenMaps);
            Assert.False(detail.HasTransfer);
            Assert.Empty(detail.TransferLabel);
            Assert.EndsWith(culture == "es" ? "Mañana" : "Morning", detail.ReservationTimeLabel);
            detail.ScheduleItem = item with { Latitude = 35, Longitude = 139 };
            Assert.True(detail.HasCoordinates);
            Assert.True(detail.CanOpenMaps);
            Assert.Equal(emptyAddress, detail.AddressText);
            detail.ScheduleItem = item with { Latitude = 0, Longitude = 0 };
            Assert.False(detail.CanOpenMaps);
            detail.ScheduleItem = null;
            Assert.False(detail.CanOpenMaps);
            Assert.Empty(detail.NotesText);
            Assert.Empty(detail.MapDescription);
        }
        finally
        {
            MauiProgram.Services = previousServices;
            resources.SetCulture(previous);
        }
    }
}
