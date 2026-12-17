using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class ScheduleItemDetailViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    MobileBootstrapStore bootstrapStore,
    OfflineCacheService offlineCache,
    TripDocumentStore documents,
    ReservationDocumentLinkStore documentLinks) : ViewModelBase, IQueryAttributable
{
    private ScheduleItemDto? _scheduleItem;
    private string? personalNote;
    public async Task RefreshJournalAsync()
    {
        var item = ScheduleItem;
        if (item is null) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<JournalStore>();
            var scope = store.Scope();
            var entries = await store.LoadAsync(scope, [item], false, default);
            if (!store.IsCurrent(scope) || ScheduleItem?.Id != item.Id) return;
            personalNote = entries.FirstOrDefault(x => x.Note.ActivityId == item.Id)?.Text ?? "";
            OnPropertyChanged(nameof(NotesText)); OnPropertyChanged(nameof(HasNotes));
        }
        catch (OperationCanceledException) { }
    }
    [RelayCommand]
    private async Task OpenJournalAsync()
    {
        if (ScheduleItem is not { } item) return;
        var store = MauiProgram.Services.GetRequiredService<JournalStore>();
        var scope = store.Scope();
        var entries = await store.LoadAsync(scope, [item], false, default);
        var memory = entries.FirstOrDefault(x => x.Note.ActivityId == item.Id)
            ?? new JournalMemory(new(item.Id, scope.TripId, item.Title, item.City, item.Date, "", 0, DateTimeOffset.UtcNow));
        await Shell.Current.Navigation.PushModalAsync(new Pages.JournalMemoryPage(scope, memory, item));
    }
    private ReservationDocumentLink? _documentLink;
    public bool HasLinkedDocument => _documentLink is not null;
    public string LinkedDocumentTitle => _documentLink?.Title ?? string.Empty;
    public bool CanLinkDocument => ScheduleItem is not null && sessionService.HasKnownValidAccess
        && (documents.CanAttach || sessionService.HasCuratedDocs);
    private string _curatedNotes = string.Empty;
    public string CuratedNotes
    {
        get => _curatedNotes;
        private set
        {
            if (SetProperty(ref _curatedNotes, value)) OnPropertyChanged(nameof(HasCuratedNotes));
        }
    }
    public bool HasCuratedNotes => !string.IsNullOrWhiteSpace(CuratedNotes);
    private RecommendationDto? editorialRecommendation;
    public bool HasEditorialReview => ScheduleItem?.RecommendationId is not null;
    public string EditorialStatus
    {
        get
        {
            var reviewed = editorialRecommendation?.EditorialReviewedOn;
            var text = LocalizationResourceManager.Instance;
            return reviewed is null ? text["EditorialPending"] : string.Format(text[
                EditorialReviewPolicy.NeedsReview(reviewed, DateOnly.FromDateTime(DateTime.UtcNow))
                    ? "EditorialStale" : "EditorialReviewed"], reviewed.Value);
        }
    }
    private void SetEditorialRecommendation(RecommendationDto? recommendation)
    {
        editorialRecommendation = recommendation;
        OnPropertyChanged(nameof(HasEditorialReview));
        OnPropertyChanged(nameof(EditorialStatus));
    }
    public ScheduleItemDto? ScheduleItem
    {
        get => _scheduleItem;
        set
        {
            if (SetProperty(ref _scheduleItem, value))
            {
                personalNote = null;
                SetEditorialRecommendation(null);
                _documentLink = null;
                OnPropertyChanged(nameof(HasLinkedDocument));
                OnPropertyChanged(nameof(LinkedDocumentTitle));
                OnPropertyChanged(nameof(ReservationReferenceLabel));
                OnPropertyChanged(nameof(HasReservationReference));
                OnPropertyChanged(nameof(ReservationTimeLabel));
                OnPropertyChanged(nameof(ReservationTypeLabel));
                OnPropertyChanged(nameof(TransferLabel));
                OnPropertyChanged(nameof(HasTransfer));
                OnPropertyChanged(nameof(MapDescription));
                OnPropertyChanged(nameof(CanOpenMaps));
                OnPropertyChanged(nameof(AddressText));
                OnPropertyChanged(nameof(NotesText));
                OnPropertyChanged(nameof(HasNotes));
                OnPropertyChanged(nameof(HasAddress));
                OnPropertyChanged(nameof(CanLinkDocument));
            }
        }
    }

    public bool HasReservationReference => !string.IsNullOrWhiteSpace(ReservationReferenceLabel)
        && !string.Equals(ReservationReferenceLabel.Trim(), ScheduleItem?.Title?.Trim(), StringComparison.OrdinalIgnoreCase);

    public string ReservationReferenceLabel
    {
        get
        {
            if (ScheduleItem is null)
            {
                return string.Empty;
            }

            if (ScheduleItem.ConfirmationCode == "AI-PLAN") return string.Empty;

            return string.IsNullOrWhiteSpace(ScheduleItem.ConfirmationCode)
                ? ScheduleItem.LocationName
                : string.Format(LocalizationResourceManager.Instance["UXAuditConfirmationCode"], ScheduleItem.ConfirmationCode);
        }
    }

    public string ReservationTimeLabel
    {
        get
        {
            return ScheduleItem is null ? string.Empty : FormatReservationTime(ScheduleItem);
        }
    }

    internal static string FormatReservationTime(ScheduleItemDto item)
    {
        if (item.Type == ReservationType.Lodging && item.EndsOn.HasValue)
        {
            return ScheduleStayDateFormatter.Detailed(item);
        }

        var startDate = item.Date.ToString("dddd d MMMM");
        if (!item.HasExactTime) return $"{startDate} · {TripDayOverview.PeriodLabel(item.EffectivePeriodKey)}";
        return item.HasEnd
            ? $"{startDate} · {item.StartsAt:HH\\:mm} - {item.EndLabel}"
            : $"{startDate} · {item.StartsAt:HH\\:mm}";
    }

    public string ReservationTypeLabel => ScheduleItem is { } item ? TripDayOverview.TypeLabel(item) : string.Empty;
    public bool HasTransfer => !string.IsNullOrWhiteSpace(ScheduleItem?.TransferDestinationCity);
    public string TransferLabel => HasTransfer && ScheduleItem is { } item
        ? string.Format(LocalizationResourceManager.Instance["ItemTransferChoice"], item.City, item.TransferDestinationCity)
        : string.Empty;
    public string AddressText => ScheduleItem is null || string.IsNullOrWhiteSpace(ScheduleItem.Address)
        ? LocalizationResourceManager.Instance["ItemAddressMissing"]
        : ScheduleItem.Address;
    public string MapDescription => ScheduleItem is { } item
        ? string.Format(LocalizationResourceManager.Instance["ItemMapDescription"], item.Title) : string.Empty;
    public bool CanOpenMaps => HasAddress || HasCoordinates;
    internal bool HasCoordinates => ScheduleItem is { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 }
        && (ScheduleItem.Latitude != 0 || ScheduleItem.Longitude != 0);

    public string NotesText => personalNote ?? (ScheduleItem is { IsTravelerOwned: true } item
        && !ItineraryNotePreview.IsAssistantPlaceholder(item.Notes) ? item.Notes : string.Empty);
    public bool HasNotes => !string.IsNullOrWhiteSpace(NotesText);
    public bool HasAddress => ScheduleItem is not null && !string.IsNullOrWhiteSpace(ScheduleItem.Address);

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("ScheduleItem", out var value) && value is ScheduleItemDto item)
        {
            ScheduleItem = item;
            CuratedNotes = item.RecommendationId.HasValue && !item.IsConfirmedReservation
                ? string.Empty : item.IsTravelerOwned ? item.CuratedNotes ?? string.Empty : item.Notes;
            _ = LoadCuratedNotesAsync(item);
            _ = RefreshLinkedDocumentAsync();
        }
    }

    public async Task RefreshLinkedDocumentAsync()
    {
        var item = ScheduleItem;
        if (item is null) return;
        var version = sessionService.ContextVersion;
        try
        {
            var link = await documentLinks.GetAsync(item.Id);
            if (link?.LocalDocumentId is { } id && !await documents.ExistsAsync(id))
            {
                await documentLinks.RemoveDocumentAsync(id);
                link = null;
            }
            if (ReferenceEquals(ScheduleItem, item) && version == sessionService.ContextVersion)
            {
                _documentLink = link;
                OnPropertyChanged(nameof(HasLinkedDocument));
                OnPropertyChanged(nameof(LinkedDocumentTitle));
                OnPropertyChanged(nameof(CanLinkDocument));
            }
        }
        catch { /* A changed session or unavailable local index must not hide reservation details. */ }
    }

    [RelayCommand]
    private async Task LinkDocumentAsync()
    {
        if (!CanLinkDocument || ScheduleItem is not { } item) return;
        var version = sessionService.ContextVersion;
        try
        {
            var local = await documents.ListAsync();
            var choices = local.Select(doc => new ReservationDocumentLink(item.Id, doc.Id, null, doc.Title)).ToList();
            if (sessionService.HasCuratedDocs)
            {
                var key = $"mobile-docs-{sessionService.CurrentTripId?.ToString() ?? "trip-auto"}-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}";
                var cached = await offlineCache.GetAsync<TravelDocsDto>(key, maxAge: null);
                var curated = cached?.Value;
                if (curated is null && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                {
                    var token = await sessionService.GetTokenAsync();
                    if (!string.IsNullOrWhiteSpace(token)) curated = await apiClient.GetTravelDocsAsync(token);
                }
                if (curated is not null)
                    choices.AddRange(curated.HotelDocuments.Concat(curated.OtherDocuments)
                        .Select(doc => new ReservationDocumentLink(item.Id, null, doc.FileUrl, doc.Title)));
            }
            if (version != sessionService.ContextVersion || !ReferenceEquals(ScheduleItem, item)) return;
            if (choices.Count == 0)
            {
                var text = LocalizationResourceManager.Instance;
                await Shell.Current.DisplayAlertAsync(text["UxDocuments"], text["DocumentLinkEmpty"], text["UxOk"]);
                return;
            }
            var labels = choices.Select((choice, index) => $"{index + 1}. {choice.Title}").ToArray();
            var selected = await Shell.Current.DisplayActionSheetAsync(
                LocalizationResourceManager.Instance["UxLinkDocument"],
                LocalizationResourceManager.Instance["CommonCancel"], null, labels);
            var position = Array.IndexOf(labels, selected);
            if (position < 0 || version != sessionService.ContextVersion) return;
            await documentLinks.SetAsync(choices[position]);
            await RefreshLinkedDocumentAsync();
        }
        catch
        {
            var text = LocalizationResourceManager.Instance;
            await Shell.Current.DisplayAlertAsync(text["UxDocuments"], text["DocumentLinkFailed"], text["UxOk"]);
        }
    }

    [RelayCommand]
    private async Task OpenLinkedDocumentAsync()
    {
        if (_documentLink is not { } link || ScheduleItem?.Id != link.ReservationId) return;
        try
        {
            await documents.OpenLinkedAsync(link);
        }
        catch
        {
            await RefreshLinkedDocumentAsync();
            var text = LocalizationResourceManager.Instance;
            await Shell.Current.DisplayAlertAsync(text["LinkedDocumentUnavailableTitle"],
                text["LinkedDocumentUnavailable"], text["UxOk"]);
        }
    }

    private bool CanShowEditorial(RecommendationDto place) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && CatalogAccess.Allows(
            CatalogAccess.Active(sessionService, bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow), place);

    public void CheckEditorialAccess()
    {
        if (editorialRecommendation is not { } place || CanShowEditorial(place)) return;
        SetEditorialRecommendation(null);
        CuratedNotes = ScheduleItem is { IsConfirmedReservation: true, IsTravelerOwned: false } booking
            ? booking.Notes : string.Empty;
    }

    private async Task LoadCuratedNotesAsync(ScheduleItemDto item)
    {
        if (item.RecommendationId is not { } recommendationId) return;
        var context = sessionService.ContextVersion;
        bool IsCurrent() => ReferenceEquals(ScheduleItem, item) && sessionService.HasSession
            && context == sessionService.ContextVersion;
        try
        {
            var cached = await bootstrapStore.GetCachedAsync();
            if (!IsCurrent()) return;
            var cachedRecommendation = cached?.Value.Recommendations.FirstOrDefault(recommendation => recommendation.Id == recommendationId);
            if (cachedRecommendation is not null && CanShowEditorial(cachedRecommendation))
            {
                SetEditorialRecommendation(cachedRecommendation);
                CuratedNotes = item.IsTravelerOwned ? item.CuratedNotes ?? string.Empty : item.Notes;
                if (string.IsNullOrWhiteSpace(CuratedNotes)) CuratedNotes = cachedRecommendation.DisplayDescription;
            }
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
            var token = await sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !IsCurrent()) return;
            var recommendation = await apiClient.GetMobileRecommendationDetailAsync(token, recommendationId);
            if (IsCurrent() && recommendation is not null && CanShowEditorial(recommendation))
            {
                SetEditorialRecommendation(recommendation);
                if (string.IsNullOrWhiteSpace(CuratedNotes)) CuratedNotes = recommendation.DisplayDescription;
            }
        }
        catch (Exception)
        {
            // Keep cached editorial notes and the user's notes readable offline.
        }
    }

    [RelayCommand]
    private async Task OpenMapsAsync()
    {
        if (ScheduleItem is not { } item) return;
        if (HasAddress) await GoogleMapsLauncher.OpenAsync($"{item.LocationName}, {item.Address}", item.ProviderPlaceId);
        else if (HasCoordinates) await GoogleMapsLauncher.OpenAsync(item.Latitude!.Value, item.Longitude!.Value);
    }
}
