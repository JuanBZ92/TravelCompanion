using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Pages;

public partial class SchedulePage : ContentPage, IQueryAttributable
{
    private bool _openingTodayDetail;
    private bool _openingItineraryMenu;
    private int _appearanceVersion;
    private DayMapPanel? _dayMap;
    private bool _openingReservations;
    private async void OnItinerarySectionClicked(object? sender, EventArgs e)
    {
        _viewModel.DismissDepartureCover();
        var returningToItinerary = !ItineraryContent.IsVisible;
        var leavingMap = MapHost.IsVisible;
        LeaveDayMap();
        MapHost.IsVisible = false;
        AgendaRefresh.IsVisible = true;
        if (leavingMap && _viewModel.ActiveStopId is { } active)
        {
            var row = _viewModel.Agenda.FirstOrDefault(r => r.Item?.Id == active);
            if (row is not null) Dispatcher.Dispatch(() => AgendaList.ScrollTo(row, position: ScrollToPosition.Center, animate: false));
        }
        FolderPanelView.Deactivate(); FolderPanelView.IsVisible = false;
        ItineraryContent.IsVisible = true;
        UpdateSectionButtons();
        // A panel can stay selected while session reset clears the itinerary behind it.
        if (!_viewModel.HasLoaded && !_isHandlingAppearance)
        {
            _isHandlingAppearance = true;
            await Dispatcher.DispatchAsync(HandleAppearingAsync);
        }
        else if (returningToItinerary) await _viewModel.UpdateOfflineStatusAsync();
    }
    private async void OnMapClicked(object? sender, EventArgs e)
    {
        ShowDayMap();
        if (_viewModel.DayStops.Count == 0) await OpenNearbyAsync(_viewModel.NearbySelection());
    }

    private void ShowDayMap(DayGap? gap = null)
    {
        if (!_dayStripActive || !_viewModel.HasDaySelector) return;
        _viewModel.DismissDepartureCover();
        CloseNearby();
        FolderPanelView.Deactivate();
        FolderPanelView.IsVisible = false;
        ItineraryContent.IsVisible = true;
        AgendaRefresh.IsVisible = false;
        MapHost.IsVisible = true;
        if (_dayMap is null)
        {
            _dayMap = new DayMapPanel();
            _dayMap.NearbyRequested += OnNearbyRequested;
            MapHost.Add(_dayMap);
        }
        _dayMap.Reframe(gap);
        UpdateSectionButtons();
    }

    private async void OnReservationsClicked(object? sender, EventArgs e)
    {
        if (_openingReservations || !_dayStripActive) return;
        _viewModel.DismissDepartureCover();
        _openingReservations = true;
        try
        {
            var query = new ShellNavigationQueryParameters();
            if (_viewModel.SelectedDayFilter is { IsLocked: false } day) query["InitialDate"] = day.Date;
            await Shell.Current.GoToAsync(nameof(DocsPage), query);
        }
        finally { _openingReservations = false; }
    }

    private async void OnAssistantClicked(object? sender, EventArgs e)
    {
        if (_dayStripActive) await OpenAssistantAsync();
    }

    private Task OpenAssistantAsync() => !_viewModel.ShowAssistant ? Task.CompletedTask
        : _viewModel.SelectedDayFilter is { } day && !day.IsLocked
        ? Shell.Current.GoToAsync("assistant", new ShellNavigationQueryParameters { ["AgendaDate"] = day.Date })
        : Shell.Current.GoToAsync("assistant");

    private async void OnGapClicked(object? sender, EventArgs e)
    {
        if (sender is Button { BindingContext: AgendaRow { Gap: { } gap } })
            await OpenGapAsync(gap);
    }

    private async void OnAddToPeriodClicked(object? sender, EventArgs e)
    {
        if (_openingTodayDetail || sender is not Button { BindingContext: AgendaRow { AddPeriod: { } period } row }
            || !_viewModel.CanEditSelectedDay || !_viewModel.Timeline.Contains(row)
            || _viewModel.NearbySelection() is not { } selection) return;
        _openingTodayDetail = true;
        try
        {
            await OpenGapAsync(DayAgenda.OccupiedPeriod(selection.Date, period));
        }
        finally { _openingTodayDetail = false; }
    }

