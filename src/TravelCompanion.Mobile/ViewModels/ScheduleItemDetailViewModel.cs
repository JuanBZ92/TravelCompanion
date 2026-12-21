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
    private readonly long contextVersion = sessionService.ContextVersion;
    internal bool IsCurrent => sessionService.HasSession && sessionService.CurrentTripId.HasValue
        && sessionService.ContextVersion == contextVersion;
    private ScheduleItemDto? _scheduleItem;
    private string? personalNote;
    public async Task RefreshJournalAsync()
    {
        var item = ScheduleItem;
        if (item is null || !IsCurrent) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<JournalStore>();
            var scope = store.Scope();
            var entries = await store.LoadAsync(scope, [item], false, default);
            if (!IsCurrent || !store.IsCurrent(scope) || !ReferenceEquals(ScheduleItem, item)) return;
            personalNote = entries.FirstOrDefault(x => x.Note.ActivityId == item.Id)?.Text ?? "";
            OnPropertyChanged(nameof(NotesText)); OnPropertyChanged(nameof(HasNotes));
        }
        catch (OperationCanceledException) { }
        catch (IOException) { /* Keep the note that came with the itinerary. */ }
    }
    [RelayCommand]
    private async Task OpenJournalAsync()
    {
        if (!IsCurrent || ScheduleItem is not { } item) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<JournalStore>();
            var scope = store.Scope();
            var entries = await store.LoadAsync(scope, [item], false, default);
            if (!IsCurrent || !store.IsCurrent(scope) || !ReferenceEquals(ScheduleItem, item)) return;
            var memory = entries.FirstOrDefault(x => x.Note.ActivityId == item.Id)
                ?? new JournalMemory(new(item.Id, scope.TripId, item.Title, item.City, item.Date, "", 0, DateTimeOffset.UtcNow));
            await Shell.Current.Navigation.PushModalAsync(new Pages.JournalMemoryPage(scope, memory, item));
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            var text = LocalizationResourceManager.Instance;
            if (IsCurrent) await Shell.Current.DisplayAlertAsync(text["KyotoDiary"], text["JournalRefreshError"], text["UxOk"]);
        }
    }
    private ReservationDocumentLink? _documentLink;
    private LocalTripDocument? _linkedLocal;
    public bool HasLinkedDocument => IsCurrent && TripDayOverview.CanOpenDocument(_documentLink, _linkedLocal, sessionService.HasCuratedDocs);
    public string LinkedDocumentTitle => HasLinkedDocument ? _documentLink!.Title : string.Empty;
    public bool CanLinkDocument => IsCurrent && ScheduleItem is not null && sessionService.HasKnownValidAccess
        && (documents.CanAttach || sessionService.HasCuratedDocs);
    public bool CanEditItem => IsCurrent && ScheduleItem is { IsTravelerOwned: true }
        && !sessionService.IsFreeMapPreview && sessionService.CanEditItinerary;
    public bool CanPlanRoute => IsCurrent && ScheduleItem is { HasExactTime: true } item
        && item.Id != Guid.Empty && sessionService.CanCalculateRoutes
        && (HasCoordinates || !string.IsNullOrWhiteSpace(item.ProviderPlaceId));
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
                _linkedLocal = null;
                NotifyAccess(force: true);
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

        var startDate = item.Date.ToString(LocalizationResourceManager.Instance["KyotoVisitDateFormat"]);
        if (!item.HasExactTime) return $"{startDate} · {TripDayOverview.PeriodLabel(item.EffectivePeriodKey)}";
        return item.HasEnd
            ? $"{startDate} · {item.StartsAt:HH\\:mm} - {item.EndLabel}"
            : $"{startDate} · {item.StartsAt:HH\\:mm}";
    }

    public string ReservationTypeLabel => ScheduleItem switch
    {
        { IsConfirmedReservation: true, Type: ReservationType.Event } => LocalizationResourceManager.Instance["DayActivityReservation"],
        { } item => TripDayOverview.TypeLabel(item),
        _ => string.Empty
    };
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

    internal async Task<(TripScheduleDto Schedule, TodayHotelBaseDto? Hotel)?> GetRouteContextAsync(BuilderTripStore builder)
    {
        if (!CanPlanRoute || ScheduleItem is not { } item) return null;
        bool Current() => CanPlanRoute && ReferenceEquals(ScheduleItem, item);
        var schedule = (await bootstrapStore.GetCachedAsync())?.Value.Schedule;
        if (!Current() || schedule is null || schedule.TripId != sessionService.CurrentTripId
            || !schedule.Items.Any(row => row.Id == item.Id && row.Date == item.Date && row.StartsAt == item.StartsAt)) return null;

        TodayHotelBaseDto? hotel = null;
        if (sessionService.IsBuilder && await sessionService.GetTokenAsync() is { } token)
        {
            if (!Current()) return null;
            var setup = await builder.GetAsync(token);
            if (!Current()) return null;
            if (setup?.TripId == schedule.TripId && TripDayOverview.DayBases(setup).TryGetValue(item.Date, out var segment)
                && (!string.IsNullOrWhiteSpace(segment.HotelName) || !string.IsNullOrWhiteSpace(segment.HotelPlaceId)))
            {
                hotel = new(string.IsNullOrWhiteSpace(segment.HotelName) ? LocalizationResourceManager.Instance["ItemTypeLodging"] : segment.HotelName,
                    segment.HotelAddress ?? string.Empty, segment.HotelPlaceId, segment.HotelLatitude, segment.HotelLongitude);
            }
        }
        if (hotel is null && TripDayOverview.Hotel(schedule, item.Date) is { } stay)
            hotel = new(string.IsNullOrWhiteSpace(stay.LocationName) ? stay.Title : stay.LocationName,
                stay.Address, stay.ProviderPlaceId, stay.Latitude, stay.Longitude);
        return (schedule, hotel);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("ScheduleItem", out var value) && value is ScheduleItemDto item)
        {
            ScheduleItem = item;
            CuratedNotes = item.RecommendationId.HasValue && (item.IsTravelerOwned || !item.IsConfirmedReservation)
                ? string.Empty : item.IsTravelerOwned ? item.CuratedNotes ?? string.Empty : item.Notes;
            _ = LoadCuratedNotesAsync(item);
        }
    }

    public async Task RefreshLinkedDocumentAsync()
    {
        var item = ScheduleItem;
        if (item is null || !IsCurrent) return;
        try
        {
            var link = await documentLinks.GetAsync(item.Id);
            LocalTripDocument? local = null;
            if (link?.LocalDocumentId is { } id)
            {
                local = (await documents.ListAsync()).FirstOrDefault(file => file.Id == id);
                if (local is null || !await documents.ExistsAsync(id))
                {
                    if (!IsCurrent) return;
                    await documentLinks.RemoveDocumentAsync(id);
                    link = null;
                }
            }
            if (ReferenceEquals(ScheduleItem, item) && IsCurrent)
            {
                _documentLink = link;
                _linkedLocal = local;
                NotifyAccess(force: true);
            }
        }
        catch { /* A changed session or unavailable local index must not hide reservation details. */ }
    }

    [RelayCommand]
    private async Task LinkDocumentAsync()
    {
        if (!CanLinkDocument || ScheduleItem is not { } item) return;
        bool Current() => CanLinkDocument && ReferenceEquals(ScheduleItem, item);
        try
        {
            var local = await documents.ListAsync();
            if (!Current()) return;
            var choices = local.Select(doc => new ReservationDocumentLink(item.Id, doc.Id, null, doc.Title)).ToList();
            bool Allowed(ReservationDocumentLink choice) => TripDayOverview.CanOpenDocument(choice,
                choice.LocalDocumentId is { } id ? local.FirstOrDefault(file => file.Id == id) : null, sessionService.HasCuratedDocs);
            if (sessionService.HasCuratedDocs)
            {
                var key = $"mobile-docs-{sessionService.CurrentTripId?.ToString() ?? "trip-auto"}-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}";
                var cached = await offlineCache.GetAsync<TravelDocsDto>(key, maxAge: null);
                var curated = cached?.Value;
                if (!Current()) return;
                if (curated is null && sessionService.HasCuratedDocs && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                {
                    var token = await sessionService.GetTokenAsync();
                    if (!Current()) return;
                    if (sessionService.HasCuratedDocs && !string.IsNullOrWhiteSpace(token)) curated = await apiClient.GetTravelDocsAsync(token);
                }
                if (curated is not null && curated.TripId == sessionService.CurrentTripId)
                    choices.AddRange(curated.HotelDocuments.Concat(curated.OtherDocuments)
                        .Select(doc => new ReservationDocumentLink(item.Id, null, doc.FileUrl, doc.Title)));
            }
            if (!Current()) return;
            choices.RemoveAll(choice => !Allowed(choice));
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
            if (position < 0 || !Current() || !Allowed(choices[position])) return;
            await documentLinks.SetAsync(choices[position]);
            await RefreshLinkedDocumentAsync();
        }
        catch
        {
            if (!Current()) return;
            var text = LocalizationResourceManager.Instance;
            await Shell.Current.DisplayAlertAsync(text["UxDocuments"], text["DocumentLinkFailed"], text["UxOk"]);
        }
    }

    [RelayCommand]
    private async Task OpenLinkedDocumentAsync()
    {
        if (!HasLinkedDocument || _documentLink is not { } link || ScheduleItem?.Id != link.ReservationId) return;
        try
        {
            await documents.OpenLinkedAsync(link);
        }
        catch
        {
            await RefreshLinkedDocumentAsync();
            if (!IsCurrent) return;
            var text = LocalizationResourceManager.Instance;
            await Shell.Current.DisplayAlertAsync(text["LinkedDocumentUnavailableTitle"],
                text["LinkedDocumentUnavailable"], text["UxOk"]);
        }
    }

    private bool CanShowEditorial(RecommendationDto place) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && CatalogAccess.Allows(
            CatalogAccess.Active(sessionService, bootstrapStore.CurrentEntitlements, DateTimeOffset.UtcNow), place);

    private (bool Document, bool Link, bool Edit, bool Route)? _shownAccess;
    private void NotifyAccess(bool force)
    {
        var access = (HasLinkedDocument, CanLinkDocument, CanEditItem, CanPlanRoute);
        if (!force && _shownAccess == access) return;
        _shownAccess = access;
        OnPropertyChanged(nameof(HasLinkedDocument));
        OnPropertyChanged(nameof(LinkedDocumentTitle));
        OnPropertyChanged(nameof(CanLinkDocument));
        OnPropertyChanged(nameof(CanEditItem));
        OnPropertyChanged(nameof(CanPlanRoute));
    }

    public void CheckEditorialAccess()
    {
        NotifyAccess(force: false);
        if (editorialRecommendation is not { } place || CanShowEditorial(place)) return;
        ClearEditorial();
    }

    private void ClearEditorial()
    {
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
            var result = await apiClient.GetPlaceDetailResultAsync(token, recommendationId);
            if (!IsCurrent()) return;
            if (result.Status is ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden or ApiCallStatus.NotFound)
            {
                ClearEditorial();
                if (result.Status != ApiCallStatus.NotFound)
                    await CatalogAccess.RecordFailureAsync(sessionService, sessionService.CurrentUserId,
                        sessionService.CurrentTripId, context, token, result.Status);
                return;
            }
            if (result.Value is not { } recommendation || recommendation.Id != recommendationId) return;
            if (!CanShowEditorial(recommendation))
            {
                ClearEditorial();
                return;
            }
            SetEditorialRecommendation(recommendation);
            if (string.IsNullOrWhiteSpace(CuratedNotes)) CuratedNotes = recommendation.DisplayDescription;
        }
        catch (Exception)
        {
            // Keep cached editorial notes and the user's notes readable offline.
        }
    }

    [RelayCommand]
    private async Task OpenMapsAsync()
    {
        if (!IsCurrent || !CanOpenMaps || ScheduleItem is not { } item) return;
        try
        {
            var opened = HasAddress
                ? await GoogleMapsLauncher.OpenAsync($"{item.LocationName}, {item.Address}", item.ProviderPlaceId)
                : await GoogleMapsLauncher.OpenAsync(item.Latitude!.Value, item.Longitude!.Value);
            if (opened) return;
        }
        catch (Exception) { /* A device may have no handler for Maps. */ }
        var text = LocalizationResourceManager.Instance;
        if (IsCurrent) await Shell.Current.DisplayAlertAsync(text["UxMap"], text["MapOpenFailed"], text["UxOk"]);
    }
}
