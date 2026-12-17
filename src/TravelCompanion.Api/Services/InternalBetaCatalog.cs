namespace TravelCompanion.Api.Services;

// Synthetic v1 coordinates and identifiers. Keep the two Osaka zones entirely pass-only.
internal static class InternalBetaCatalog
{
    private sealed record District(string City, string Zone, decimal Lat, decimal Lng, string? Hotel);

    private static readonly District[] Districts =
    [
        new("Tokyo", "Marunouchi", 35.681200m, 139.767100m, "Sakura QA"),
        new("Tokyo", "Ueno", 35.713800m, 139.777200m, "Ueno QA"),
        new("Kyoto", "Kawaramachi", 35.003700m, 135.768800m, "Kamo QA"),
        new("Kyoto", "Gion", 35.003600m, 135.778600m, null),
        new("Osaka", "Namba", 34.668700m, 135.501300m, "Namba QA"),
        new("Osaka", "Umeda", 34.702000m, 135.496500m, null)
    ];

    public static PlaceSelection Create()
    {
        var items = new List<YukuCatalogItem>();
        foreach (var area in Districts)
        {
            var prefix = $"beta-v1-{area.City}-{area.Zone}".ToLowerInvariant();
            if (area.Hotel is not null)
                items.Add(new($"{prefix}-hotel", area.Hotel, area.City, "hotel", area.Lat, area.Lng,
                    ["hotel"], "Hotel", "Hotel", Zone: area.Zone));

            // Four rows of eight stops in each district. The same lookout exists in both Tokyo districts.
            for (var index = 0; index < 32; index++)
            {
                var food = index % 2 == 1;
                var number = (index + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                var name = area.City == "Tokyo" && index == 2 ? "Mirador QA"
                    : $"{area.Zone} {(food ? "Ramen" : "Galería")} QA {number}";
                items.Add(new($"{prefix}-{number}", name, area.City, food ? "restaurant" : "place",
                    area.Lat + (index / 8 + 1) * 0.0008m, area.Lng + (index % 8 - 3) * 0.0008m,
                    food ? ["food", "restaurant", "breakfast", "lunch", "dinner"] : ["culture", "museum"],
                    food ? "Ramen" : "Museo", food ? "Ramen" : "Museum",
                    Zone: area.Zone, Free: index == 0 && area.City != "Osaka"));
            }
        }
        return new(items, new HashSet<string>());
    }
}
