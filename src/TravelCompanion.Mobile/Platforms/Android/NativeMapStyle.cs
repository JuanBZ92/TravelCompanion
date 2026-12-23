namespace TravelCompanion.Mobile.Platforms.Android;

internal static class NativeMapStyle
{
    // The local Maps SDK style format applies broad rules before more specific ones.
    public static string Create(Func<string, string> color) => $$"""
        [
          {"elementType":"geometry","stylers":[{"color":"{{color("RevMapBase")}}"}]},
          {"elementType":"labels.text.fill","stylers":[{"color":"{{color("RevInk")}}"}]},
          {"elementType":"labels.text.stroke","stylers":[{"color":"{{color("RevMapBase")}}"}]},
          {"featureType":"poi.park","elementType":"geometry","stylers":[{"color":"{{color("RevMapGreen")}}"}]},
          {"featureType":"road","elementType":"geometry.fill","stylers":[{"color":"{{color("RevMapStreet")}}"}]},
          {"featureType":"road.arterial","elementType":"geometry.fill","stylers":[{"color":"{{color("RevMapAvenue")}}"}]},
          {"featureType":"road.highway","elementType":"geometry.fill","stylers":[{"color":"{{color("RevMapPrimary")}}"}]},
          {"featureType":"transit.line","elementType":"geometry","stylers":[{"color":"{{color("RevMapRail")}}"}]},
          {"featureType":"water","elementType":"geometry","stylers":[{"color":"{{color("RevMapWater")}}"}]},
          {"featureType":"water","elementType":"labels.text.fill","stylers":[{"color":"{{color("RevMapRiverText")}}"}]}
        ]
        """;
}