    private async Task OpenGapAsync(DayGap gap)
    {
        if (_viewModel.SelectedDayFilter is not { IsLocked: false } day
            || day.Date != DateOnly.FromDateTime(gap.Start)
            || !ScheduleViewModel.ContainsPeriod(_viewModel.Agenda, gap)) return;
        ShowDayMap(gap);
        await OpenNearbyAsync(_viewModel.NearbySelection(gap));
    }

    private async void OnStopMenuClicked(object? sender, EventArgs e)
    {
        if (_openingTodayDetail || sender is not Button { BindingContext: AgendaRow { Stop: { } stop } }
            || !_viewModel.IsVisibleStop(stop.Item)) return;
        var version = _appearanceVersion;
        _openingTodayDetail = true;
        try
        {
            var l = LocalizationResourceManager.Instance;
            var options = new List<string> { l["RevAgendaOpenMap"] };
            if (stop.HasDestination) options.Add(l["RevAgendaDirections"]);
            if (stop.IsNext && _viewModel.HasFocusDocument) options.Add(l["UxOpenDocument"]);
            if (_viewModel.CanEditSelectedDay && stop.Item.CanEditPersonalEvent)
            {
                options.Add(l["UXAuditEditEvent"]);
                options.Add(l["UXAuditRemovePlan"]);
            }
            var choice = await DisplayActionSheetAsync(stop.Item.Title, l["CommonCancel"], null, options.ToArray());
            if (version != _appearanceVersion || !_viewModel.IsVisibleStop(stop.Item)) return;
            if (choice == l["RevAgendaOpenMap"])
            {
                _viewModel.ActiveStopId = stop.Item.Id;
                OnMapClicked(this, EventArgs.Empty);
            }
            else if (choice == l["RevAgendaDirections"]) await _viewModel.DirectionsCommand.ExecuteAsync(stop.Item);
            else if (choice == l["UxOpenDocument"] && _viewModel.DayStops.Any(s => s.IsNext && s.Item.Id == stop.Item.Id))
                await _viewModel.OpenFocusDocumentCommand.ExecuteAsync(null);
            else if (_viewModel.CanEditSelectedDay && stop.Item.CanEditPersonalEvent)
            {
                var reservation = new TodayReservationViewModel(stop.Item);
                if (choice == l["UXAuditEditEvent"]) await _viewModel.EditPersonalItemCommand.ExecuteAsync(reservation);
                else if (choice == l["UXAuditRemovePlan"]) await _viewModel.DeletePersonalItemCommand.ExecuteAsync(reservation);
            }
        }
        finally { _openingTodayDetail = false; }
    }

    private Task ShowExpensesAsync()
    {
        var query = new ShellNavigationQueryParameters { ["ShowExpenses"] = true };
        if (_viewModel.SelectedDayFilter is { IsLocked: false } day) query["InitialDate"] = day.Date;
        return Shell.Current.GoToAsync("//main/journal", query);
    }

