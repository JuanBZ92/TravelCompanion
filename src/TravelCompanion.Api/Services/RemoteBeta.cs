using Npgsql;
using TravelCompanion.Shared;

namespace TravelCompanion.Api.Services;

// This profile never removes the InternalReview loopback restrictions.
internal static class RemoteBeta
{
    public const string EnvironmentName = "InternalBeta";

    public static Uri? Validate(IConfiguration config, string environment, bool migration, Func<string> connection)
    {
        if (!string.Equals(environment, EnvironmentName, StringComparison.OrdinalIgnoreCase))
        {
            if (config.GetSection("BetaTesting").Exists())
                throw new InvalidOperationException("BetaTesting settings require the InternalBeta environment.");
            return null;
        }

        if (config.GetValue<bool>("InternalTesting:Enabled") || config.GetValue<bool>("BuilderDemo:Enabled")
            || config.GetSection("InternalTesting:BetaPins").Exists()
            || migration != config.GetSection("BetaTesting:Pins").Exists())
            throw new InvalidOperationException("Use separate beta credentials only during explicit beta migrations.");

        var origin = BetaApiOrigin.Require(config["BetaTesting:ApiOrigin"]);
        var db = new NpgsqlConnectionStringBuilder(connection());
        var name = config["BetaTesting:DatabaseName"];
        if (string.IsNullOrWhiteSpace(name) || !name.StartsWith("tc_beta_", StringComparison.Ordinal)
            || db.Database != name || string.IsNullOrWhiteSpace(db.Host)
            || db.SslMode is not (SslMode.Require or SslMode.VerifyCA or SslMode.VerifyFull))
            throw new InvalidOperationException("Beta requires a dedicated tc_beta_ database and TLS.");
        if (string.IsNullOrWhiteSpace(config["FreePreview:MarkerObfuscationKey"]))
            throw new InvalidOperationException("Supply an independent marker protection key for the beta.");
        return origin;
    }

    public static bool Allows(HttpRequest request, Uri origin)
    {
        if (request.Path == "/health" || request.Path == "/health/ready") return true;
        return request.IsHttps && request.Host.Host.Equals(origin.Host, StringComparison.OrdinalIgnoreCase)
            && request.Host.Port is null or 443 && request.Path.StartsWithSegments("/api")
            && !request.Path.StartsWithSegments("/api/admin")
            && !request.Path.StartsWithSegments("/api/integrations")
            && !request.Path.StartsWithSegments("/api/notifications/devices");
    }
}
