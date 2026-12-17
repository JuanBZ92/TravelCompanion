using Microsoft.Extensions.Logging;

namespace TravelCompanion.Api.Tests;

internal sealed class CapturedLog<T> : ILogger<T>
{
    public List<string> Output { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        Capture(state);
        return null;
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Output.Add(formatter(state, exception));
        Capture(state);
        if (exception is not null) Output.Add(exception.ToString());
    }

    private void Capture<TState>(TState state)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> properties)
            Output.AddRange(properties.Select(p => $"{p.Key}={p.Value}"));
        else if (state is not null)
            Output.Add(state.ToString() ?? string.Empty);
    }
}
