using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ScheduleItemDetailTests
{
    [Fact]
    public async Task Booking_directions_use_the_hotel_name_and_external_id_without_requiring_coordinates()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var disk = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(disk, fixture.Session);
        var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, disk,
            new(disk, fixture.Session, fixture.Api, links), links);
        var hotel = MobileSyncFixture.Item("QA Hotel", 15) with
        {
            Type = ReservationType.Lodging, LocationName = "QA Hotel", Address = "",
            Latitude = null, Longitude = null, ProviderPlaceId = "ChIJ_123"
        };
        var launched = new List<string>();
        var previous = GoogleMapsLauncher.DayDirections;
        GoogleMapsLauncher.DayDirections = uri => { launched.Add(uri.AbsoluteUri); return Task.FromResult(true); };
        try
        {
            detail.ScheduleItem = hotel;
            Assert.True(detail.CanOpenMaps);
            await detail.OpenMapsCommand.ExecuteAsync(null);
            detail.ScheduleItem = hotel with { ProviderPlaceId = null };
            Assert.True(detail.CanOpenMaps);
            await detail.OpenMapsCommand.ExecuteAsync(null);
            detail.ScheduleItem = hotel with { ProviderPlaceId = $"yuku:{Guid.NewGuid():N}", Address = "East" };
            await detail.OpenMapsCommand.ExecuteAsync(null);
            fixture.Bootstrap.ReadCached = _ => { fixture.Session.Clear(); return Task.FromResult<OfflineCacheResult<MobileBootstrapDto>?>(null); };
            await detail.OpenMapsCommand.ExecuteAsync(null);
            const string url = "https://www.google.com/maps/dir/?api=1&destination=QA%20Hotel";
            Assert.Equal([url + "&destination_place_id=ChIJ_123", url, url + "%2C%20East"], launched);
        }
        finally { GoogleMapsLauncher.DayDirections = previous; }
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
