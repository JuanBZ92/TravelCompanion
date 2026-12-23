using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

public sealed partial class BuilderSetupViewModelTests
{
    private static RecommendationDto Place() => new(Guid.NewGuid(), Guid.NewGuid(), "Museum", "culture",
        "Kyoto", "Note", [], "low", 35, 135, 45, null, null, ContentAccessLevel.Free, [], null);

    private static BuilderTripSetupDto Blank(bool free) => EmptySetup() with
    {
        TrialAccess = free ? new(true, TrialAccessState.NotStarted, null, null, 3, 0, "USD", null)
            { FreePolicy = FreeAccessPolicy.PersistentFree } : null
    };

    private static BuilderTripSetupDto Saved(BuilderTripSetupDto draft, Guid trip, SaveBuilderTripSetupRequest request) =>
        draft with
        {
            IsConfigured = true, TripId = trip, Revision = request.ExpectedRevision + 1,
            ArrivalDate = request.ArrivalDate, DepartureDate = request.DepartureDate, Segments = request.Segments,
            TrialAccess = draft.TrialAccess is { } trial ? trial with { State = TrialAccessState.Editing } : null
        };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Add_without_a_trip_opens_a_scoped_setup_and_returns_to_the_freshly_authorized_place(bool free)
    {
        var setup = Blank(free);
        using var f = await Fixture.CreateAsync(setup);
        var place = Place();
        var pending = new PendingItineraryActionStore();
        var map = new MapViewModel(f.Session, f.Bootstrap, pending, f.Api, NullLogger<MapViewModel>.Instance);
        f.Bootstrap.Value = new(DateTimeOffset.UtcNow, new(place.DestinationId, "Japan", "japon", "Japan", "", ""),
            new(f.Session.CurrentUserId!.Value, "", "", [], [], [], []), [place], [], null);
        var opens = 0;
        BuilderSetupNavigation.OnOpenForPlace = (selected, day, time) =>
        {
            opens++;
            Assert.True(f.ViewModel.PrepareReturn(selected, day, time));
            return Task.CompletedTask;
        };
        try { await map.AddToItineraryCommand.ExecuteAsync(place); }
        finally { BuilderSetupNavigation.OnOpenForPlace = null; }
        Assert.Equal(1, opens);
        Assert.False(pending.HasPendingItem);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Saved(setup, trip, request));
        var current = place with { Title = "Current name", PhotoVersion = Guid.NewGuid() };
        f.Api.PlaceDetail = (id, _) =>
        {
            Assert.Equal(place.Id, id);
            Assert.Equal(trip, f.Session.CurrentTripId);
            return Task.FromResult(ApiCallResult<RecommendationDto>.Success(current));
        };
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal(free, f.Session.IsFreeMapPreview);
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.Equal(["//main/schedule", nameof(ItineraryItemEditorPage)], Shell.Current.Navigations.Select(n => n.Route));
        var query = Shell.Current.Navigations.Last().Parameters;
        Assert.Equal(current with { PhotoVersion = null }, query["Recommendation"]);
        Assert.Equal(Start, query["Date"]);
        Assert.Equal(true, query["PlaceSheet"]);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(2, Shell.Current.Navigations.Count);
    }

    [Fact]
    public async Task Cancel_from_a_detail_pops_only_the_modal_and_does_not_navigate_or_save()
    {
        using var f = await Fixture.CreateAsync(Blank(true));
        Assert.True(f.ViewModel.PrepareReturn(Place()));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var closes = 0;
        BuilderSetupNavigation.OnClose = () => { closes++; return Task.CompletedTask; };
        await f.ViewModel.CancelCommand.ExecuteAsync(null);
        await f.ViewModel.CancelCommand.ExecuteAsync(null);
        Assert.Equal(1, closes);
        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Null(f.Session.CurrentTripId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_same_save_reuses_its_operation_but_an_edit_changes_it(bool change)
    {
        var setup = Blank(true);
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var segment = f.ViewModel.Segments.Single();
        segment.City = "Kyoto";
        segment.HotelName = "Original";
        f.Api.SaveBuilderSetup = _ => throw new HttpRequestException("Response lost");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.True(f.ViewModel.HasError);
        Assert.Equal("Original", segment.HotelName);
        if (change) segment.HotelName = "Edited";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Saved(setup, trip, request));
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal(2, f.Api.BuilderSaveRequests.Count);
        var first = f.Api.BuilderSaveRequests[0].OperationId;
        Assert.True(first.HasValue && first.Value != Guid.Empty);
        Assert.Equal(change, first != f.Api.BuilderSaveRequests[1].OperationId);
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.Single(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_after_trip_creation_rechecks_only_the_place_and_preserves_a_valid_time_hint(bool validDate)
    {
        var setup = Blank(true);
        using var f = await Fixture.CreateAsync(setup);
        var place = Place();
        var date = Start.AddDays(validDate ? 3 : 20);
        var time = new TimeOnly(11, 45);
        Assert.True(f.ViewModel.PrepareReturn(place, date, time));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Saved(setup, trip, request));
        f.Api.PlaceDetail = (_, _) => Task.FromResult(ApiCallResult<RecommendationDto>.TransientFailure());
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.CanChangeTrip);
        Assert.Equal(LocalizationResourceManager.Instance["RevSetupRetryPlace"], f.ViewModel.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
        f.Api.PlaceDetail = (_, _) => Task.FromResult(ApiCallResult<RecommendationDto>.Success(place));
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(trip, f.Session.CurrentTripId);
        var query = Shell.Current.Navigations.Last().Parameters;
        Assert.Equal(validDate ? date : Start, query["Date"]);
        Assert.Equal(validDate, query.ContainsKey("SuggestedStartTime"));
        if (validDate) Assert.Equal(time, query["SuggestedStartTime"]);
    }

    [Theory]
    [InlineData("forbidden")]
    [InlineData("withdrawn")]
    [InlineData("private")]
    [InlineData("other-place")]
    [InlineData("other-city")]
    [InlineData("expired")]
    public async Task Denied_return_preserves_the_saved_trip_without_opening_a_private_place(string reason)
    {
        var setup = Blank(true);
        using var f = await Fixture.CreateAsync(setup);
        var place = Place();
        var locked = place with { PackageIds = [Guid.NewGuid()] };
        Assert.False(f.ViewModel.PrepareReturn(locked));
        Assert.False(f.ViewModel.PrepareReturn(place with { Id = Guid.Empty, ProviderPlaceId = "external" }));
        Assert.True(f.ViewModel.PrepareReturn(place));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(Saved(setup, trip, request));
        f.Api.PlaceDetail = (_, _) => Task.FromResult(reason switch
        {
            "forbidden" => ApiCallResult<RecommendationDto>.FromStatusCode(HttpStatusCode.Forbidden),
            "withdrawn" => ApiCallResult<RecommendationDto>.FromStatusCode(HttpStatusCode.NotFound),
            "other-place" => ApiCallResult<RecommendationDto>.Success(place with { Id = Guid.NewGuid() }),
            "other-city" => ApiCallResult<RecommendationDto>.Success(place with { DestinationId = Guid.NewGuid() }),
            "expired" => ApiCallResult<RecommendationDto>.FromStatusCode(HttpStatusCode.Unauthorized),
            _ => ApiCallResult<RecommendationDto>.Success(locked)
        });
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.True(f.ViewModel.HasError);
        Assert.Empty(Shell.Current.Navigations);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.DoesNotContain(Shell.Current.Navigations, n => n.Route == nameof(ItineraryItemEditorPage));
        Assert.Equal(reason != "expired", f.Session.HasKnownValidAccess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Late_setup_or_place_response_cannot_override_the_new_session(bool afterSave)
    {
        var setup = Blank(true);
        using var f = await Fixture.CreateAsync(setup);
        var place = Place();
        Assert.True(f.ViewModel.PrepareReturn(place));
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Kyoto";
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.SaveBuilderSetup = async request =>
        {
            if (!afterSave) await pending.Task;
            return Saved(setup, Guid.NewGuid(), request);
        };
        f.Api.PlaceDetail = async (_, _) => { await pending.Task; return ApiCallResult<RecommendationDto>.Success(place); };
        var save = f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.ViewModel.CancelCommand.ExecuteAsync(null);
        var trip = Guid.NewGuid();
        await f.Session.SaveAsync(new(Guid.NewGuid(), "another@example.invalid", "Other", false, "other", trip));
        pending.SetResult();
        await save.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Single(f.Api.BuilderSaveRequests);
    }
}
