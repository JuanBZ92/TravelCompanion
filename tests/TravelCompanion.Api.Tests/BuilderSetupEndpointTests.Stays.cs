using System.Net.Http.Json;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class BuilderSetupEndpointTests
{
    [Fact]
    public async Task Builder_stays_group_nights_and_support_repeat_visits_edits_and_replay()
    {
        await using var factory = new BuilderApiFactory();
        await factory.SeedBuilderAsync();
        using var client = factory.CreateClient();
        await LoginPaidAsync(client);
        const string url = "/api/mobile/builder/setup";
        async Task<BuilderTripSetupDto> Save(SaveBuilderTripSetupRequest request)
        {
            using var response = await client.PutAsJsonAsync(url, request, JourneyJson);
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<BuilderTripSetupDto>(JourneyJson))!;
        }

        var tokyo = new BuilderTripSetupSegmentDto("Tokyo", Arrival, Arrival.AddDays(1), "Sakura", "Base A", 35, 139, "A")
            { HotelCheckIn = new(16, 15) };
        var request = JapanTrip() with
        {
            OperationId = Guid.NewGuid(),
            Segments = [tokyo,
                tokyo with { StartsOn = Arrival.AddDays(2), EndsOn = Transfer, HotelCheckIn = null },
                new("Kyoto", Transfer, Transfer.AddDays(2), "Kamo"),
                tokyo with { StartsOn = Transfer.AddDays(2), EndsOn = Departure, HotelCheckIn = null },
                new("Osaka", Departure, Departure, "Airport base")]
        };
        var created = await Save(request);
        var replay = await Save(request);
        Assert.Equal(created.Schedule!.Items.Select(x => x.Id), replay.Schedule!.Items.Select(x => x.Id));
        var stays = replay.Schedule.Items;
        Assert.Equal(3, stays.Count);
        Assert.All(stays, stay =>
        {
            Assert.True(stay.IsConfirmedReservation && stay.IsProtected);
            Assert.Equal(ReservationType.Lodging, stay.Type);
            Assert.False(stay.CanEditPersonalEvent);
        });
        Assert.Equal((Arrival, Transfer, new TimeOnly(16, 15)), (stays[0].Date, stays[0].EndsOn!.Value, stays[0].StartsAt));
        Assert.Equal("A", stays[0].ProviderPlaceId);
        Assert.True(stays[0].HasExactTime);
        Assert.Equal((Transfer, Transfer.AddDays(2)), (stays[1].Date, stays[1].EndsOn!.Value));
        Assert.Equal((Transfer.AddDays(2), Departure), (stays[2].Date, stays[2].EndsOn!.Value));
        Assert.False(stays[1].HasExactTime || stays[2].HasExactTime);
        var changed = await Save(request with
        {
            ExpectedRevision = replay.Revision, OperationId = Guid.NewGuid(),
            DepartureDate = Transfer,
            Segments = [tokyo with { EndsOn = Transfer, HotelCheckIn = null }]
        });
        var remaining = Assert.Single(changed.Schedule!.Items);
        Assert.Equal(stays[0].Id, remaining.Id);
        Assert.False(remaining.HasExactTime);
        var none = await Save(request with
        {
            ExpectedRevision = changed.Revision, OperationId = Guid.NewGuid(),
            Segments = [new("Tokyo", Arrival, Departure)]
        });
        Assert.Empty(none.Schedule!.Items);
    }
}