    private async Task ShowFolderAsync()
    {
        LeaveDayMap();
        ItineraryContent.IsVisible = false; FolderPanelView.IsVisible = true;
        UpdateSectionButtons();
        await FolderPanelView.ActivateAsync();
    }
    private void UpdateSectionButtons()
    {
        EditorialUi.SetSegmentSelected(ItinerarySectionButton, ItineraryContent.IsVisible && AgendaRefresh.IsVisible);
        EditorialUi.SetSegmentSelected(MapSectionButton, ItineraryContent.IsVisible && MapHost.IsVisible);
    }
    protected override bool OnBackButtonPressed()
    {
        if (_visitReceipt != null) { CloseVisitReceipt(); return true; }
        if (_nearbyVisit != null) { if (!_nearbyVisit.TryBack()) CloseNearbyVisit(); return true; }
        if (!FolderPanelView.IsVisible && !MapHost.IsVisible) return base.OnBackButtonPressed();
        OnItinerarySectionClicked(this, EventArgs.Empty); return true;
    }
    private readonly ScheduleViewModel _viewModel;
    private readonly ILogger<SchedulePage> _logger;
    private bool _isHandlingAppearance;
    private DateOnly? _initialDate;
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("InitialDate", out var value) && value is DateOnly date)
        {
            _returnToNearby = null;
            if (query.TryGetValue("PassContext", out var context))
            {
                if (context is not long version || !_viewModel.RememberPassDay(version, date)) return;
                _initialDate = null;
            }
            else _initialDate = date;
            _viewModel.DismissDepartureCover();
            var returningFromNearby = _nearbyVisit != null;
            CloseNearbyVisit();
            if (!AgendaRefresh.IsVisible || !ItineraryContent.IsVisible)
                OnItinerarySectionClicked(this, EventArgs.Empty);
            CloseVisitReceipt();
            if (query.TryGetValue(nameof(VisitReceipt), out var saved) && saved is VisitReceipt receipt
                && receipt.IsCurrent(MauiProgram.Services.GetRequiredService<AuthSessionService>()))
            {
                _visitReceipt = new VisitTimeSheet(receipt, CloseVisitReceipt) { ZIndex = 6 };
                Grid.SetRowSpan(_visitReceipt, 2);
                ScheduleRoot.Add(_visitReceipt);
            }
            if (returningFromNearby && _dayStripActive && !_isHandlingAppearance)
            {
                _isHandlingAppearance = true;
                Dispatcher.Dispatch(async () => await HandleAppearingAsync());
            }
        }
    }

    private IDispatcherTimer? _accessTimer;
    private ScheduleDayFilterViewModel? _centeredDay;
    private bool _dayStripActive;
    public double DayTileWidth => Math.Max(DayTileHeight * 0.94, (DayStrip.Width - 32) / 5);
    public double DayTileHeight { get; private set; } = 64;
    public ScheduleViewModel ViewModel => _viewModel;

    public SchedulePage()
        : this(
            MauiProgram.Services.GetRequiredService<ScheduleViewModel>(),
            MauiProgram.Services.GetRequiredService<ILogger<SchedulePage>>())
    {
    }

    public SchedulePage(
        ScheduleViewModel viewModel,
        ILogger<SchedulePage> logger)
    {
        var stopwatch = Stopwatch.StartNew();
        _viewModel = viewModel;
        _logger = logger;
        InitializeComponent();
        DayStrip.SizeChanged += (_, _) => OnPropertyChanged(nameof(DayTileWidth));
        UpdateSectionButtons();
#if ANDROID
        Platforms.Android.TopInsetCorrection.Observe(ScheduleRoot, ScheduleHeader);
#endif
        stopwatch.Stop();
        BindingContext = viewModel;

        _logger.LogInformation(
            "Schedule page initialized in {ElapsedMs}ms. HasLoaded={HasLoaded}.",
            stopwatch.Elapsed.TotalMilliseconds,
            _viewModel.HasLoaded);
    }

    protected override async void OnAppearing()
    {
        var version = ++_appearanceVersion;
        var returning = _returnToNearby;
        _returnToNearby = null;
        base.OnAppearing();
        UpdateSectionButtons();
        _dayStripActive = true;
        if (MapHost.IsVisible && ItineraryContent.IsVisible) _dayMap?.Reframe();
        UpdateDayStripMetrics();
        _viewModel.PropertyChanged -= OnSchedulePropertyChanged;
        _viewModel.PropertyChanged += OnSchedulePropertyChanged;
        var sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
        sessions.StateChanged -= OnShortcutAccessChanged;
        sessions.StateChanged += OnShortcutAccessChanged;
        CenterSelectedDay(animate: false);
        _viewModel.RefreshDayConfirmation();
        StartAccessTimer();
        if (FolderPanelView.IsVisible) { await FolderPanelView.ActivateAsync(); return; }

        if (_isHandlingAppearance)
        {
            return;
        }

        _isHandlingAppearance = true;
        StartAccessTimer();
        await Dispatcher.DispatchAsync(HandleAppearingAsync);
        if (version == _appearanceVersion && MapHost.IsVisible && ItineraryContent.IsVisible)
        {
            if (returning is not null) await OpenNearbyAsync(returning);
            else if (_viewModel.DayStops.Count == 0) await OpenNearbyAsync(_viewModel.NearbySelection());
        }
    }

    protected override void OnDisappearing()
    {
        _appearanceVersion++;
        _dayStripActive = false;
        _returnToNearby = _nearby?.Selection;
        CloseVisitReceipt();
        LeaveDayMap();
        _viewModel.DirectionsCommand.Cancel();
        _viewModel.OpenStayMapCommand.Cancel();
        _viewModel.PropertyChanged -= OnSchedulePropertyChanged;
        MauiProgram.Services.GetRequiredService<AuthSessionService>().StateChanged -= OnShortcutAccessChanged;
        _centeredDay = null;
        FolderPanelView.Deactivate();
        _viewModel.CancelLoading();
        _accessTimer?.Stop();
        base.OnDisappearing();
    }

    private void OnShortcutAccessChanged(object? sender, EventArgs e) =>
        Dispatcher.Dispatch(() =>
        {
            CheckVisitReceipt();
            _viewModel.RefreshAccessShortcuts();
        });

    private VisitTimeSheet? _visitReceipt;

    private void CheckVisitReceipt()
    {
        if (_visitReceipt?.Receipt is { } receipt &&
            !receipt.IsCurrent(MauiProgram.Services.GetRequiredService<AuthSessionService>()))
            CloseVisitReceipt();
    }

    private void CloseVisitReceipt()
    {
        if (_visitReceipt is not { } sheet) return;
        _visitReceipt = null;
        ScheduleRoot.Children.Remove(sheet);
    }

    private void StartAccessTimer()
    {
        _accessTimer ??= Dispatcher.CreateTimer();
        _accessTimer.Interval = TimeSpan.FromSeconds(1);
        _accessTimer.Tick -= OnAccessTimerTick;
        _accessTimer.Tick += OnAccessTimerTick;
        _viewModel.RefreshAccessState();
        _accessTimer.Start();
    }

    private void OnAccessTimerTick(object? sender, EventArgs e)
    {
        CheckVisitReceipt();
        if (_nearbyVisit?.BindingContext is ItineraryItemEditorViewModel editor && !editor.PlaceSessionCurrent && !editor.IsBusy)
            CloseNearbyVisit();
        if (!MobileDiagnosticsSettings.IsEnabled) { _viewModel.RefreshAccessState(); return; }
        var start = Stopwatch.GetTimestamp(); var allocated = GC.GetAllocatedBytesForCurrentThread();
        _viewModel.RefreshAccessState();
        ClientDiagnostics.Record("schedule_timer_measured", new() { ElapsedTicks = Stopwatch.GetTimestamp() - start,
            TickFrequency = Stopwatch.Frequency,
            ElapsedMs = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
            AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated });
    }

    private async Task HandleAppearingAsync()
    {
        var stopwatch = Stopwatch.StartNew();

        var sessionService = MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.AuthSessionService>();
        try
        {
            if (sessionService.IsBuilder && sessionService.RequiresTripSetup)
            {
                // Let Shell finish selecting the tab before opening the setup route.
                await Task.Yield();
                await TravelCompanion.Mobile.Services.BuilderSetupNavigation.OpenAsync();
                return;
            }

            if (_initialDate is null && !_viewModel.HasPendingPassDay && _viewModel.HasLoaded
                && !_viewModel.ShowTodayLoading
                && _viewModel.HasFreshVisibleData)
            {
                await _viewModel.RefreshFocusDocumentAsync();
                stopwatch.Stop();
                _logger.LogInformation(
                    "Schedule page appeared from warm state in {ElapsedMs}ms.",
                    stopwatch.Elapsed.TotalMilliseconds);
                return;
            }

            await _viewModel.LoadScheduleCommand.ExecuteAsync(null);
            if (_initialDate is { } date)
            {
                _initialDate = null;
                await _viewModel.SelectInitialDateAsync(date);
            }
            if (sessionService.IsBuilder && !sessionService.IsFreeMapPreview)
                await MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.ProductAnalyticsTracker>().TrackAsync("paid_trip_opened", "today");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Schedule appearance flow failed.");
            _viewModel.ErrorMessage = sessionService.RequiresTripSetup
                ? LocalizationResourceManager.Instance["UXAuditTripSetupError"]
                : LocalizationResourceManager.Instance["UXAuditScheduleLoadError"];
        }
        finally
        {
            await _viewModel.UpdateOfflineStatusAsync();
            _isHandlingAppearance = false;
            stopwatch.Stop();
            _logger.LogInformation(
                "Schedule page appeared after initial load in {ElapsedMs}ms. HasLoaded={HasLoaded}.",
                stopwatch.Elapsed.TotalMilliseconds,
                _viewModel.HasLoaded);
        }
    }

    private void OnDayStripLoaded(object? sender, EventArgs e)
    {
        UpdateDayStripMetrics();
        CenterSelectedDay(animate: false);
    }

    private void UpdateDayStripMetrics()
    {
#if ANDROID
        var textScale = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Resources?.Configuration?.FontScale ?? 1f;
        DayTileHeight = Math.Ceiling(64 * Math.Max(1, textScale));
        OnPropertyChanged(nameof(DayTileHeight));
        DayStrip.HeightRequest = DayTileHeight + 16;
        foreach (var day in _viewModel.DayFilters) day.UpdateTextScale(textScale);
#endif
    }

    private async void OnSchedulePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScheduleViewModel.SelectedDayFilter))
        {
            UpdateDayStripMetrics();
            CenterSelectedDay(animate: _centeredDay is not null);
            if (!_isHandlingAppearance && MapHost.IsVisible && _viewModel.DayStops.Count == 0 && _nearby is null)
                await OpenNearbyAsync(_viewModel.NearbySelection());
        }
    }

    private void CenterSelectedDay(bool animate)
    {
        var day = _viewModel.SelectedDayFilter;
        if (day is null || ReferenceEquals(day, _centeredDay)) return;
        var contextVersion = MauiProgram.Services.GetRequiredService<AuthSessionService>().ContextVersion;
        // Scroll is purely browsing. Only an explicit button activation selects
        // a day; neither the drag nor its momentum issues itinerary requests.
        Dispatcher.Dispatch(() =>
        {
            if (!_dayStripActive || !DayStrip.IsLoaded || !ReferenceEquals(day, _viewModel.SelectedDayFilter)
                || contextVersion != MauiProgram.Services.GetRequiredService<AuthSessionService>().ContextVersion)
                return;
            _centeredDay = day;
            DayStrip.ScrollTo(day, position: ScrollToPosition.Center, animate: animate);
        });
    }

    private async void OnDayClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: ScheduleDayFilterViewModel day }
            || ScheduleDayNavigation.ResolveChoice(_viewModel.DayFilters, day) is null) return;
        var session = MauiProgram.Services.GetRequiredService<AuthSessionService>();
        var contextVersion = session.ContextVersion;
        try
        {
            if (ReferenceEquals(day, _viewModel.SelectedDayFilter))
            {
                if (_viewModel.CanOpenStayMap) await _viewModel.OpenStayMapCommand.ExecuteAsync(null);
                return;
            }
            await _viewModel.SelectDayCommand.ExecuteAsync(day);
        }
        catch (OperationCanceledException)
        {
            // Another day selection or leaving the page cancels the old request.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not change the selected itinerary day.");
            if (contextVersion == session.ContextVersion)
                _viewModel.ErrorMessage = LocalizationResourceManager.Instance["UXAuditScheduleLoadError"];
        }
    }

    private async void OnItineraryMenuClicked(object? sender, EventArgs e)
    {
        if (_openingItineraryMenu || !_dayStripActive) return;
        var sessions = MauiProgram.Services.GetRequiredService<AuthSessionService>();
        var contextVersion = sessions.ContextVersion;
        var appearanceVersion = _appearanceVersion;
        _openingItineraryMenu = true;
        try
        {
            var resources = TravelCompanion.Mobile.Services.LocalizationResourceManager.Instance;
            var reviewDayLabel = resources["UXAuditReviewDay"];
            var reviewTripLabel = resources["ReviewTrip"];
            var downloadLabel = resources["DownloadTrip"];
            var shareLabel = resources["UXAuditShareItinerary"];
            var editLabel = resources["UXAuditEditItinerary"];
            var deleteLabel = resources["DeleteTripTitle"];
            var remindersLabel = resources["UXAuditReservationReminders"];
            var searchLabel = resources["TripSearchTitle"];
            var calendarLabel = resources["CalendarTitle"];
            var assistantLabel = resources["TabAssistant"];
            var actions = new List<string>
            {
                resources["UXAuditFolderSection"],
                resources["UXAuditExpensesSection"],
                searchLabel,
                reviewDayLabel,
                reviewTripLabel,
                downloadLabel
            };
            var extras = TripExtras.For(sessions);
            if (_viewModel.ShowAssistant) actions.Insert(0, assistantLabel);
            if (extras.Calendar) actions.Insert(2, calendarLabel);
            if (extras.ShareItinerary) actions.Add(shareLabel);
            actions.Add(remindersLabel);
            if (_viewModel.CanManageItinerary)
            {
                actions.Insert(0, editLabel);
                actions.Add(deleteLabel);
            }
            var action = await DisplayActionSheetAsync(
                resources["UXAuditItineraryMenuTitle"],
                resources["CommonCancel"],
                null,
                actions.ToArray());
            if (!sessions.HasSession || contextVersion != sessions.ContextVersion
                || appearanceVersion != _appearanceVersion || Shell.Current.CurrentPage != this) return;
            if ((action == editLabel || action == deleteLabel) && !_viewModel.CanManageItinerary) return;
            if (action == assistantLabel)
                await OpenAssistantAsync();
            else if (action == resources["UXAuditFolderSection"]) await ShowFolderAsync();
            else if (action == resources["UXAuditExpensesSection"]) await ShowExpensesAsync();
            else if (action == searchLabel)
                await Navigation.PushModalAsync(new TripSearchPage());
            else if (action == calendarLabel && TripExtras.For(sessions).Calendar)
                await Navigation.PushModalAsync(new TripCalendarPage());
            else if (action == reviewDayLabel)
                await _viewModel.ReviewSelectedDayCommand.ExecuteAsync(null);
            else if (action == reviewTripLabel)
                await _viewModel.ReviewTripCommand.ExecuteAsync(null);
            else if (action == editLabel)
            {
                await _viewModel.EditItineraryCommand.ExecuteAsync(null);
            }
            else if (action == deleteLabel)
            {
                await _viewModel.DeleteItineraryCommand.ExecuteAsync(null);
            }
            else if (action == downloadLabel)
            {
                await _viewModel.DownloadOfflineCommand.ExecuteAsync(null);
            }
            else if (action == shareLabel && TripExtras.For(sessions).ShareItinerary)
            {
                await _viewModel.ShareItineraryCommand.ExecuteAsync(null);
            }
            else if (action == remindersLabel)
                await MauiProgram.Services.GetRequiredService<TravelCompanion.Mobile.Services.ReservationReminderService>().ConfigureAsync();
        }
        finally { _openingItineraryMenu = false; }
    }

    private async void OnTodayLocationOpenClicked(object? sender, EventArgs e)
    {
        if (_openingTodayDetail || sender is not Button { BindingContext: TodayLocationViewModel location }) return;
        _openingTodayDetail = true;
        try { await _viewModel.OpenRecommendationCommand.ExecuteAsync(location.Recommendation); }
        finally { _openingTodayDetail = false; }
    }

    private async void OnTodayLocationVisitedClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is TodayLocationViewModel location)
        {
            await _viewModel.MarkLocationVisitedCommand.ExecuteAsync(location);
        }
    }

    private async void OnTodayLocationDismissClicked(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is TodayLocationViewModel location)
        {
            await _viewModel.DismissLocationCommand.ExecuteAsync(location);
        }
    }

}
