using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Tests;

public sealed partial class FreeBuilderTrialTests
{
    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PassActivation_server_flag_allows_only_admin_issued_simulations_in_isolated_profiles()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using (var db = database.Open())
        {
            db.Destinations.Add(new Destination
            {
                Id = Guid.NewGuid(), Name = "Japan", Country = "Japan", Slug = "japon",
                HeroImageUrl = "", ShortDescription = "Synthetic"
            });
            await db.SaveChangesAsync();
        }
        await using var issuer = new AdminPageFactory(database.ConnectionString);
        using var admin = issuer.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        foreach (var profile in new[] { "InternalReview", "InternalBeta" })
        {
            var origin = new Uri(profile == "InternalBeta" ? "https://beta.example.test" : "https://localhost");
            await using var disabled = new SimulationFactory(database.ConnectionString, profile, false);
            using var unavailable = disabled.CreateClient(new() { BaseAddress = origin, AllowAutoRedirect = false });
            Assert.Equal(HttpStatusCode.NotFound, (await unavailable.PostAsync(RedeemPath, null)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await unavailable.PostAsync(RecoverPath, null)).StatusCode);

            const string page = "/admin/builder-access";
            using var createForm = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = AdminPageFactory.Token(await admin.GetStringAsync(page)),
                ["Input.CustomerName"] = "Synthetic simulation"
            });
            using var created = await admin.PostAsync(page + "?handler=Create", createForm);
            Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
            var pin = Regex.Match(await admin.GetStringAsync(page), @"PIN: (\d{6})").Groups[1].Value;
            Assert.True(pin.Length == 6);

            await using var enabled = new SimulationFactory(database.ConnectionString, profile, true, pin);
            using var client = enabled.CreateClient(new() { BaseAddress = origin, AllowAutoRedirect = false });
            var config = enabled.Services.GetRequiredService<IConfiguration>();
            Assert.False(config.GetValue<bool>("StorePurchases:NewPurchasesEnabled"));
            Assert.False(config.GetValue<bool>("Smtp:Enabled"));
            Assert.Equal("Disabled", config["TransactionalEmail:Provider"]);
            if (profile == "InternalBeta")
                Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(page)).StatusCode);
            var free = await LoginAsync(client, profile);
            client.DefaultRequestHeaders.Authorization = new("Bearer", free.Token);
            var attempt = new RedeemTravelPassRequest(pin, Guid.NewGuid(), null, free.UserId);
            await ActivateAsync(client, RedeemPath, attempt);
            await ActivateAsync(client, RecoverPath, attempt);
            foreach (var path in new[] { "/api/mobile/purchases/intents", "/api/mobile/purchases/verify",
                "/api/mobile/purchases/restore", "/api/mobile/account/email/code", "/api/mobile/account/email/verify",
                "/api/providers/store-notifications/google" })
                Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path, null)).StatusCode);
            Assert.False(enabled.Logs.Exposed);
        }
    }

    private sealed class SimulationFactory(string connection, string profile, bool enabled, string? pin = null)
        : AdminPageFactory(connection)
    {
        public PinLogCheck Logs { get; } = new(pin);
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseEnvironment(profile);
            builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            var config = profile == "InternalBeta" ? RemoteBetaTests.Settings()
                : new Dictionary<string, string?> { ["InternalTesting:Enabled"] = "true" };
            if (enabled) config["InternalTesting:EnableSimulatedPassRedemption"] = "true";
            builder.ConfigureHostConfiguration(host => host.AddInMemoryCollection(config));
            return base.CreateHost(builder);
        }
    }

    // Keep only the result of the check. Never print or retain a log containing the code.
    private sealed class PinLogCheck(string? pin) : ILoggerProvider, ILogger
    {
        public bool Exposed { get; private set; }
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (pin is not null && Regex.IsMatch(formatter(state, exception), $@"(?<!\d){pin}(?!\d)"))
                Exposed = true;
        }
        public void Dispose() { }
    }
}
