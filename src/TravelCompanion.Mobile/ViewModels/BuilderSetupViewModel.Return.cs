using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class BuilderSetupViewModel
{
    // The setup modal is transient. Its return action belongs to this instance,
    // not to a later setup, a purchase, or a new login by the same traveler.
    private sealed record PlaceReturn(Guid Id, Guid Destination, string? ProviderId, DateOnly? Day, TimeOnly? Time);
    private PlaceReturn? _returnPlace;
    private string? _owner;
    private long _denials;
    private SessionAccessMode _mode;
    private bool _confirmed;
    private bool _finished;

    private void CaptureOwner()
    {
        _owner = sessionService.SyncScope;
        _denials = sessionService.AccessDenials;
        _mode = sessionService.AccessMode;
    }

    private bool SameOwner() => sessionService.HasSession && sessionService.HasKnownValidAccess
        && !sessionService.MustChangePassword && _owner == sessionService.SyncScope
        && _mode == sessionService.AccessMode && _denials == sessionService.AccessDenials;

    internal bool PrepareReturn(RecommendationDto place, DateOnly? day = null, TimeOnly? time = null)
    {
        if (_owner is not null || sessionService.CurrentTripId.HasValue || !sessionService.CanEditItinerary
            || sessionService.MustChangePassword || !Allows(place)) return false;
        CaptureOwner();
        _returnPlace = new(place.Id, place.DestinationId, place.Id == Guid.Empty ? place.ProviderPlaceId : null,
            day, time);
        return true;
    }

    private bool Allows(RecommendationDto place) =>
        (place.Id != Guid.Empty || !sessionService.IsFreeMapPreview && sessionService.CanSearchGooglePlaces
            && !string.IsNullOrWhiteSpace(place.ProviderPlaceId))
        && CatalogAccess.Allows(CatalogAccess.Active(sessionService, bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow), place);

    private async Task ContinueAfterSaveAsync(CancellationToken ct)
    {
        if (_finished || ct.IsCancellationRequested) return;
        bool Current() => !ct.IsCancellationRequested && SameOwner() && _tripId is not null
            && _tripId == sessionService.CurrentTripId && !sessionService.RequiresTripSetup;
        if (!Current()) { ErrorMessage = Text("SetupSessionExpired"); return; }
        var date = _baseline!.ArrivalDate ?? DateOnly.FromDateTime(ArrivalDate);
        var selection = _returnPlace;
        RecommendationDto? place = null;
        if (selection is not null)
        {
            if (!sessionService.CanEditItinerary) { ErrorMessage = Text("ItemEditingUnavailable"); return; }
            place = await ResolvePlaceAsync(selection, ct);
            if (!Current() || place is null || !sessionService.CanEditItinerary) return;
            if (selection.Day is { } day && _baseline.Segments.Any(s => day >= s.StartsOn && day <= s.EndsOn))
                date = day;
        }

        if (!await CloseSetupAsync() || !Current()) return;
        // The old detail belonged to a different trip scope. Back from the
        // editor should show the newly created trip, not an expired detail.
        await Shell.Current.GoToAsync("//main/schedule", new ShellNavigationQueryParameters { ["InitialDate"] = date });
        if (place is null || selection is null || !Current() || !sessionService.CanEditItinerary || !Allows(place)) return;
        var args = new ShellNavigationQueryParameters { ["Recommendation"] = place, ["Date"] = date, ["PlaceSheet"] = true };
        if (selection.Time is { } time && (selection.Day is null || date == selection.Day))
            args["SuggestedStartTime"] = time;
        await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), args);
        _returnPlace = null;
    }

    private async Task<RecommendationDto?> ResolvePlaceAsync(PlaceReturn selection, CancellationToken ct)
    {
        var token = await sessionService.GetTokenAsync();
        if (ct.IsCancellationRequested || !SameOwner() || string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = Text("SetupSessionExpired");
            return null;
        }
        if (!sessionService.CanEditItinerary) { ErrorMessage = Text("ItemEditingUnavailable"); return null; }
        var version = sessionService.ContextVersion;
        RecommendationDto? detail = null;
        if (selection.Id != Guid.Empty)
        {
            // Free membership is decided by the authorized detail endpoint.
            // A navigation DTO labelled Free does not prove that membership.
            var result = await apiClient.GetPlaceDetailResultAsync(token, selection.Id, ct);
            if (!SameOwner() || ct.IsCancellationRequested) return null;
            if (result.IsUnauthorized)
            {
                sessionService.ExpireIfCurrent(version);
                ErrorMessage = Text("SetupSessionExpired");
                return null;
            }
            if (result.Status is ApiCallStatus.TransientFailure or ApiCallStatus.InvalidResponse)
            {
                ErrorMessage = Text("RevSetupRetryPlace");
                return null;
            }
            if (result.IsSuccess) detail = result.Value;
        }
        else if (!sessionService.IsFreeMapPreview && sessionService.CanSearchGooglePlaces && selection.ProviderId is { } external)
        {
            detail = await apiClient.GetPlaceDetailsAsync(token, new PlaceDetailsRequest(
                external, Guid.NewGuid().ToString(), LocalizationResourceManager.Instance.CurrentCulture.Name), ct);
            if (detail is null) { ErrorMessage = Text("RevSetupRetryPlace"); return null; }
        }
        if (!SameOwner() || ct.IsCancellationRequested) return null;
        if (detail is null || detail.Id != selection.Id || detail.DestinationId != selection.Destination
            || selection.ProviderId is not null && selection.ProviderId != detail.ProviderPlaceId || !Allows(detail))
        {
            _returnPlace = null;
            OnPropertyChanged(nameof(PrimaryButtonText));
            ErrorMessage = Text("PlaceUnavailable");
            return null;
        }
        return detail with { PhotoVersion = null };
    }
}
