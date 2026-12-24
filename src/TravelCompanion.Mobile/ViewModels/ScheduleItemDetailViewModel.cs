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
    private readonly long _contextVersion = sessionService.ContextVersion;
    private bool IsCurrent => sessionService.HasSession && sessionService.ContextVersion == _contextVersion;
    public bool CanAddMemory => CanAddExpense && TripExtras.For(sessionService).Journal;
    public bool CanAddExpense => IsCurrent && sessionService.CurrentTripId.HasValue && ScheduleItem is not null;
    public ExpenseActivityDto? ExpenseActivity => CanAddExpense ? ReservationPresentation.Expense(ScheduleItem!) : null;
    private string? personalNote;
    public async Task RefreshJournalAsync()
    {
        var item = ScheduleItem;
        if (item is null || !CanAddMemory) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<JournalStore>();
            var scope = store.Scope();
            var entries = await store.LoadAsync(scope, [item], false, default);
            if (!CanAddMemory || !store.IsCurrent(scope) || ScheduleItem?.Id != item.Id) return;
            personalNote = entries.FirstOrDefault(x => !x.IsFree && x.Note.ActivityId == item.Id)?.Text ?? "";
            OnPropertyChanged(nameof(NotesText)); OnPropertyChanged(nameof(HasNotes));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClientDiagnostics.Record("booking_note_read_failed", exception: ex); }
    }
    [RelayCommand]
    private async Task OpenJournalAsync(CancellationToken ct)
    {
        if (!CanAddMemory || ScheduleItem is not { } item) return;
        try
        {
            var store = MauiProgram.Services.GetRequiredService<JournalStore>();
            var scope = store.Scope();
            var memory = await store.OpenActivityAsync(scope, item, ct);
            if (ct.IsCancellationRequested || !CanAddMemory || !store.IsCurrent(scope) || !ReferenceEquals(ScheduleItem, item)) return;
            await Shell.Current.Navigation.PushModalAsync(new Pages.JournalMemoryPage(scope, memory, item));
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("booking_note_open_failed", exception: ex);
            if (IsCurrent) await Shell.Current.DisplayAlertAsync("YUKU",
                LocalizationResourceManager.Instance["UxActionFailed"], LocalizationResourceManager.Instance["UxOk"]);
        }
    }
    private ReservationDocumentLink? _documentLink;
    private string? _documentStatus;
    public bool HasLinkedDocument => _documentLink is not null && CanLinkDocument
        && (_documentLink.CuratedUrl is null || documents.CanReadIncluded);
    public string LinkedDocumentTitle => _documentLink?.Title ?? string.Empty;
    public string DocumentStatus => _documentStatus is null ? "" : LocalizationResourceManager.Instance[_documentStatus];
    public string DocumentAction => LocalizationResourceManager.Instance[HasLinkedDocument ? "UxOpenDocument" : "UxLinkDocument"];
    public bool CanLinkDocument => IsCurrent && ScheduleItem is not null && sessionService.HasKnownValidAccess
        && (documents.CanAttach || sessionService.HasCuratedDocs);
    private void SetDocument(ReservationDocumentLink? link, string? status)
    {
        _documentLink = link;
        _documentStatus = status;
        OnPropertyChanged(nameof(HasLinkedDocument));
        OnPropertyChanged(nameof(LinkedDocumentTitle));
        OnPropertyChanged(nameof(CanLinkDocument));
        OnPropertyChanged(nameof(DocumentAction));
        OnPropertyChanged(nameof(DocumentStatus));
    }

    [RelayCommand]
    private Task DocumentAsync() => HasLinkedDocument ? OpenLinkedDocumentAsync() : LinkDocumentAsync();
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
            return reviewed is null ? text["EditorialPending"] : string.Format(text.CurrentCulture, text[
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
    internal void RefreshLabels()
    {
        if (!IsCurrent) return;
        OnPropertyChanged(nameof(BookingHeading));
        OnPropertyChanged(nameof(IsStay));
        OnPropertyChanged(nameof(ShowDayAndTime));
        OnPropertyChanged(nameof(DateLabel));
        OnPropertyChanged(nameof(TimeLabel));
        OnPropertyChanged(nameof(ReservationReferenceLabel));
        OnPropertyChanged(nameof(HasReservationReference));
        OnPropertyChanged(nameof(ReservationTimeLabel));
        OnPropertyChanged(nameof(ReservationTypeLabel));
        OnPropertyChanged(nameof(TransferLabel));
        OnPropertyChanged(nameof(MapDescription));
        OnPropertyChanged(nameof(AddressText));
        OnPropertyChanged(nameof(EditorialStatus));
        OnPropertyChanged(nameof(DocumentAction));
        OnPropertyChanged(nameof(DocumentStatus));
    }
    // The schedule contains a single translation. Keep only the versions read for this booking.
    private readonly Dictionary<string, string> _bookingNotes = new();

    internal async Task RefreshBookingNoteAsync(CancellationToken ct)
    {
        if (ScheduleItem is not { IsTravelerOwned: true, IsConfirmedReservation: true, RecommendationId: null } item
            || string.IsNullOrWhiteSpace(item.CuratedNotes) || sessionService.CurrentTripId is not { } trip) return;
        var culture = LocalizationResourceManager.Instance.CurrentCulture;
        var language = culture.TwoLetterISOLanguageName;
        bool Current() => !ct.IsCancellationRequested && IsCurrent && sessionService.HasKnownValidAccess
            && sessionService.CurrentTripId == trip && ReferenceEquals(ScheduleItem, item)
            && LocalizationResourceManager.Instance.CurrentCulture.TwoLetterISOLanguageName == language;
        if (!Current()) return;
        if (_bookingNotes.TryGetValue(language, out var saved)) { CuratedNotes = saved; return; }
        try
        {
            // Scope the cache lookup and Accept-Language to the same async context.
            // An Android callback can still be running under the previous UI culture.
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            var schedule = (await bootstrapStore.GetCachedAsync(cancellationToken: ct))?.Value.Schedule;
            if (schedule is null && Current() && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
            {
                var token = await sessionService.GetTokenAsync();
                if (!Current() || string.IsNullOrWhiteSpace(token)) return;
                schedule = await apiClient.GetScheduleAsync(token, ct);
            }
            if (!Current() || schedule?.TripId != trip) return;
            var note = schedule.Items.FirstOrDefault(row => row.Id == item.Id && row.IsTravelerOwned
                && row.IsConfirmedReservation && row.RecommendationId is null)?.CuratedNotes;
            if (!string.IsNullOrWhiteSpace(note)) CuratedNotes = _bookingNotes[language] = note;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ClientDiagnostics.Record("booking_translation_failed", exception: ex); }
    }

    public ScheduleItemDto? ScheduleItem
    {
        get => _scheduleItem;
        set
        {
            if (SetProperty(ref _scheduleItem, value))
            {
                personalNote = null;
                _bookingNotes.Clear();
                SetEditorialRecommendation(null);
                SetDocument(null, null);
                OnPropertyChanged(nameof(CanAddExpense));
                OnPropertyChanged(nameof(CanAddMemory));
                RefreshLabels();
                OnPropertyChanged(nameof(ConfirmationCode));
                OnPropertyChanged(nameof(HasCode));
                OnPropertyChanged(nameof(HasTransfer));
                OnPropertyChanged(nameof(CanOpenMaps));
                OnPropertyChanged(nameof(NotesText));
                OnPropertyChanged(nameof(HasNotes));
                OnPropertyChanged(nameof(HasAddress));
                OnPropertyChanged(nameof(CanLinkDocument));
            }
        }
    }

    public bool HasReservationReference => !string.IsNullOrWhiteSpace(ReservationReferenceLabel)
        && !string.Equals(ReservationReferenceLabel.Trim(), ScheduleItem?.Title?.Trim(), StringComparison.OrdinalIgnoreCase);

    public string BookingHeading => ScheduleItem is { } item && (item.IsConfirmedReservation
        || item.Flexibility == ItineraryFlexibility.ConfirmedReservation || ReservationPresentation.HasCode(item))
        ? LocalizationResourceManager.Instance["BookingConfirmed"] : ReservationTypeLabel;
    public bool HasCode => ScheduleItem is { } item && ReservationPresentation.HasCode(item);
    public string ConfirmationCode => HasCode ? ScheduleItem!.ConfirmationCode : "";
    public bool IsStay => ScheduleItem is { Type: ReservationType.Lodging, EndsOn: not null };
    public bool ShowDayAndTime => !IsStay;
    public string DateLabel => ScheduleItem is { } item
        ? item.Date.ToString("ddd d MMM", LocalizationResourceManager.Instance.CurrentCulture) : "";
    public string TimeLabel => ScheduleItem is not { } item ? ""
        : !item.HasExactTime ? TripDayOverview.PeriodLabel(item.EffectivePeriodKey)
        : item.HasEnd ? $"{item.StartsAt:HH\\:mm} – {item.EndLabel}" : item.StartsAt.ToString("HH:mm");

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

        var culture = LocalizationResourceManager.Instance.CurrentCulture;
        var startDate = item.Date.ToString(culture.TwoLetterISOLanguageName == "es" ? "dddd d 'de' MMMM" : "dddd, MMMM d", culture);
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
    public bool CanOpenMaps => ScheduleItem is { Type: ReservationType.Lodging } hotel
        ? RouteDirectionsUri.HasDestination(RouteDirectionsUri.Stay(hotel))
        : HasAddress || HasCoordinates;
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
        if (item is null || !CanLinkDocument)
        {
            SetDocument(null, null);
            return;
        }
        try
        {
            var linked = (await documents.BookingDocumentsAsync(new HashSet<Guid> { item.Id })).GetValueOrDefault(item.Id);
            if (ReferenceEquals(ScheduleItem, item) && IsCurrent) SetDocument(linked?.Link, linked?.StatusKey);
        }
        catch (Exception)
        {
            if (ReferenceEquals(ScheduleItem, item) && IsCurrent) SetDocument(null, null);
        }
    }

    [RelayCommand]
    private async Task LinkDocumentAsync()
    {
        if (!CanLinkDocument || ScheduleItem is not { } item) return;
        var version = sessionService.ContextVersion;
        try
        {
            var local = await documents.ListAsync();
            if (!CanLinkDocument || !ReferenceEquals(ScheduleItem, item)) return;
            var choices = local.Where(doc => doc.SourceUrl is null)
                .Select(doc => new ReservationDocumentLink(item.Id, doc.Id, null, doc.Title)).ToList();
            if (sessionService.HasCuratedDocs)
            {
                var key = $"mobile-docs-{sessionService.CurrentTripId?.ToString() ?? "trip-auto"}-{sessionService.CurrentUserId?.ToString() ?? "anonymous"}";
                var cached = await offlineCache.GetAsync<TravelDocsDto>(key, maxAge: null);
                var curated = cached?.Value;
                if (curated is null && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                {
                    var token = await sessionService.GetTokenAsync();
                    if (!string.IsNullOrWhiteSpace(token) && IsCurrent && documents.CanReadIncluded)
                    {
                        var result = await apiClient.GetTravelDocsResultAsync(token, default);
                        if (result.Status == ApiCallStatus.Forbidden) sessionService.DenyCuratedDocumentsIfCurrent(version);
                        if (result.IsUnauthorized) sessionService.ExpireIfCurrent(version);
                        curated = result.Value;
                    }
                }
                if (curated is not null && curated.TripId == sessionService.CurrentTripId && documents.CanReadIncluded)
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
            if (position < 0 || version != sessionService.ContextVersion || !CanLinkDocument
                || !ReferenceEquals(ScheduleItem, item) || choices[position].CuratedUrl is not null && !documents.CanReadIncluded) return;
            await documentLinks.SetAsync(choices[position]);
            await RefreshLinkedDocumentAsync();
        }
        catch
        {
            if (!IsCurrent) return;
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
            await RefreshLinkedDocumentAsync();
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!IsCurrent) return;
            await RefreshLinkedDocumentAsync();
            if (_documentLink == link && _documentStatus != "OfflineReady" && Connectivity.Current.NetworkAccess == NetworkAccess.Internet)
                SetDocument(link, "BookingFailed");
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
        OnPropertyChanged(nameof(CanAddExpense));
        OnPropertyChanged(nameof(CanAddMemory));
        if (!CanAddMemory && personalNote is not null)
        {
            personalNote = null;
            OnPropertyChanged(nameof(NotesText));
            OnPropertyChanged(nameof(HasNotes));
        }
        if (_documentLink is not null && !HasLinkedDocument) SetDocument(null, null);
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
        if (!IsCurrent || !CanOpenMaps || ScheduleItem is not { } item) return;
        if (item.Type == ReservationType.Lodging)
        {
            var denials = sessionService.AccessDenials;
            bool Current() => IsCurrent && sessionService.HasKnownValidAccess && denials == sessionService.AccessDenials
                && ReferenceEquals(ScheduleItem, item);
            if (!Current()) return;
            try
            {
                var uri = await TripDayOverview.HotelDirectionsAsync(RouteDirectionsUri.Stay(item), bootstrapStore, sessionService);
                if (!Current() || await GoogleMapsLauncher.OpenDirectionsAsync(uri)) return;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) { ClientDiagnostics.Record("hotel_directions_failed", exception: error); }
            if (Current()) await Shell.Current.DisplayAlertAsync("YUKU",
                LocalizationResourceManager.Instance["RevAgendaNoMap"], LocalizationResourceManager.Instance["UxOk"]);
            return;
        }
        if (HasAddress) await GoogleMapsLauncher.OpenAsync($"{item.LocationName}, {item.Address}", item.ProviderPlaceId);
        else if (HasCoordinates) await GoogleMapsLauncher.OpenAsync(item.Latitude!.Value, item.Longitude!.Value);
    }
}
