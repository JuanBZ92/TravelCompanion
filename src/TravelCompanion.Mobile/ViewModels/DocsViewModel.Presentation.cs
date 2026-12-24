using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class DocsViewModel
{
    private long? _loadedVersion;
    private sealed record BookingSection(string HeadingKey, IReadOnlyList<BookingRow> Rows);
    private List<BookingSection> _bookings = [];
    private string _language = LocalizationResourceManager.Instance.CurrentCulture.Name;
    private bool _bookingsIncludeCurated;
    private DateOnly? _day;
    private string? _timeZone;
    private bool CanReadBookings => sessionService.HasSession && sessionService.HasKnownValidAccess
        && (!sessionService.IsTrial || (sessionService.TrialState is not (TrialAccessState.Revoked or TrialAccessState.Expired or TrialAccessState.NoAccess)
            && (sessionService.FreePolicy == FreeAccessPolicy.PersistentFree
                || sessionService.TrialDraftExpiresAtUtc is not { } expires || expires > DateTimeOffset.UtcNow)));

    internal void RefreshLabels()
    {
        var language = LocalizationResourceManager.Instance.CurrentCulture.Name;
        if (_language == language) return;
        _language = language;
        if (_loadedVersion is not null && (_loadedVersion != sessionService.ContextVersion || !sessionService.HasSession))
        {
            ResetForNewSession();
            return;
        }
        Title = SelectedCategory is { } category ? CategoryName(category) : Text("BookingTitle");
        OnPropertyChanged(nameof(OfflineNotice));
        OnPropertyChanged(nameof(AddDocumentText));
        OnPropertyChanged(nameof(AddActionText));
        OnPropertyChanged(nameof(LocalDocumentsNotice));
        OnPropertyChanged(nameof(DocumentLimitText));
        OnPropertyChanged(nameof(CopyCodeText));
        if (!documentStore.CanReadIncluded && _bookingsIncludeCurated) ClearBookingsAndIncluded();
        if (!CanReadBookings) _bookings.Clear();
        foreach (var row in _bookings.SelectMany(section => section.Rows)) row.RefreshLabels();
        foreach (var document in LocalDocumentGroups.SelectMany(group => group.Documents)) document.RefreshLabels();
        foreach (var document in HotelDocuments.Concat(OtherDocuments)) document.RefreshLabels();
        RebuildDocumentGroups();
    }

    private void ClearIncluded()
    {
        Journeys.Clear();
        HotelDocuments.Clear();
        OtherDocuments.Clear();
        Hotels.Clear();
        SelectedJourney = null;
        FlightPassenger = string.Empty;
        FlightConfirmationCode = null;
        FlightAirline = Text("UxFlightHeading");
    }

    private void ClearBookingsAndIncluded()
    {
        _bookings = [];
        _bookingsIncludeCurated = false;
        _day = null;
        ClearIncluded();
    }

    internal void CheckBookingAccess()
    {
        if (_loadedVersion is null) return;
        if (_loadedVersion != sessionService.ContextVersion || !sessionService.HasSession)
        {
            ResetForNewSession();
            return;
        }
        if (!documentStore.CanReadIncluded && (_bookingsIncludeCurated || HasFlights || HasHotels || HasOtherDocuments || HasHotelDocuments))
        {
            ClearBookingsAndIncluded();
            NotifySectionsChanged();
            if (!IsBusy) LoadCommand.Execute(null);
        }
        else if (!CanReadBookings && _bookings.Count != 0)
        {
            _bookings = [];
            RebuildDocumentGroups();
        }
        else if (!IsBusy && _day is not null && _day != DateOnly.FromDateTime(
            UpcomingActivitySelector.GetTripNow(_timeZone, DateTimeOffset.UtcNow)))
            LoadCommand.Execute(null);
    }

    private async Task RefreshBookingsAsync(CancellationToken ct, bool fetchIfMissing = false)
    {
        if (bootstrapStore is null || SelectedCategory.HasValue || !CanReadBookings
            || sessionService.CurrentTripId is not { } trip || sessionService.CurrentUserId is not { } user) return;
        var version = sessionService.ContextVersion;
        bool Current() => IsCurrentDocumentContext(version, user, trip) && !SelectedCategory.HasValue
            && CanReadBookings && !ct.IsCancellationRequested;
        MobileBootstrapDto? snapshot;
        try
        {
            snapshot = (await bootstrapStore.GetCachedAsync(cancellationToken: ct))?.Value;
            if (!Current()) return;
            if (fetchIfMissing && snapshot?.Schedule is null && !IsOffline)
            {
                var token = await sessionService.GetTokenAsync();
                if (!Current()) return;
                if (!string.IsNullOrWhiteSpace(token))
                    snapshot = await bootstrapStore.RefreshAsync(token, cancellationToken: ct);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            ClientDiagnostics.Record("booking_list_read_failed", exception: ex);
            if (Current()) ErrorMessage = Text("BookingCannotLoad");
            return;
        }
        if (!Current()) return;
        if (snapshot?.Schedule is not { } schedule || schedule.TripId != trip || snapshot.Entitlements.UserId != user)
        {
            _bookings = [];
            RebuildDocumentGroups();
            if (fetchIfMissing) ErrorMessage = Text("BookingCannotLoad");
            return;
        }
        var ids = schedule.Items.Where(ReservationPresentation.IsBooking).Select(item => item.Id).ToHashSet();
        var links = await documentStore.BookingDocumentsAsync(ids, ct);
        if (!Current()) return;
        _bookingsIncludeCurated = links.Values.Any(document => document.Link.CuratedUrl is not null);
        var now = DateTimeOffset.UtcNow;
        _timeZone = schedule.TimeZoneId;
        _day = DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(_timeZone, now));
        _bookings = ReservationPresentation.Groups(schedule, now)
            .Select(group => new BookingSection(group.Heading, group.Items.Select(item =>
                new BookingRow(item, links.GetValueOrDefault(item.Id), async () =>
                {
                    if (!IsCurrentDocumentContext(version, user, trip) || !CanReadBookings) return;
                    await Shell.Current.GoToAsync(nameof(Pages.ScheduleItemDetailPage),
                        new ShellNavigationQueryParameters { ["ScheduleItem"] = item });
                })).ToArray()))
            .Where(group => group.Rows.Count > 0).ToList();
        RebuildDocumentGroups();
    }
    private ObservableCollection<DocumentListGroup> _documentGroups = [];
    public ObservableCollection<DocumentListGroup> DocumentGroups
    {
        get => _documentGroups;
        private set => SetProperty(ref _documentGroups, value);
    }

    private void RebuildDocumentGroups()
    {
        var personal = LocalDocumentGroups.Select(group =>
            new DocumentListGroup(group.Name, group.Documents));
        var included = new List<DocumentListGroup>();
        if (Journeys.Count > 0)
        {
            var flights = new List<object>
            {
                new FlightSummaryItemViewModel(FlightAirline, FlightPassenger, FlightConfirmationCode, CopyCommand)
            };
            flights.AddRange(Journeys);
            if (SelectedJourney is { } journey) flights.AddRange(journey.Legs);
            included.Add(new(Text("UxFlightHeading"), flights));
        }
        included.Add(new(Text("UxHotelDocumentsHeading"), HotelDocuments));
        included.Add(new(Text("UxOtherDocumentsHeading"), OtherDocuments));
        included.Add(new(Text("UxHotelsHeading"), Hotels));
        // Replacing one observable source publishes the complete snapshot once.
        // Hundreds of documents do not generate hundreds of layout updates.
        var files = DocumentListPresentation.Build(personal, included, SelectedCategory.HasValue,
            sessionService.HasCuratedDocs, sessionService.HasKnownValidAccess);
        DocumentGroups = SelectedCategory.HasValue || !CanReadBookings
            ? new(files) : new(_bookings.Select(section => new DocumentListGroup(Text(section.HeadingKey), section.Rows)).Concat(files));
        OnPropertyChanged(nameof(HasDocuments));
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyBody));
    }
}

