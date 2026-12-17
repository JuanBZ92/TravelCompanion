using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Middleware;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Notifications.Worker.Services;
using OptionsFactory = Microsoft.Extensions.Options.Options;

namespace TravelCompanion.Api.Tests;

public sealed class LogPrivacyTests
{
    [Fact]
    public async Task Model_failure_keeps_diagnostic_without_prompt_body_or_nested_error()
    {
        var log = new CapturedLog<OpenAiTravelModelClient>();
        var client = new OpenAiTravelModelClient(OptionsFactory.Create(new OpenAiTravelOptions
            { Enabled = true, ApiKey = "marker-synthetic" }), new FailingTemplate(), log);
        var request = new TravelAiModelRequest("marker-id", "Plan", "marker-body", "es",
            new TravelPreferenceProfile(), new("Tokyo", new DateOnly(2026, 1, 1), null, null, null, null), [], [], [], "v1");

        Assert.Null(await client.CreateStructuredResponseAsync(request, default));
        Assert.Contains("ExceptionType=InvalidOperationException", log.Output);
        Assert.DoesNotContain(log.Output, line => line.Contains("marker"));
    }

    private sealed class FailingTemplate : ITravelPromptTemplateProvider
    {
        public TravelPromptTemplate GetTemplate(string? promptVersion, string? locale) =>
            throw new InvalidOperationException("marker-body", new IOException("marker-secret"));
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task Postgres_logs_keep_diagnostics_without_command_text_or_error_detail()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        using var provider = new PrivacyLogProvider();
        await using var factory = new AdminPageFactory();
        await using var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureLogging(logging => logging.AddProvider(provider)));
        var loggers = app.Services.GetRequiredService<ILoggerFactory>();
        var log = loggers.CreateLogger<SlowDbCommandLoggingInterceptor>();
        using var scope = log.BeginScope(new Dictionary<string, object?> { ["TraceId"] = "trace-local" });
        var interceptor = new SlowDbCommandLoggingInterceptor(log,
            OptionsFactory.Create(new ObservabilityOptions { SlowDependencyThresholdMs = 1 }));
        await using var db = new TravelCompanionDbContext(new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseNpgsql(database.ConnectionString).UseLoggerFactory(loggers).AddInterceptors(interceptor).Options);

        await db.Database.ExecuteSqlRawAsync("SELECT pg_sleep(0.03) /* marker-slow */");
        var value = "marker-parameter";
        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"SELECT CAST({value} AS integer) /* marker-query */"));
        Assert.Contains("marker-parameter", error.MessageText);
        var lines = provider.Log.Output;
        Assert.Contains("TraceId=trace-local", lines);
        Assert.Contains(lines, line => line.Contains("Slow database dependency"));
        Assert.Contains(lines, line => line.Contains("Database dependency failed"));
        Assert.DoesNotContain(lines, line => line.Contains("marker"));
        Assert.Contains("ExceptionType=PostgresException", lines);
    }

    private sealed class PrivacyLogProvider : ILoggerProvider
    {
        public CapturedLog<PrivacyLogProvider> Log { get; } = new();
        public ILogger CreateLogger(string categoryName) => Log;
        public void Dispose() { }
    }

    [Fact]
    public async Task Simulated_invitation_keeps_only_delivery_status()
    {
        var log = new CapturedLog<LoggingUserInvitationSender>();
        var user = new AppUser { Email = "marker@example.invalid", DisplayName = "marker" };
        await new LoggingUserInvitationSender(log).SendTemporaryPasswordAsync(user, "marker");
        Assert.Contains(log.Output, line => line.Contains("not configured"));
        Assert.DoesNotContain(log.Output, line => line.Contains("marker"));
    }

    [Fact]
    public async Task Disabled_email_outside_development_and_testing_never_logs_the_code()
    {
        await using var factory = new AdminPageFactory();
        var environment = factory.Services.GetRequiredService<IWebHostEnvironment>();
        environment.EnvironmentName = "Production";
        var log = new CapturedLog<SmtpTransactionalEmailSender>();
        var sender = new SmtpTransactionalEmailSender(OptionsFactory.Create(new SmtpOptions { Enabled = false }), environment, log);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.SendVerificationCodeAsync("marker@example.invalid", "marker", "es", default));
        Assert.Empty(log.Output);
    }

    [Fact]
    public async Task Dry_run_keeps_kind_and_count_without_recipient_or_reservation()
    {
        var log = new CapturedLog<LoggingNotificationSender>();
        var notification = new NotificationOutboxItem
        {
            Id = Guid.NewGuid(), UserId = Guid.NewGuid(), Kind = "schedule", Title = "marker",
            Body = "marker", DeepLink = "app://marker", DeduplicationKey = "marker"
        };
        var device = new NotificationDeviceRegistration { Platform = "android", InstallationId = "marker", PushToken = "marker" };
        await new LoggingNotificationSender(log).SendAsync(notification, [device], default);
        Assert.Contains("Kind=schedule", log.Output);
        Assert.Contains("DeviceCount=1", log.Output);
        Assert.DoesNotContain(log.Output, line => line.Contains("marker") || line.Contains(notification.UserId.ToString()));
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(400, true)]
    [InlineData(500, false)]
    [InlineData(0, true)]
    public async Task Request_traces_use_templates_and_keep_opaque_correlation(int status, bool matched)
    {
        var context = new DefaultHttpContext { TraceIdentifier = "trace-local" };
        context.Request.Path = "/trips/marker";
        context.Request.Method = "GET";
        context.Request.Headers["X-Correlation-ID"] = "marker";
        if (matched)
            context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask,
                RoutePatternFactory.Parse("/trips/{id}"), 0, EndpointMetadataCollection.Empty, "Trip"));

        var log = new CapturedLog<RequestObservabilityMiddleware>();
        var middleware = new RequestObservabilityMiddleware(ctx =>
        {
            if (status == 0) throw new InvalidOperationException("marker");
            ctx.Response.StatusCode = status;
            return Task.CompletedTask;
        }, OptionsFactory.Create(new ObservabilityOptions { SlowRequestThresholdMs = 0 }), log);
        if (status == 0)
            await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));
        else
            await middleware.InvokeAsync(context);

        Assert.Equal("marker", context.Response.Headers["X-Correlation-ID"].ToString());
        Assert.Contains("CorrelationId=trace-local", log.Output);
        Assert.Contains(matched ? "Path=/trips/{id}" : "Path=unmatched", log.Output);
        Assert.DoesNotContain(log.Output, line => line.Contains("marker"));
    }
}
