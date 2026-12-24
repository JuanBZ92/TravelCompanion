using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class TripAppearanceTests : IDisposable
{
    private static readonly TimeSpan Japan = TimeSpan.FromHours(9);
    private static readonly DateOnly Transfer = new(2026, 6, 21);
    private readonly TripAppearanceMode previousMode = TripAppearance.Mode;

    public TripAppearanceTests() => TripAppearance.Mode = TripAppearanceMode.Automatic;
    public void Dispose() => TripAppearance.Mode = previousMode;

    // Independent daily tables, National Astronomical Observatory of Japan. Times in JST.
    // https://eco.mtk.nao.ac.jp/koyomi/dni/2026/s1306.html and s1312.html (Tokyo)
    // https://eco.mtk.nao.ac.jp/koyomi/dni/2026/s2806.html and s2812.html (Osaka)
    [Theory]
    [InlineData("Tokyo", 6, 4, 25, 19, 0)]
    [InlineData("Tokyo", 12, 6, 46, 16, 31)]
    [InlineData("Osaka", 6, 4, 45, 19, 14)]
    [InlineData("Osaka", 12, 7, 1, 16, 51)]
    public async Task Sunrise_and_sunset_are_within_three_minutes_of_the_almanac_and_switch_at_the_boundary(
        string city, int month, int riseHour, int riseMinute, int setHour, int setMinute)
    {
        var clock = new TestClock(new(2026, month, 21, 0, 0, 0, Japan));
        var midnight = clock.Instant;
        var cycle = new TripAppearanceCycle(clock, date =>
            Task.FromResult<BuilderTripSetupSegmentDto?>(new(city, date, date)));
        var before = (await cycle.RefreshAsync())!.Value;
        Assert.True(before.IsNight);
        var sunrise = before.NextChange!.Value;
        Assert.InRange(Math.Abs((sunrise - midnight.AddHours(riseHour).AddMinutes(riseMinute)).TotalMinutes), 0, 3);
        clock.Instant = sunrise.AddTicks(-1);
        Assert.Equal(before, await cycle.RefreshAsync());
        clock.Instant = sunrise;
        var day = (await cycle.RefreshAsync())!.Value;
        Assert.False(day.IsNight);
        var sunset = day.NextChange!.Value;
        Assert.InRange(Math.Abs((sunset - midnight.AddHours(setHour).AddMinutes(setMinute)).TotalMinutes), 0, 3);
        clock.Instant = sunset.AddTicks(-1);
        Assert.Equal(day, await cycle.RefreshAsync());
        clock.Instant = sunset;
        Assert.Equal(new TripAppearancePlan(true, midnight.AddDays(1)), await cycle.RefreshAsync());
    }

    [Fact]
    public async Task Midnight_selects_the_arriving_city_without_activities_even_on_a_foreign_clock()
    {
        var setup = Journey();
        var midnight = new DateTimeOffset(2026, 6, 21, 0, 0, 0, Japan);
        var clock = new TestClock(midnight.AddSeconds(-1).ToOffset(TimeSpan.FromHours(-7)));
        var cycle = new TripAppearanceCycle(clock, date => Task.FromResult(TripAppearance.DayBase(setup, date)));
        Assert.Equal(new TripAppearancePlan(true, midnight), await cycle.RefreshAsync());
        clock.Instant = clock.Instant.AddSeconds(1);
        Assert.Equal(Transfer, TripAppearance.Today(clock.Instant));
        Assert.Equal("Osaka", TripAppearance.DayBase(setup, Transfer)?.City);
        Assert.Equal("Tokyo", TripAppearance.DayBase(setup, Transfer.AddDays(-1))?.City);
        Assert.Null(TripAppearance.DayBase(setup, Transfer.AddDays(2)));
        Assert.Null(TripAppearance.DayBase(null, Transfer));
        clock.Instant = clock.Instant.AddHours(4).AddMinutes(35);
        Assert.True((await cycle.RefreshAsync())!.Value.IsNight);
        Assert.False(TripAppearance.Resolve(TripAppearanceMode.Automatic, clock.Instant, null).IsNight);
    }

    [Fact]
    public async Task Midnight_during_a_cache_read_rechecks_the_new_japanese_date()
    {
        var clock = new TestClock(new(2026, 6, 20, 23, 59, 59, Japan));
        var dates = new List<DateOnly>();
        var setup = Journey();
        var cycle = new TripAppearanceCycle(clock, date =>
        {
            dates.Add(date);
            clock.Instant = clock.Instant.AddSeconds(1);
            return Task.FromResult(TripAppearance.DayBase(setup, date));
        });
        var plan = await cycle.RefreshAsync();
        Assert.Equal([Transfer.AddDays(-1), Transfer], dates);
        Assert.Equal(TripAppearance.Resolve(TripAppearanceMode.Automatic, clock.Instant, setup.Segments[1]), plan);
    }

    [Fact]
    public void Unknown_city_uses_a_valid_hotel_and_invalid_or_out_of_trip_points_default_to_Tokyo()
    {
        var instant = new DateTimeOffset(2026, 6, 21, 4, 35, 0, Japan);
        var hotel = new BuilderTripSetupSegmentDto("Unknown", Transfer, Transfer,
            HotelLatitude: 34.69m, HotelLongitude: 135.5m);
        TripAppearancePlan Plan(BuilderTripSetupSegmentDto? segment) =>
            TripAppearance.Resolve(TripAppearanceMode.Automatic, instant, segment);
        Assert.True(Plan(hotel).IsNight);
        Assert.Equal(Plan(null), Plan(hotel with { HotelLatitude = 0 }));
        Assert.Equal(Plan(null), Plan(hotel with { HotelLongitude = null }));
        Assert.Equal(Plan(null), Plan(hotel with { StartsOn = Transfer.AddDays(1) }));
        Assert.Equal(Plan(null), Plan(hotel with { HotelLatitude = null, City = "Tokio" }));
    }

    [Fact]
    public async Task Late_cache_read_cannot_reapply_a_previous_trip_or_stopped_window()
    {
        var clock = new TestClock(new(2026, 6, 21, 4, 35, 0, Japan));
        var pending = new TaskCompletionSource<BuilderTripSetupSegmentDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var oldTrip = true;
        var cycle = new TripAppearanceCycle(clock, _ => oldTrip ? pending.Task : Task.FromResult<BuilderTripSetupSegmentDto?>(null));
        var delayed = cycle.RefreshAsync();
        oldTrip = false;
        Assert.False((await cycle.RefreshAsync())!.Value.IsNight);
        pending.SetResult(TripAppearance.DayBase(Journey(), Transfer));
        Assert.Null(await delayed);
        oldTrip = true;
        pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        delayed = cycle.RefreshAsync();
        cycle.Invalidate();
        pending.SetResult(TripAppearance.DayBase(Journey(), Transfer));
        Assert.Null(await delayed);
        clock.Instant = clock.Instant.AddHours(16);
        Assert.True((await cycle.RefreshAsync())!.Value.IsNight);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_cycle_keeps_manual_mode_and_switches_to_the_current_time_on_automatic(bool forceNight)
    {
        var clock = new TestClock(new(2026, 6, 21, forceNight ? 12 : 23, 0, 0, Japan));
        var changed = 0;
        void Observe(object? sender, EventArgs e) => changed++;
        TripAppearance.ModeChanged += Observe;
        try
        {
            TripAppearance.Mode = forceNight ? TripAppearanceMode.Night : TripAppearanceMode.Day;
            var reads = 0;
            var reopened = new TripAppearanceCycle(clock, _ =>
            {
                reads++;
                return Task.FromResult<BuilderTripSetupSegmentDto?>(null);
            });
            Assert.Equal(new TripAppearancePlan(forceNight, null), await reopened.RefreshAsync());
            Assert.Equal(0, reads);
            TripAppearance.Mode = TripAppearanceMode.Automatic;
            Assert.Equal(!forceNight, (await reopened.RefreshAsync())!.Value.IsNight);
            Assert.Equal(1, reads);
            Assert.Equal(2, changed);
        }
        finally { TripAppearance.ModeChanged -= Observe; }
    }

    [Fact]
    public async Task Cold_start_uses_only_the_current_trips_local_setup_and_ignores_expiry_or_a_late_session_change()
    {
        var setup = Journey();
        var session = new AuthSessionService();
        var cache = new OfflineCacheService();
        var api = new TravelCompanionApiClient { FetchBuilderSetup = () => throw new InvalidOperationException("Network access") };
        BuilderTripStore Store() => new(api, session, cache, new(), NullLogger<BuilderTripStore>.Instance);
        try
        {
            var user = new AuthSessionDto(Guid.NewGuid(), "theme@example.test", "Test", false, "local", setup.TripId,
                AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder);
            await session.SaveAsync(user);
            var writer = Store();
            var changes = 0;
            writer.SetupChanged += (_, _) => changes++;
            await writer.SaveAsync(setup);
            Assert.Equal(1, changes);
            var tripId = setup.TripId!.Value;
            Assert.Equal(setup, writer.MatchingSetup(tripId, setup.Revision));
            Assert.Null(writer.MatchingSetup(Guid.NewGuid(), setup.Revision));
            Assert.Null(writer.MatchingSetup(tripId, setup.Revision + 1));
            Assert.Equal(setup, await Store().GetLocalSetupAsync());
            var reader = Store();
            cache.BeforeRead = () => session.SaveAsync(user with { TripId = Guid.NewGuid() });
            Assert.Null(await reader.GetLocalSetupAsync());
            cache.BeforeRead = null;
            Assert.Null(writer.MatchingSetup(tripId, setup.Revision));
            Assert.Null(await reader.GetLocalSetupAsync());
            await session.SaveAsync(user);
            session.ExpireIfCurrent(session.ContextVersion);
            Assert.Null(await reader.GetLocalSetupAsync());
        }
        finally { session.Clear(); }
    }

    private static BuilderTripSetupDto Journey() => new(true, Guid.NewGuid(), 1, Transfer.AddDays(-1),
        Transfer.AddDays(1), "japon", "Asia/Tokyo",
        [new("Tokyo", Transfer.AddDays(-1), Transfer), new("Osaka", Transfer, Transfer.AddDays(1))]);

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Instant { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Instant.ToUniversalTime();
    }
}
