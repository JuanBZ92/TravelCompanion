using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

public class SuggestionScrollOffsetTests
{
    [Theory]
    [InlineData(0, 400, 80, 48, 0)]
    [InlineData(0, 400, 330, 48, 150)]
    [InlineData(150, 400, 330, 48, 150)]
    [InlineData(200, 400, 80, 48, 68)]
    [InlineData(0, 120, 100, 48, 88)]
    [InlineData(0, 120, 100, 140, 88)]
    public void RevealsSuggestionsWhileKeepingInputVisible(double current, double viewport,
        double top, double height, double expected)
        => Assert.Equal(expected, SuggestionScrollOffset.Calculate(current, viewport, top, height));

    [Theory]
    [InlineData(400, 150, 430, 120)]
    [InlineData(400, 150, 550, 0)]
    [InlineData(400, 150, 800, 0)]
    [InlineData(120, 88, 180, 28)]
    public void AddsOnlyTheBottomSpaceNeededToReachTarget(double viewport, double target,
        double contentHeight, double expected)
        => Assert.Equal(expected, SuggestionScrollOffset.RequiredBottomSpace(viewport, target, contentHeight));
}
