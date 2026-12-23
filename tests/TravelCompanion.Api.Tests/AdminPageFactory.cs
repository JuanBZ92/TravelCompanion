using System.Net;
using System.Text.RegularExpressions;
using Microsoft.ApplicationInsights.Extensibility;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Options;

namespace TravelCompanion.Api.Tests;

internal class AdminPageFactory(string? postgres = null) : WebApplicationFactory<Program>
{
    private const string Username = "test";
    private const string Password = "test-only";
    private readonly string database = $"admin-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<TravelCompanionDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<TravelCompanionDbContext>>();
            services.AddDbContext<TravelCompanionDbContext>(options =>
            {
                if (postgres is null) options.UseInMemoryDatabase(database);
                else options.UseNpgsql(postgres);
            });
            services.PostConfigure<TelemetryConfiguration>(options => options.DisableTelemetry = true);
            services.PostConfigure<AdminAuthOptions>(options =>
            {
                options.Username = Username;
                options.Password = Password;
            });
            services.RemoveAll<IHostedService>();
        });
    }

    public HttpClient CreateBrowser() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false
    });

    public static async Task LoginAsync(HttpClient client)
    {
        var login = await client.GetStringAsync("/login");
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Input.Username"] = Username,
            ["Input.Password"] = Password,
            ["__RequestVerificationToken"] = Token(login)
        });
        using var response = await client.PostAsync("/login", form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    public static string Token(string html) => InputValue(html, "__RequestVerificationToken");

    public static string InputValue(string html, string name)
    {
        var match = Regex.Match(html, $"""name="{Regex.Escape(name)}"[^>]*value="([^"]+)""");
        Assert.True(match.Success, $"Expected a non-empty {name} field.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}
