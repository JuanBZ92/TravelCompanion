namespace TravelCompanion.Shared.Tests;

public sealed class BetaApiOriginTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("http://qa.example.test")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://localhost")]
    [InlineData("https://10.0.2.2")]
    [InlineData("https://qa.example.test:8080")]
    [InlineData("https://qa.example.test/prefix")]
    [InlineData("https://qa.example.test/?tag=info")]
    [InlineData("https://user@qa.example.test")]
    [InlineData("https://travelcompanion-api-57dw.onrender.com")]
    public void Remote_beta_rejects_an_unsafe_or_normal_app_endpoint(string? origin) =>
        Assert.Throws<InvalidOperationException>(() => BetaApiOrigin.Require(origin));

    [Fact]
    public void Remote_beta_uses_only_the_configured_origin()
    {
        const string origin = "https://qa.example.test/";
        Assert.Equal(origin, BetaApiOrigin.Require(origin).AbsoluteUri);
        Assert.Throws<InvalidOperationException>(() => BetaApiOrigin.Require(origin, "https://other.example.test/"));
    }
}
