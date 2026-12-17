namespace TravelCompanion.Mobile.Pages;

// Keep the clock and resume hooks only while the surface is visible.
internal sealed class CatalogAccessWatch(ContentPage page, Action check)
{
    private IDispatcherTimer? timer;
    private Window? window;

    public void Start()
    {
        Stop();
        check();
        window = page.Window;
        if (window is not null) window.Resumed += OnTick;
        timer = page.Dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += OnTick;
        timer.Start();
    }

    public void Stop()
    {
        if (window is not null) window.Resumed -= OnTick;
        window = null;
        if (timer is null) return;
        timer.Stop();
        timer.Tick -= OnTick;
        timer = null;
    }

    private void OnTick(object? sender, EventArgs args) => check();
}