public sealed class BookingRow : ObservableObject
{
    private readonly string? _statusKey;
    internal BookingRow(ScheduleItemDto item, BookingDocument? document, Func<Task> open)
    {
        Item = item;
        OpenCommand = new AsyncRelayCommand(open);
        _statusKey = document?.StatusKey;
        IsReady = document?.IsReady == true;
    }

    public ScheduleItemDto Item { get; }
    public string Icon => Item.Type switch
    {
        ReservationType.Lodging => "rev_bed.png",
        ReservationType.Flight => "rev_navigation.png",
        _ when !string.IsNullOrWhiteSpace(Item.TransferDestinationCity) => "rev_train.png",
        _ => "rev_ticket.png"
    };
    public string Subtitle => ScheduleItemDetailViewModel.FormatReservationTime(Item);
    public string Description => $"{TripDayOverview.TypeLabel(Item)}. {Item.Title}. {Subtitle}. {Status}";
    public string Status => _statusKey is null ? "" : LocalizationResourceManager.Instance[_statusKey];
    internal void RefreshLabels()
    {
        OnPropertyChanged(nameof(Subtitle));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Description));
    }
    public bool IsReady { get; }
    public bool HasDocument => Status.Length != 0;
    public IAsyncRelayCommand OpenCommand { get; }
}

public sealed record FlightSummaryItemViewModel(
    string Airline, string Passenger, string? ConfirmationCode, ICommand CopyCommand)
{
    public bool HasConfirmationCode => !string.IsNullOrWhiteSpace(ConfirmationCode);
    public string CopyCodeText => Services.LocalizationResourceManager.Instance["CopyConfirmationCode"];
}
