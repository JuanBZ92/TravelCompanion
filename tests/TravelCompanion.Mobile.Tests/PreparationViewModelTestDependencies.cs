namespace TravelCompanion.Mobile.Services;

public sealed class ProductAnalyticsTracker
{
    public Func<Task> Track { get; set; } = () => Task.CompletedTask;
    public Action<string>? Tracked { get; set; }
    public Task TrackAsync(string name, string source, Guid? tripId = null, CancellationToken cancellationToken = default)
    {
        Tracked?.Invoke(name);
        return Track();
    }
    public Task TrackAsync(string name, string source, string paywallVariant, Guid? tripId, CancellationToken cancellationToken = default) => Track();
}

public static class ClientDiagnostics
{
    public static void Record(string name, object? details = null, Exception? exception = null) { }
}
