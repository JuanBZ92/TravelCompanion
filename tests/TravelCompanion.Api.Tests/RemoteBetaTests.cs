using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class RemoteBetaTests
{
    private const string Origin = "https://beta.example.test";
    private const string Connection = "Host=postgres.example.test;Database=tc_beta_lab;SSL Mode=Require";

    internal static Dictionary<string, string?> Settings() => new()
    {
        ["BetaTesting:ApiOrigin"] = Origin,
        ["BetaTesting:DatabaseName"] = "tc_beta_lab",
        ["FreePreview:MarkerObfuscationKey"] = Guid.NewGuid().ToString("N"),
        ["DATABASE_URL"] = Connection,
        ["StorePurchases:NewPurchasesEnabled"] = "true",
        ["TransactionalEmail:Provider"] = "Resend",
        ["Smtp:Enabled"] = "true",
        ["OpenAI:Enabled"] = "true",
        ["GooglePlaces:Enabled"] = "true",
        ["GoogleRoutes:Enabled"] = "true",
        ["Database:ApplyMigrationsOnStartup"] = "true"
    };

    [Fact]
    public void Rejects_the_wrong_environment_database_and_mixed_profiles()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(Settings()).Build();
        Assert.Equal(Origin + "/", RemoteBeta.Validate(config, "InternalBeta", false, () => Connection)!.AbsoluteUri);
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "Production", false, () => Connection));
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "InternalBeta", false,
            () => "Host=postgres.example.test;Database=another;SSL Mode=Require"));
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "InternalBeta", false,
            () => "Host=postgres.example.test;Database=tc_beta_lab;SSL Mode=Disable"));
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "InternalBeta", true, () => Connection));
        config["InternalTesting:Enabled"] = "true";
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "InternalBeta", false, () => Connection));
        config["InternalTesting:Enabled"] = "false";
        config["BetaTesting:Pins:V7"] = "placeholder";
        Assert.Throws<InvalidOperationException>(() => RemoteBeta.Validate(config, "InternalBeta", false, () => Connection));
    }

    [Fact]
    public async Task Isolated_https_host_blocks_commerce_mail_wrong_origins_and_provider_configuration()
    {
        await using var host = new BetaFactory();
        using var client = host.CreateClient(new() { BaseAddress = new Uri(Origin), AllowAutoRedirect = false });
        var config = host.Services.GetRequiredService<IConfiguration>();
        Assert.True(config.GetValue<bool>("BetaTesting:Enabled"));
        foreach (var key in new[] { "StorePurchases:NewPurchasesEnabled", "Smtp:Enabled", "GooglePlaces:Enabled",
                     "GoogleRoutes:Enabled", "OpenAI:Enabled", "Database:ApplyMigrationsOnStartup" })
            Assert.False(config.GetValue<bool>(key), key);
        Assert.Equal("Disabled", config["TransactionalEmail:Provider"]);
        Assert.Equal(196, (await host.Services.GetRequiredService<IPlaceSource>().ReadAsync(default)).Items.Count);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        foreach (var path in new[] { "/api/mobile/purchases/verify", "/api/mobile/pass/redeem", "/api/mobile/pass/recover",
                     "/api/mobile/purchases/intents", "/api/mobile/purchases/restore",
                     "/api/integrations/yuku/v1/trips/publish", "/api/notifications/devices",
                     "/api/mobile/account/email/code", "/api/mobile/account/email/verify", "/api/providers/store-notifications/google",
                     "https://other.example.test/api/auth/pin-login", "http://beta.example.test/api/auth/pin-login" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync(path, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/admin/mobile-features")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/admin/mobile-features", null)).StatusCode);
    }

    private sealed class BetaFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(RemoteBeta.EnvironmentName);
            builder.ConfigureServices(services =>
            {
                // This host tests routing and configuration only. No background I/O.
                foreach (var worker in services.Where(service => service.ServiceType == typeof(IHostedService)
                             && service.ImplementationType?.Assembly == typeof(Program).Assembly).ToList())
                    services.Remove(worker);
            });
        }

        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(Settings()));
            return base.CreateHost(builder);
        }
    }
}
