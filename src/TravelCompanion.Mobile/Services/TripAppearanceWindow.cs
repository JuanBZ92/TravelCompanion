using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal static class TripAppearanceWindow
{
    internal static void Attach(App app, Window window, IServiceProvider services)
    {
        var session = services.GetRequiredService<AuthSessionService>();
        var trips = services.GetRequiredService<BuilderTripStore>();
        var days = services.GetRequiredService<MobileTodayStore>();
        var cycle = new TripAppearanceCycle(TimeProvider.System, LoadBaseAsync);
        var timer = app.Dispatcher.CreateTimer();
        timer.IsRepeating = false;
        var active = false;
        timer.Tick += Refresh;
        window.Created += Start;
        window.Resumed += Start;
        window.Stopped += Stop;
        window.Destroying += Detach;
        session.StateChanged += Refresh;
        trips.SetupChanged += Refresh;
        days.DaySaved += DaySaved;
        TripAppearance.ModeChanged += Refresh;

        async Task<BuilderTripSetupSegmentDto?> LoadBaseAsync(DateOnly date)
        {
            if (!session.HasSession || !session.HasKnownValidAccess || session.CurrentTripId is null) return null;
            try
            {
                if (session.IsBuilder) return TripAppearance.DayBase(await trips.GetLocalSetupAsync(), date);
                var today = (await days.GetCachedAsync(date))?.Value;
                if (today is null || today.Date != date) return null;
                return new(today.City ?? string.Empty, date, date,
                    HotelLatitude: today.HotelBase?.Latitude, HotelLongitude: today.HotelBase?.Longitude);
            }
            catch (Exception error)
            {
                // A missing/unreadable snapshot must not prevent startup or a pending edit.
                ClientDiagnostics.Record("appearance_cache_unavailable", exception: error);
                return null;
            }
        }

        void DaySaved(object? sender, DateOnly date)
        {
            if (!session.IsBuilder && date == TripAppearance.Today(DateTimeOffset.UtcNow))
                Refresh(sender, EventArgs.Empty);
        }

        void Start(object? sender, EventArgs e)
        {
            active = true;
            Refresh(sender, e);
        }

        void Refresh(object? sender, EventArgs e)
        {
            // A one-shot MAUI timer stops after returning from Tick. Rearm on the next UI turn,
            // even if the whole trip is already in memory and the lookup completes synchronously.
            app.Dispatcher.Dispatch(() => _ = UpdateAsync());
        }

        async Task UpdateAsync()
        {
            if (!active) return;
            timer.Stop();
            var version = session.ContextVersion;
            if (await cycle.RefreshAsync() is not { } plan || version != session.ContextVersion) return;
            app.ApplyAppearance(plan);
            if (plan.NextChange is not { } next) return;
            if (session.KnownAccessExpiresAtUtc is { } expiry && expiry > DateTimeOffset.UtcNow && expiry < next)
                next = expiry;
            var interval = next - DateTimeOffset.UtcNow;
            timer.Interval = interval > TimeSpan.FromSeconds(1) ? interval : TimeSpan.FromSeconds(1);
            timer.Start();
        }

        void Stop(object? sender, EventArgs e)
        {
            active = false;
            cycle.Invalidate();
            timer.Stop();
        }

        void Detach(object? sender, EventArgs e)
        {
            Stop(sender, e);
            timer.Tick -= Refresh;
            window.Created -= Start;
            window.Resumed -= Start;
            window.Stopped -= Stop;
            window.Destroying -= Detach;
            session.StateChanged -= Refresh;
            trips.SetupChanged -= Refresh;
            days.DaySaved -= DaySaved;
            TripAppearance.ModeChanged -= Refresh;
        }
    }
}
