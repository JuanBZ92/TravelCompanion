using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

[Collection("Schedule localization")]
public sealed class BetaTextPreviewTests
{
    [Theory]
    [InlineData("es", "Beta · Probar texto al 150 %", "Beta · Volver al tamaño del sistema")]
    [InlineData("en-US", "Beta · Preview text at 150%", "Beta · Use system text size")]
    public void Preview_and_restore_actions_are_localized(string culture, string preview, string restore)
    {
        var resources = LocalizationResourceManager.Instance;
        var original = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture(culture);
            Assert.Equal(preview, resources["BetaPreviewLargeText"]);
            Assert.Equal(restore, resources["BetaRestoreText"]);
        }
        finally { resources.SetCulture(original); }
    }
}
