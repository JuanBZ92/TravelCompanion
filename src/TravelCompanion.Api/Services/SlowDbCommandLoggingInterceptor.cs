using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;

namespace TravelCompanion.Api.Services;

public sealed class SlowDbCommandLoggingInterceptor(
    ILogger<SlowDbCommandLoggingInterceptor> logger,
    IOptions<ObservabilityOptions> options) : DbCommandInterceptor
{
    private readonly int _slowDependencyThresholdMs = Math.Max(1, options.Value.SlowDependencyThresholdMs);

    public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
    {
        LogSlowDependency(command, eventData);
        return result;
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        LogSlowDependency(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        LogSlowDependency(command, eventData);
        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        object? result,
        CancellationToken cancellationToken = default)
    {
        LogSlowDependency(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        LogSlowDependency(command, eventData);
        return result;
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        LogSlowDependency(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData) =>
        LogFailedDependency(command, eventData);

    public override Task CommandFailedAsync(
        DbCommand command,
        CommandErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        LogFailedDependency(command, eventData);
        return Task.CompletedTask;
    }

    private void LogFailedDependency(DbCommand command, CommandErrorEventData eventData)
    {
        DatabaseOperation.Command(eventData.Duration);
        logger.LogError(
            "Database dependency failed after {ElapsedMs}ms. CommandType={CommandType}. ExceptionType={ExceptionType}.",
            eventData.Duration.TotalMilliseconds,
            command.CommandType,
            eventData.Exception.GetType().Name);
    }

    private void LogSlowDependency(DbCommand command, CommandExecutedEventData eventData)
    {
        DatabaseOperation.Command(eventData.Duration);
        var elapsedMs = eventData.Duration.TotalMilliseconds;
        if (elapsedMs < _slowDependencyThresholdMs)
        {
            return;
        }

        logger.LogWarning(
            "Slow database dependency detected: {ElapsedMs}ms (threshold {ThresholdMs}ms). CommandType={CommandType}.",
            elapsedMs,
            _slowDependencyThresholdMs,
            command.CommandType);
    }
}
