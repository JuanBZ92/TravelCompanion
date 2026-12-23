using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

public class SuggestionScrollOffsetTests
{
    [Theory]
    [InlineData(690, 24, 840, 310, 506)]
    [InlineData(420, 24, 840, 310, 420)]
    [InlineData(690, 24, 840, 0, 690)]
    public void Android_keyboard_only_reduces_the_part_actually_covered(double viewport, double top,
        double windowHeight, double keyboard, double expected)
    {
        var visible = SuggestionScrollOffset.VisibleHeight(viewport, top, windowHeight, keyboard);
        Assert.Equal(expected, visible);
        var target = SuggestionScrollOffset.Calculate(0, visible, 465, 48);
        Assert.True(465 + 48 + 160 - target <= visible);
    }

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
