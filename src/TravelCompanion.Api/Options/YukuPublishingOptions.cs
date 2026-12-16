namespace TravelCompanion.Api.Options;

public sealed class YukuPublishingOptions
{
    public const string SectionName = "YukuPublishing";
    public string SigningKey { get; set; } = "";
    public string CatalogSigningKey { get; set; } = "";
}
