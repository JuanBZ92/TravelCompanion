namespace TravelCompanion.Shared;

/// <summary>One dedicated HTTPS origin for the Android beta and its API.</summary>
public static class BetaApiOrigin
{
    public static Uri Require(string? configured, string? runtimeOverride = null)
    {
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort
            || uri.HostNameType != UriHostNameType.Dns || uri.IsLoopback || uri.UserInfo.Length != 0
            || !uri.Host.Contains('.') || uri.Host.EndsWith('.')
            || uri.Host.Equals("travelcompanion-api-57dw.onrender.com", StringComparison.OrdinalIgnoreCase)
            || !(string.Equals(configured, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
                || string.Equals(configured, uri.GetLeftPart(UriPartial.Authority) + "/", StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(runtimeOverride)
                && !string.Equals(runtimeOverride, configured, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The beta requires a dedicated, fixed HTTPS API origin.");

        return uri;
    }
}
