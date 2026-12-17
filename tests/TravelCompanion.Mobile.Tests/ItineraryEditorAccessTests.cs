using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ItineraryEditorAccessTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expiration_after_opening_blocks_creation_and_update(bool editing)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var editor = fixture.Editor;
        var date = new DateOnly(2027, 5, 13);
        if (editing)
            await editor.InitializeExistingAsync(MobileSyncFixture.Item("Train", 9) with
                { Date = date, TimeZoneId = "Asia/Tokyo", Owner = ItineraryItemOwner.Traveler });
        else
            await editor.InitializeManualAsync(date, "morning");
        editor.TitleText = "Train QA";
        var version = fixture.Session.ContextVersion;
        Assert.True(fixture.Session.CanEditItinerary);
        fixture.Session.ExpireIfCurrent(version);
        Assert.Equal(version, fixture.Session.ContextVersion);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Empty(fixture.Writes);
        Assert.Empty(Shell.Current.Navigations);
        Assert.False(fixture.Session.CanEditItinerary);
        Assert.False(new AuthSessionService().CanEditItinerary);
        Assert.Equal(LocalizationResourceManager.Instance["ItemEditingUnavailable"], editor.ErrorMessage);
        Assert.Equal("Train QA", editor.TitleText);
    }

    [Fact]
    public async Task Read_only_during_overlap_confirmation_blocks_the_second_submission()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        await fixture.Editor.InitializeManualAsync(new(2027, 5, 13), "morning");
        fixture.Editor.TitleText = "Train";
        var calls = 0;
        fixture.Api.SaveItinerary = (_, _) =>
        {
            calls++;
            return Task.FromResult<ItineraryItemMutationResponse?>(new(false, "", fixture.Setup.Revision, HasOverlap: true));
        };
        Shell.Current.Confirm = () =>
        {
            fixture.Session.ApplySyncState(new(new(true, true, true, false, false), DateTimeOffset.UtcNow.AddDays(1),
                fixture.Session.CurrentTripId, null, null, 1, 1, 1, 1, 1, AccessMode: SessionAccessMode.BuilderReadOnly));
            return Task.FromResult(true);
        };
        await fixture.Editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(1, calls);
        Assert.False(fixture.Session.CanEditItinerary);
        Assert.Equal(LocalizationResourceManager.Instance["ItemEditingUnavailable"], fixture.Editor.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
    }
}
