using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class TravelChatViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    ILocationService locationService,
    MobileBootstrapStore bootstrapStore,
    BuilderTripStore builderTripStore,
    OfflineSyncCoordinator syncCoordinator,
    PendingItineraryActionStore pendingItineraryActionStore,
    ProductAnalyticsTracker analytics) : ViewModelBase, ISessionStateResettable
{
    private static readonly TimeSpan TravelChatNetworkTimeout = TimeSpan.FromSeconds(20);
    private const string PreferenceCacheKeyPrefix = "travel-assistant-preferences-v1-";
    private static readonly JsonSerializerOptions PreferenceJsonOptions = new(JsonSerializerDefaults.Web);
    private string? _conversationId;
    private string? _lastIntent;
    private string? _lastFailedMessage;
    private bool _isLocalizationSubscribed;
    private string _messageText = string.Empty;
    private DateTime _planningDate = DateTime.Today;
    private string? _city;
    private BuilderTripSetupDto? _assistantSetup;
    private bool _hasLoadedContext;
    private string? _missingContextMessage;
    private string? _missingContextField;
    private AssistantRequestScope? _assistantOperation;
    private TravelChatRequest? _pendingRetryRequest;
    private string? _pendingRetryMessage;
    private string? _pendingRetryInput;
    private int _assistantPageOperationVersion;
    private GuidedPlanCriteriaDto? _guidedCriteria;
    private GuidedTravelActionDto? _pendingGuidedAction;
    private TravelChatCardViewModel? _pendingReplacementCard;
    private string _guidedStep = "category";
    private string _guidedQuestionText = Resource("AssistantGuidedCategoryQuestion");
    private bool _hasGuidedQuestion = true;
    private bool _isFreeTextVisible;
    private bool _isSecondaryMenuVisible;
    private bool _isFullDayFlow;
    private bool _isFullDayProgressActive;
    private int? _adaptationRevision;
    private Guid? _adaptationTripId;
    private readonly HashSet<TravelChatCardViewModel> _adaptationCards = [];
    private readonly HashSet<TravelChatCardViewModel> _personalizedCards = [];
    private string? _personalizationRequestKey;
    private Guid _personalizationOperationId;
    private string? _personalizationOptionId;
    private bool _guidedPreferencesDirty;
    private Guid? _loadedPreferenceUserId;
    private TravelPreferenceProfileDto? _cachedPreferenceProfile;
    private readonly Stack<string> _guidedHistory = new();
    private readonly HashSet<string> _selectedCategories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedBudgets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _selectedWalkingMinutes = [];

    public ObservableCollection<TravelChatMessageViewModel> Messages { get; } = [];
    public ObservableCollection<string> SuggestedReplies { get; } =
    [
        Resource("AssistantPlanFood"),
        Resource("AssistantPlanRelax"),
        Resource("AssistantRecommendNearby"),
        Resource("AssistantViewPreferences")
    ];
    public ObservableCollection<string> MissingContextSuggestions { get; } = [];
    public ObservableCollection<TravelChatGuidedOptionViewModel> GuidedOptions { get; } =
        new(CreateCategoryOptions(includeContinue: true));
    public ObservableCollection<TravelChatGuidedOptionViewModel> SecondaryMenuOptions { get; } =
        new(CreateSecondaryMenuOptions());
    public bool CanEditItinerary => sessionService.CanEditItinerary;
    public bool CanPlanItinerary => sessionService.IsBuilder && sessionService.CanEditItinerary
        && sessionService.CurrentTripId.HasValue && !sessionService.RequiresTripSetup;
    public string AssistantEyebrow => Resource("AssistantEyebrow");
    public string AssistantTitle => Resource("AssistantTitle");
    public string EmptyStateTitle => Resource("AssistantEmptyTitle");
    public string EmptyStateSubtitle => Resource("AssistantEmptySubtitle");
    public string MessagePlaceholder => Resource("AssistantMessagePlaceholder");
    public string SendButtonText => Resource("AssistantSend");
    public string GuidedQuestionText
    {
        get => _guidedQuestionText;
        private set => SetProperty(ref _guidedQuestionText, value);
    }
    public bool HasGuidedQuestion
    {
        get => _hasGuidedQuestion;
        private set
        {
            if (SetProperty(ref _hasGuidedQuestion, value))
            {
                OnPropertyChanged(nameof(ShowConversationList));
                OnPropertyChanged(nameof(ShowEmptyState));
            }
        }
    }
    public bool IsFreeTextVisible
    {
        get => _isFreeTextVisible;
        private set => SetProperty(ref _isFreeTextVisible, value);
    }
    public bool IsSecondaryMenuVisible
    {
        get => _isSecondaryMenuVisible;
        private set => SetProperty(ref _isSecondaryMenuVisible, value);
    }
    public bool CanGoBack => _guidedHistory.Count > 0;
    public bool CanRestartGuided => _guidedCriteria is not null
        || _guidedHistory.Count > 0
        || !string.Equals(_guidedStep, "category", StringComparison.Ordinal);
    public string BackText => Resource("AssistantGuidedBack");
    public string RestartText => Resource("AssistantGuidedRestart");
    public string WriteRequestText => Resource("AssistantGuidedWriteRequest");
    public string MenuText => Resource("AssistantGuidedMenu");

    public string MessageText
    {
        get => _messageText;
        set
        {
            if (SetProperty(ref _messageText, value))
            {
                SendMessageCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public DateTime PlanningDate
    {
        get => _planningDate;
        set
        {
            if (_planningDate.Date != value.Date)
            {
                _assistantOperation?.Cancel();
                if (_assistantOperation is not null) IsBusy = false;
                _pendingRetryRequest = null;
            }
            if (SetProperty(ref _planningDate, value)) { RefreshAssistantContext(); RefreshFreeTimeWindow(); }
        }
    }

    public string? City
    {
        get => _city;
        set { if (SetProperty(ref _city, value)) RefreshAssistantContext(); }
    }

    public string? MissingContextMessage
    {
        get => _missingContextMessage;
        private set
        {
            if (SetProperty(ref _missingContextMessage, value))
            {
                OnPropertyChanged(nameof(HasMissingContext));
            }
        }
    }

    public string? MissingContextField
    {
        get => _missingContextField;
        private set => SetProperty(ref _missingContextField, value);
    }

    public bool HasMissingContext => !string.IsNullOrWhiteSpace(MissingContextMessage);
    public bool HasMessages => Messages.Count > 0;
    public bool ShowConversationList => HasMessages || HasGuidedQuestion;
    public bool ShowEmptyState => !HasMessages && !HasGuidedQuestion && !IsBusy;
    public bool ShowGlobalLoading => IsBusy && !_isFullDayProgressActive;

    internal void RefreshAssistantAccess()
    {
        if (!sessionService.CanUseAssistant
            || (_loadedPreferenceUserId.HasValue && _loadedPreferenceUserId != sessionService.CurrentUserId)
            || (_assistantSchedule is { } schedule && schedule.TripId != sessionService.CurrentTripId))
            ResetForNewSession();
        OnPropertyChanged(nameof(CanPlanItinerary));
        OnPropertyChanged(nameof(CanEditItinerary));
        OnPropertyChanged(nameof(CanSubmitQuickSearch));
        OnPropertyChanged(nameof(FreeTimeSurpriseHelp));
        SendMessageCommand.NotifyCanExecuteChanged();
        RefreshAssistantContext();
        CheckAssistantAccess();
    }

    public async Task LoadContextAsync()
    {
        RefreshAssistantAccess();
        if (!sessionService.CanUseAssistant) return;
        var contextVersion = sessionService.ContextVersion;
        var pageVersion = _assistantPageOperationVersion;
        bool IsCurrent() => contextVersion == sessionService.ContextVersion && pageVersion == _assistantPageOperationVersion
            && sessionService.CanUseAssistant;
        async Task ReadSetupAsync(string token, CancellationToken ct)
        {
            if (!CanPlanItinerary) { _assistantSetup = null; return; }
            var setup = await builderTripStore.GetAsync(token, cancellationToken: ct);
            if (IsCurrent() && !ct.IsCancellationRequested)
                _assistantSetup = setup?.TripId == sessionService.CurrentTripId ? setup : null;
        }
        EnsureLocalizationSubscription();
        ApplyCachedPreferencesForCurrentUser();
        if (_hasLoadedContext)
        {
            if (CurrentPreferenceProfile is null || CanPlanItinerary)
            {
                var token = await sessionService.GetTokenAsync();
                if (!IsCurrent()) return;
                if (!string.IsNullOrWhiteSpace(token))
                {
                    await ReadSetupAsync(token, CancellationToken.None);
                    if (!IsCurrent()) return;
                    if (CurrentPreferenceProfile is null)
                        await RefreshPreferenceProfileAsync(token, CancellationToken.None);
                }
            }
            var cached = await bootstrapStore.GetCachedAsync();
            if (!IsCurrent()) return;
            if (cached is not null)
            {
                ApplyPlanningContext(cached.Value.Schedule);
                MarkLastUpdated(cached.SavedAt);
            }
            return;
        }

        await LoadAsync(async ct =>
        {
            var token = await sessionService.GetTokenAsync();
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            if (string.IsNullOrWhiteSpace(token))
            {
                sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }

            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: ct);
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            if (cached is not null)
            {
                ApplyPlanningContext(cached.Value.Schedule);
                MarkLastUpdated(cached.SavedAt);
                StatusMessage = null;

                // Yield after applying local state so the cached itinerary can render
                // before network synchronization starts.
                await Task.Yield();
                ct.ThrowIfCancellationRequested();
                if (!IsCurrent()) return;
            }

            await ReadSetupAsync(token, ct);
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            if (_assistantSetup is not null && !_isFullDayFlow && !_isFreeTimeSearch)
                City = PlanningCity(DateOnly.FromDateTime(PlanningDate));
            await RefreshPreferenceProfileAsync(token, ct);
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;
            await ReplayPendingMutationsAsync(token, ct);
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent()) return;

            if (cached is not null)
            {
                if (bootstrapStore.HasFreshSnapshot())
                {
                    StatusMessage = null;
                    _hasLoadedContext = true;
                    return;
                }
            }

            try
            {
                var result = await bootstrapStore.RefreshResultAsync(token, cancellationToken: ct);
                ct.ThrowIfCancellationRequested();
                if (!IsCurrent()) return;
                if (result.IsUnauthorized)
                {
                    sessionService.Clear();
                    await Shell.Current.GoToAsync("//login");
                    return;
                }
                var bootstrap = result.Value;
                if (bootstrap is null)
                {
                    StatusMessage = cached is null
                        ? Resource("AssistantOfflineStatusNoCache")
                        : null;
                    _hasLoadedContext = true;
                    return;
                }

                ApplyPlanningContext(bootstrap.Schedule);
                MarkLastUpdated(DateTimeOffset.UtcNow);
                StatusMessage = null;
                _hasLoadedContext = true;
            }
            catch (Exception ex) when (cached is not null || IsTransientNetworkException(ex))
            {
                ct.ThrowIfCancellationRequested();
                if (!IsCurrent()) return;
                if (cached is null)
                {
                    StatusMessage = Resource("AssistantOfflineStatusNoCache");
                    _hasLoadedContext = true;
                    return;
                }

                StatusMessage = null;
                _hasLoadedContext = true;
            }
        });
    }

    public async Task RequestDayAlternativeAsync(DateOnly date, string? city, string? reviewSummary)
    {
        if (IsBusy)
        {
            return;
        }
        SetAssistantSurface("conversation");
        _adaptationRevision = null;
        _adaptationTripId = null;
        _adaptationCards.Clear();
        _personalizedCards.Clear();
        _personalizationRequestKey = null;

        if (!sessionService.CanEditItinerary)
        {
            await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today, limitReached: true);
            return;
        }
        PlanningDate = date.ToDateTime(TimeOnly.MinValue);
        if (!string.IsNullOrWhiteSpace(city))
        {
            City = city;
        }

        _isFullDayFlow = true;
        Messages.Clear();
        OnMessagesChanged();
        _guidedCriteria = null;
        _pendingGuidedAction = null;
        _pendingReplacementCard = null;
        _guidedHistory.Clear();
        ClearGuidedSelections();
        MessageText = string.Empty;
        ErrorMessage = null;
        StatusMessage = null;
        ClearMissingContext();
        IsFreeTextVisible = false;
        IsSecondaryMenuVisible = false;
        HasGuidedQuestion = false;
        await analytics.TrackAsync("day_improvement_requested", "schedule", tripId: sessionService.CurrentTripId);
        await RunDayPlanAsync(new GuidedTravelActionDto(GuidedTravelActions.FullDay, Guid.NewGuid().ToString("N")));
    }

    public async Task RequestDayAdaptationAsync(DateOnly date, string? city, string reason, int? delayMinutes)
    {
        SetAssistantSurface("conversation");
        if (IsBusy) return;
        var contextVersion = sessionService.ContextVersion;
        if (!sessionService.CanEditItinerary || sessionService.IsFreeMapPreview)
        {
            pendingItineraryActionStore.SetAdaptation(date, city, reason, delayMinutes);
            await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today);
            return;
        }
        var cached = await bootstrapStore.GetCachedAsync();
        if (contextVersion != sessionService.ContextVersion) return;
        if (cached?.Value.Schedule is not { } schedule)
        {
            ErrorMessage = "Actualizá el itinerario antes de adaptar el día.";
            return;
        }
        _adaptationRevision = schedule.Revision;
        _adaptationTripId = schedule.TripId;
        _adaptationCards.Clear();
        _personalizedCards.Clear();
        _personalizationRequestKey = null;
        await analytics.TrackAsync("adaptation_requested", reason, tripId: schedule.TripId);
        PlanningDate = date.ToDateTime(TimeOnly.MinValue);
        City = city;
        _isFullDayFlow = true;
        Messages.Clear();
        OnMessagesChanged();
        await RunDayPlanAsync(new GuidedTravelActionDto(GuidedTravelActions.FullDay, Guid.NewGuid().ToString("N"))
        {
            AdaptationReason = reason,
            DelayMinutes = delayMinutes,
            ExpectedRevision = schedule.Revision,
            TripId = schedule.TripId
        });
    }

    public async Task RequestPersonalizedDayAsync(DateOnly date, string? city, GuidedPlanCriteriaDto criteria)
    {
        SetAssistantSurface("conversation");
        if (IsBusy) return;
        if (!sessionService.CanEditItinerary)
        {
            pendingItineraryActionStore.SetPersonalization(date, city, criteria);
            await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today);
            return;
        }
        var cached = await bootstrapStore.GetCachedAsync();
        if (cached?.Value.Schedule is not { } schedule || schedule.TripId != sessionService.CurrentTripId)
        {
            ErrorMessage = "Actualizá el itinerario antes de personalizar el día.";
            return;
        }
        _adaptationRevision = schedule.Revision;
        _adaptationTripId = schedule.TripId;
        _adaptationCards.Clear();
        _personalizedCards.Clear();
        var requestKey = $"{schedule.TripId}:{schedule.Revision}:{date}:{city}:{JsonSerializer.Serialize(criteria, PreferenceJsonOptions)}";
        if (_personalizationRequestKey != requestKey)
        {
            _personalizationRequestKey = requestKey;
            _personalizationOperationId = Guid.NewGuid();
            _personalizationOptionId = Guid.NewGuid().ToString("N");
        }
        PlanningDate = date.ToDateTime(TimeOnly.MinValue);
        City = city;
        _isFullDayFlow = true;
        Messages.Clear();
        OnMessagesChanged();
        await RunDayPlanAsync(new GuidedTravelActionDto(GuidedTravelActions.FullDay, _personalizationOptionId)
        {
            PlanningMode = "personalized", ExpectedRevision = schedule.Revision, TripId = schedule.TripId
        }, criteria: criteria, operationId: _personalizationOperationId);
    }

    public void ResetForNewSession()
    {
        CancelActiveOperations();
        ResetLoadState();
        _pendingRetryRequest = null;
        _pendingRetryMessage = null;
        _pendingRetryInput = null;
        _assistantSchedule = null;
        _assistantSetup = null;
        _isFreeTimeSearch = false;
        ResetFreeTimeState();
        _conversationId = null;
        _adaptationRevision = null;
        _adaptationTripId = null;
        _adaptationCards.Clear();
        _personalizedCards.Clear();
        _personalizationRequestKey = null;
        _lastIntent = null;
        _lastFailedMessage = null;
        _hasLoadedContext = false;
        _loadedPreferenceUserId = null;
        _cachedPreferenceProfile = null;
        _guidedPreferencesDirty = false;
        MessageText = string.Empty;
        PlanningDate = DateTime.Today;
        City = null;
        Messages.Clear();
        ProposalRows.Clear();
        _proposalCards.Clear();
        _proposalMessage = string.Empty;
        _proposalIsQuickSearch = false;
        OnPropertyChanged(nameof(ProposalMessage));
        _proposalTripId = null;
        _proposalRevision = null;
        _pendingProposalSaveRecommendationId = null;
        _assistantDateSelectedByTraveler = false;
        _quickSearchSubmission = false;
        SelectedDetailCard = null;
        _assistantHistory.Clear();
        SetAssistantSurface("home", remember: false);
        ResetDefaultSuggestedReplies();
        ClearMissingContext();
        RestartGuidedFlow();
        OnMessagesChanged();
    }

    [RelayCommand]
    private async Task SelectGuidedOptionAsync(TravelChatGuidedOptionViewModel? option)
    {
        if (option is null || IsBusy)
        {
            return;
        }

        var id = option.Id;
        if (id == "category.continue")
        {
            if (_selectedCategories.Count == 0) return;
            UpdateGuidedCriteriaFromSelections();
            ShowGuidedStep("budget", Resource("AssistantGuidedBudgetQuestion"), CreateBudgetOptions());
            return;
        }

        if (id.StartsWith("category.", StringComparison.Ordinal))
        {
            var category = id["category.".Length..];
            if (!GuidedTravelCategories.IsValid(category))
            {
                return;
            }

            ToggleSelection(_selectedCategories, category);
            _guidedPreferencesDirty = true;
            UpdateGuidedCriteriaFromSelections();
            RefreshGuidedSelectionState();
            return;
        }

        switch (id)
        {
            case "priority.budget":
                _guidedCriteria = _guidedCriteria! with { Priority = GuidedTravelPriorities.Budget };
                ShowGuidedStep("budget", Resource("AssistantGuidedBudgetQuestion"), CreateBudgetOptions());
                return;
            case "priority.distance":
                _guidedCriteria = _guidedCriteria! with { Priority = GuidedTravelPriorities.Distance };
                ShowGuidedStep("distance", Resource("AssistantGuidedDistanceQuestion"), CreateDistanceOptions());
                return;
            case "priority.duration":
                _guidedCriteria = _guidedCriteria! with { Priority = GuidedTravelPriorities.Duration };
                ShowGuidedStep("duration", Resource("AssistantGuidedDurationQuestion"), CreateDurationOptions());
                return;
            case "priority.direct":
                _guidedCriteria = _guidedCriteria! with { Priority = GuidedTravelPriorities.Direct };
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "budget.low":
            case "budget.medium":
            case "budget.high":
                ToggleSelection(_selectedBudgets, id["budget.".Length..]);
                _guidedPreferencesDirty = true;
                UpdateGuidedCriteriaFromSelections();
                RefreshGuidedSelectionState();
                return;
            case "budget.continue":
                if (_selectedBudgets.Count == 0) return;
                UpdateGuidedCriteriaFromSelections();
                ShowGuidedStep("distance", Resource("AssistantGuidedDistanceQuestion"), CreateDistanceOptions());
                return;
            case "distance.15":
            case "distance.30":
                _selectedWalkingMinutes.Remove(0);
                var minutes = int.Parse(id["distance.".Length..], CultureInfo.InvariantCulture);
                if (!_selectedWalkingMinutes.Add(minutes)) _selectedWalkingMinutes.Remove(minutes);
                _guidedPreferencesDirty = true;
                UpdateGuidedCriteriaFromSelections();
                RefreshGuidedSelectionState();
                return;
            case "distance.continue":
                if (_selectedWalkingMinutes.Count == 0) return;
                UpdateGuidedCriteriaFromSelections();
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "distance.none":
                _selectedWalkingMinutes.Clear();
                _selectedWalkingMinutes.Add(0);
                _guidedPreferencesDirty = true;
                UpdateGuidedCriteriaFromSelections();
                RefreshGuidedSelectionState();
                return;
            case "location.skip":
                _selectedWalkingMinutes.Clear();
                _selectedWalkingMinutes.Add(0);
                _guidedPreferencesDirty = true;
                UpdateGuidedCriteriaFromSelections();
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "location.retry":
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "offline.retry":
                await SendMessageAsync();
                return;
            case "duration.60":
            case "duration.120":
                _guidedCriteria = _guidedCriteria! with { MaxDurationMinutes = int.Parse(id["duration.".Length..], CultureInfo.InvariantCulture) };
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "duration.none":
                _guidedCriteria = _guidedCriteria! with { MaxDurationMinutes = null, Priority = GuidedTravelPriorities.Direct };
                await SendGuidedPlanAsync(alternative: false);
                return;
            case "adjust.category":
                ShowGuidedStep("category", Resource("AssistantGuidedCategoryQuestion"), CreateCategoryOptions(includeContinue: true));
                return;
            case "adjust.budget":
                ShowGuidedStep("budget", Resource("AssistantGuidedBudgetQuestion"), CreateBudgetOptions());
                return;
            case "adjust.distance":
                ShowGuidedStep("distance", Resource("AssistantGuidedDistanceQuestion"), CreateDistanceOptions());
                return;
            case "adjust.duration":
                ShowGuidedStep("duration", Resource("AssistantGuidedDurationQuestion"), CreateDurationOptions());
                return;
            case "menu.schedule":
                IsSecondaryMenuVisible = false;
                await SendActionMessageAsync(Resource("AssistantViewSchedule"));
                return;
            case "menu.preferences":
                IsSecondaryMenuVisible = false;
                await SendActionMessageAsync(Resource("AssistantViewPreferences"));
                return;
            case "menu.help":
                IsSecondaryMenuVisible = false;
                await SendActionMessageAsync(Resource("AssistantHelpCapabilities"));
                return;
        }
    }

    [RelayCommand]
    private void GoBackGuided()
    {
        if (_guidedHistory.Count == 0)
        {
            return;
        }

        ShowGuidedStepById(_guidedHistory.Pop(), addHistory: false);
    }

    [RelayCommand]
    private void RestartGuided() => RestartGuidedFlow();

    [RelayCommand]
    private void ToggleFreeText()
    {
        _pendingGuidedAction = null;
        _pendingReplacementCard = null;
        IsFreeTextVisible = !IsFreeTextVisible;
    }

    [RelayCommand]
    private void ToggleSecondaryMenu() => IsSecondaryMenuVisible = !IsSecondaryMenuVisible;

    [RelayCommand]
    private void AdjustGuidedPlan()
    {
        if (_guidedCriteria is null)
        {
            RestartGuidedFlow();
            return;
        }

        ShowGuidedStep("adjust", Resource("AssistantGuidedAdjustQuestion"), CreateAdjustOptions());
    }

    [RelayCommand(CanExecute = nameof(CanSendMessage))]
    private async Task SendMessageAsync()
    {
        if (IsBusy || !CheckAssistantAccess())
        {
            return;
        }

        var message = MessageText.Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var activeRequest = BeginAssistantOperation();
        var city = City;
        var locale = CultureInfo.CurrentUICulture.Name;
        var guidedAction = _pendingGuidedAction;
        var guidedCriteria = _guidedCriteria;
        var conversationId = _conversationId;
        var replacementCard = _pendingReplacementCard;
        var retryInput = JsonSerializer.Serialize(new { city, locale, guidedAction, guidedCriteria }, PreferenceJsonOptions);
        TravelChatMessageViewModel? fullDayProgressMessage = null;
        try
        {
            var token = await activeRequest.AwaitAsync(_ => sessionService.GetTokenAsync());
            if (!CheckAssistantAccess()) return;
            if (string.IsNullOrWhiteSpace(token))
            {
                sessionService.Clear();
                await Shell.Current.GoToAsync("//login");
                return;
            }
            var isGuidedSubmission = guidedAction is not null;
            var isFullDaySubmission = guidedAction?.Action == GuidedTravelActions.FullDay;
            if (isFullDaySubmission && !sessionService.CanEditItinerary)
            {
                await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today, limitReached: true);
                return;
            }
            var isTargetedReplacement = replacementCard is not null
                && guidedAction?.Action == GuidedTravelActions.Alternative;
            _isFullDayProgressActive = isFullDaySubmission;
            OnPropertyChanged(nameof(ShowGlobalLoading));
            IsBusy = true;
            ErrorMessage = null;
            StatusMessage = null;
            ClearMissingContext();
            MessageText = string.Empty;
            if (isGuidedSubmission && !isTargetedReplacement)
            {
                Messages.Clear();
                HasGuidedQuestion = false;
                if (isFullDaySubmission)
                {
                    fullDayProgressMessage = new TravelChatMessageViewModel(
                        Resource("AssistantFullDayPreparing"),
                        isFromUser: false,
                        isProgressMessage: true,
                        isLoading: true);
                    Messages.Add(fullDayProgressMessage);
                }
            }
            else
            {
                Messages.Add(new TravelChatMessageViewModel(message, isFromUser: true));
            }
            OnMessagesChanged();
            var retry = _pendingRetryRequest is not null && _pendingRetryMessage == message
                && _pendingRetryRequest.Date == activeRequest.Date && _pendingRetryInput == retryInput;
            var currentLocation = retry ? _pendingRetryRequest!.CurrentLocation
                : ((guidedAction is not null && guidedCriteria?.MaxWalkingMinutes is not null) || ShouldAttachLocation(message))
                    ? await activeRequest.AwaitAsync(ct => locationService.GetCurrentLocationIfGrantedAsync(ct)) : null;
            if (!CheckAssistantAccess()) return;
            if (guidedCriteria?.WindowStartsAtLocal is not null && currentLocation is null)
                guidedCriteria = guidedCriteria with { MaxWalkingMinutes = null, WalkingMinuteOptions = [] };
            var outbound = retry ? _pendingRetryRequest! : new TravelChatRequest(
                message, conversationId, city, activeRequest.Date, currentLocation, locale,
                guidedAction, guidedAction is null ? null : guidedCriteria, Guid.NewGuid());
            _pendingRetryRequest = outbound;
            _pendingRetryMessage = message;
            _pendingRetryInput = retryInput;
            activeRequest.SetNetworkTimeout(TravelChatNetworkTimeout);
            var response = await activeRequest.AwaitAsync(ct => apiClient.SendTravelChatAsync(token, outbound, ct));
            if (!CheckAssistantAccess()) return;

            if (response is null)
            {
                RemoveProgressMessage(fullDayProgressMessage);
                await ApplyChatOfflineFallbackAsync(message, activeRequest);
                return;
            }

            _pendingRetryRequest = null;
            _pendingRetryMessage = null;
            _lastFailedMessage = null;
            if (response.TrialAccess is not null)
            {
                sessionService.ApplyTrialAccess(response.TrialAccess);
                RefreshAssistantContext();
            }
            _conversationId = response.ConversationId;
            _lastIntent = response.Intent;
            _guidedCriteria = response.Criteria ?? _guidedCriteria;
            _pendingGuidedAction = null;
            _pendingReplacementCard = null;
            var cards = (response.Cards ?? [])
                .Select(card => new TravelChatCardViewModel(card))
                .ToList();
            foreach (var card in cards) card.PlanningDate = activeRequest.Date;
            var wasQuickSearch = _quickSearchSubmission;
            var showQuickSearchProposal = wasQuickSearch && response.MissingContext is null && cards.Count > 0;
            _quickSearchSubmission = false;
            var responseMessage = response.Message;
            if (isFullDaySubmission && response.MissingContext is null && cards.Count > 0)
            {
                fullDayProgressMessage ??= new TravelChatMessageViewModel(
                    Resource("AssistantFullDayPreparing"),
                    isFromUser: false,
                    isProgressMessage: true,
                    isLoading: true);
                if (!Messages.Contains(fullDayProgressMessage))
                {
                    Messages.Add(fullDayProgressMessage);
                }

                var processedCardCount = Math.Min(cards.Count, 5);
                for (var index = 0; index < processedCardCount; index++)
                {
                    cards[index].PlanningDate = activeRequest.Date;
                    await PublishFullDayCardAsync(fullDayProgressMessage, cards[index], index + 1, processedCardCount, activeRequest);
                    activeRequest.Verify();
                }
                responseMessage = response.Message;
                fullDayProgressMessage.UpdateProgress(responseMessage, isLoading: false);
                if (!sessionService.CanEditItinerary)
                {
                    await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today, limitReached: true);
                    return;
                }
            }
            else if (isFullDaySubmission)
            {
                RemoveProgressMessage(fullDayProgressMessage);
            }
            if (isTargetedReplacement && replacementCard is not null)
            {
                var replacement = cards.FirstOrDefault();
                var containingMessage = Messages.FirstOrDefault(item => item.Cards.Contains(replacementCard));
                if (replacement is not null)
                {
                    containingMessage?.ReplaceCard(replacementCard, replacement);
                }

                StatusMessage = response.Message;
            }
            else if ((!isFullDaySubmission || cards.Count == 0) && !DuplicatesMissingContext(response))
            {
                Messages.Add(new TravelChatMessageViewModel(responseMessage, isFromUser: false, cards));
            }
            SuggestedReplies.Clear();
            foreach (var reply in response.SuggestedReplies ?? [])
            {
                SuggestedReplies.Add(reply);
            }

            ApplyMissingContext(response.MissingContext);
            if (showQuickSearchProposal)
                await ShowAssistantProposalAsync(cards, Resource("AssistantSearchProposalIntro"),
                    isQuickSearch: true, operation: activeRequest);
            else if (wasQuickSearch)
            {
                RestoreAssistantSearch();
                StatusMessage = response.Message;
                if (response.MissingContext?.Field == "upgrade")
                    await PaywallNavigation.OpenAsync(PaywallEntryPoint.Assistant, limitReached: true);
            }
            if (isFullDaySubmission && response.MissingContext?.Field == "upgrade")
            {
                await PaywallNavigation.OpenAsync(PaywallEntryPoint.Today, limitReached: true);
                return;
            }
            if (!isFullDaySubmission && !wasQuickSearch && response.MissingContext?.Field == "upgrade")
            {
                await PaywallNavigation.OpenAsync(PaywallEntryPoint.Assistant, limitReached: true);
                return;
            }
            if (response.MissingContext is not null
                && !string.Equals(response.MissingContext.Field, "preferences", StringComparison.OrdinalIgnoreCase))
            {
                HasGuidedQuestion = false;
            }
            else
            {
                ApplyGuidedQuestion(response.GuidedQuestion);
            }
            if (response.GuidedQuestion is null && cards.Count > 0)
            {
                HasGuidedQuestion = false;
            }
            OnMessagesChanged();
        }
        catch (OperationCanceledException) when (activeRequest.ExplicitlyCancelled || !activeRequest.HasCurrentContext)
        {
            if (ReferenceEquals(_assistantOperation, activeRequest) && activeRequest.HasCurrentContext)
            {
                RemoveProgressMessage(fullDayProgressMessage);
                if (string.IsNullOrWhiteSpace(MessageText)) MessageText = message;
                StatusMessage = Resource("AssistantRequestCancelled");
            }
        }
        catch (Exception ex) when (IsTransientNetworkException(ex))
        {
            if (ReferenceEquals(_assistantOperation, activeRequest) && activeRequest.HasCurrentContext)
            {
                RemoveProgressMessage(fullDayProgressMessage);
                await ApplyChatOfflineFallbackAsync(message, activeRequest);
            }
        }
        catch (Exception)
        {
            if (ReferenceEquals(_assistantOperation, activeRequest) && activeRequest.HasCurrentContext)
            {
                RemoveProgressMessage(fullDayProgressMessage);
                if (string.IsNullOrWhiteSpace(MessageText)) MessageText = message;
                ErrorMessage = Resource("PlanningTryAgain");
            }
        }
        finally
        {
            if (ReferenceEquals(_assistantOperation, activeRequest))
            {
                if (_quickSearchSubmission && activeRequest.HasCurrentContext)
                {
                    _quickSearchSubmission = false;
                    RestoreAssistantSearch();
                }
                IsBusy = false;
                _isFullDayProgressActive = false;
                _assistantOperation = null;
                OnPropertyChanged(nameof(ShowGlobalLoading));
            }
            activeRequest.Dispose();
        }
    }

    [RelayCommand]
    private async Task SendSuggestedReplyAsync(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return;
        }

        if (IsSaveReply(reply))
        {
            await SaveItineraryItemAsync(FindLatestSaveableCard());
            return;
        }

        if (sessionService.IsBuilder
            && string.Equals(reply.Trim(), "Configurar mi viaje", StringComparison.OrdinalIgnoreCase))
        {
            await BuilderSetupNavigation.OpenAsync();
            return;
        }

        if (string.Equals(MissingContextField, "upgrade", StringComparison.OrdinalIgnoreCase)
            || string.Equals(reply.Trim(), "Activar mi pase", StringComparison.OrdinalIgnoreCase))
        {
            await RedeemPassAsync();
            return;
        }

        if (IsRetryReply(reply))
        {
            MessageText = string.IsNullOrWhiteSpace(_lastFailedMessage)
                ? MessageText
                : _lastFailedMessage;
            await SendMessageAsync();
            return;
        }

        if (await TryHandleLocalOfflineActionAsync(reply))
        {
            return;
        }

        MessageText = reply;
        await SendMessageAsync();
    }

    private readonly SerialSaveQueue _saveQueue = new();

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task SaveItineraryItemAsync(TravelChatCardViewModel? card)
    {
        if (card is null || !card.CanSave) return;
        using var scope = new AssistantRequestScope(sessionService, () => DateOnly.FromDateTime(PlanningDate),
            () => _assistantPageOperationVersion);
        card.IsSaving = true;
        card.FeedbackStatusMessage = Resource("AssistantSaveQueued");
        try
        {
            await _saveQueue.RunAsync(async () =>
            {
                if (!scope.CanPublish) return;
                card.FeedbackStatusMessage = Resource("AssistantSavingItem");
                await SaveItineraryItemCoreAsync(card, scope);
            });
        }
        finally { card.IsSaving = false; }
    }

    private async Task SaveItineraryItemCoreAsync(TravelChatCardViewModel card, AssistantRequestScope scope)
    {
        if (card.RecommendationId is not { } recommendationId) return;
        var token = await sessionService.GetTokenAsync();
        if (!scope.CanPublish) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }

        try
        {
            ErrorMessage = null;
            StatusMessage = null;
            var recommendation = await FindRecommendationAsync(recommendationId, token);
            if (!scope.CanPublish) return;
            if (recommendation is null)
            {
                StatusMessage = Resource("AssistantDetailNotFound");
                card.FeedbackStatusMessage = StatusMessage;
                return;
            }

            if (!sessionService.CanEditItinerary)
            {
                pendingItineraryActionStore.Set(recommendation, scope.Date, card.StartsAt);
                await PaywallNavigation.OpenAsync(PaywallEntryPoint.Assistant, limitReached: true);
                return;
            }

            if (sessionService.RequiresTripSetup)
            {
                pendingItineraryActionStore.Set(recommendation);
                await BuilderSetupNavigation.OpenAsync();
                return;
            }

            if (card.IsDayPlanCard)
            {
                var saved = await SaveFullDayCardsAsync([card], token, CancellationToken.None);
                if (!scope.CanPublish) return;
                StatusMessage = saved == 1 ? Resource("AssistantSavedButton")
                    : card.FeedbackStatusMessage ?? Resource("PlanningTryAgain");
                return;
            }

            var parameters = new ShellNavigationQueryParameters
            {
                ["Recommendation"] = recommendation,
                ["Date"] = scope.Date
            };
            if (card.StartsAt is { } suggestedStart && suggestedStart != TimeOnly.MinValue)
            {
                parameters["SuggestedStartTime"] = suggestedStart;
            }

            await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), parameters);
        }
        catch (Exception ex)
        {
            if (!scope.CanPublish) return;
            ClientDiagnostics.Record("assistant_save_failed", exception: ex);
            ErrorMessage = Resource("AssistantSaveError");
            card.FeedbackStatusMessage = Resource("PlanningTryAgain");
        }
    }

    [RelayCommand]
    private async Task OpenRecommendationDetailAsync(TravelChatCardViewModel? card)
    {
        if (card?.RecommendationId is null)
        {
            StatusMessage = Resource("AssistantDetailNotFound");
            return;
        }

        var token = await sessionService.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }

        try
        {
            var recommendation = await FindRecommendationAsync(card.RecommendationId.Value, token);
            if (recommendation is null)
            {
                StatusMessage = Resource("AssistantDetailNotFound");
                return;
            }

            await Shell.Current.GoToAsync(
                nameof(RecommendationDetailPage),
                new Dictionary<string, object>
                {
                    ["Recommendation"] = recommendation,
                    ["IsUnlocked"] = await IsRecommendationUnlockedAsync(recommendation)
                });
        }
        catch (Exception ex)
        {
            ErrorMessage = string.Format(CultureInfo.CurrentCulture, Resource("AssistantDetailOpenError"), ex.Message);
        }
    }

    [RelayCommand]
    private Task RequestLessWalkingAsync(TravelChatCardViewModel? card)
    {
        var reference = card?.RecommendationReference;
        return string.IsNullOrWhiteSpace(reference)
            ? SendActionMessageAsync(Resource("AssistantRecommendNearby"))
            : SendActionMessageAsync($"{Resource("AssistantRecommendNearby")} {reference}");
    }

    [RelayCommand]
    private Task ReplaceRecommendationAsync(TravelChatCardViewModel? card)
    {
        if (card?.IsDayPlanCard == true)
            return ChangeDayStopAsync(card);
        if (_guidedCriteria is not null)
        {
            return SendGuidedPlanAsync(alternative: true, card);
        }

        var reference = card?.RecommendationReference;
        return string.IsNullOrWhiteSpace(reference)
            ? SendActionMessageAsync(Resource("AssistantOtherOption"))
            : SendActionMessageAsync($"{Resource("AssistantReplaceButton")} {reference}");
    }

    [RelayCommand]
    private Task AvoidTagAsync(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return Task.CompletedTask;
        }

        return SendActionMessageAsync($"{Resource("AssistantAvoidTagPrefix")} {tag.Trim()}");
    }

    [RelayCommand]
    private Task MarkUsefulAsync(TravelChatCardViewModel? card)
    {
        return SendFeedbackAsync(card, TravelAssistantFeedbackSignal.Helpful);
    }

    [RelayCommand]
    private Task MarkNotUsefulAsync(TravelChatCardViewModel? card)
    {
        return SendFeedbackAsync(card, TravelAssistantFeedbackSignal.NotHelpful);
    }

    [RelayCommand]
    private Task HideSimilarAsync(TravelChatCardViewModel? card)
    {
        return SendFeedbackAsync(card, TravelAssistantFeedbackSignal.HideSimilar);
    }

    private async Task SendFeedbackAsync(
        TravelChatCardViewModel? card,
        TravelAssistantFeedbackSignal signal)
    {
        if (card?.RecommendationId is null || string.IsNullOrWhiteSpace(_conversationId))
        {
            return;
        }

        var token = await sessionService.GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token))
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return;
        }

        try
        {
            var response = await apiClient.SendTravelAssistantFeedbackAsync(
                token,
                new TravelAssistantFeedbackRequest(
                    _conversationId,
                    card.RecommendationId.Value,
                    signal,
                    CultureInfo.CurrentUICulture.Name,
                    _lastIntent,
                    null));
            card.FeedbackStatusMessage = response?.Message ?? Resource("AssistantFeedbackError");
        }
        catch (Exception)
        {
            card.FeedbackStatusMessage = Resource("AssistantFeedbackError");
        }
    }

    private async Task SendActionMessageAsync(string message)
    {
        if (IsBusy)
        {
            return;
        }

        MessageText = message;
        await SendMessageAsync();
    }

    private async Task SendGuidedPlanAsync(
        bool alternative,
        TravelChatCardViewModel? replacementCard = null)
    {
        if (IsBusy || !CheckAssistantAccess()) return;
        var criteria = _guidedCriteria;
        if (!AssistantGuidedCriteriaPolicy.HasValidCategory(criteria))
        {
            RestartGuidedFlow();
            return;
        }
        var fullDay = _isFullDayFlow;
        if (!alternative && _guidedPreferencesDirty)
        {
            var preparation = BeginAssistantOperation();
            try
            {
                await PersistGuidedPreferencesAsync(preparation, criteria!, _selectedWalkingMinutes.Contains(0)
                    ? 180 : criteria!.MaxWalkingMinutes ?? 30);
                preparation.Verify();
            }
            catch (OperationCanceledException)
            {
                if (ReferenceEquals(_assistantOperation, preparation) && preparation.HasCurrentContext)
                    StatusMessage = Resource(preparation.ExplicitlyCancelled ? "AssistantRequestCancelled" : "PlanningTryAgain");
                return;
            }
            catch (Exception)
            {
                if (ReferenceEquals(_assistantOperation, preparation) && preparation.HasCurrentContext)
                    ErrorMessage = Resource("PlanningTryAgain");
                return;
            }
            finally
            {
                if (ReferenceEquals(_assistantOperation, preparation)) { _assistantOperation = null; IsBusy = false; }
                preparation.Dispose();
            }
        }
        _pendingGuidedAction = new GuidedTravelActionDto(
            alternative ? GuidedTravelActions.Alternative : fullDay ? GuidedTravelActions.FullDay : GuidedTravelActions.Recommend,
            OptionId: !alternative && fullDay ? Guid.NewGuid().ToString("N") : null,
            RecommendationId: replacementCard?.RecommendationId?.ToString());
        _pendingReplacementCard = alternative ? replacementCard : null;
        MessageText = alternative ? Resource("AssistantGuidedAnotherRequest")
            : fullDay ? Resource("AssistantGuidedFullDayRequestSummary") : BuildGuidedRequestSummary(criteria);
        IsFreeTextVisible = false;
        IsSecondaryMenuVisible = false;
        await SendMessageAsync();
    }

    private async Task PersistGuidedPreferencesAsync(AssistantRequestScope operation, GuidedPlanCriteriaDto criteria, int walkingMinutes)
    {
        var token = await operation.AwaitAsync(_ => sessionService.GetTokenAsync());
        if (string.IsNullOrWhiteSpace(token) || !CheckAssistantAccess()) return;
        operation.SetNetworkTimeout(TravelChatNetworkTimeout);
        var categories = criteria.Categories.Append(criteria.Category).Where(GuidedTravelCategories.IsValid)
            .Select(value => value!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (categories.Count == 0) return;
        var budgets = criteria.Budgets.Append(criteria.Budget).Where(value => value is "low" or "medium" or "high")
            .Select(value => value!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        try
        {
            var savedProfile = await operation.AwaitAsync(ct => apiClient.PatchTravelPreferenceProfileAsync(token,
                new TravelPreferenceProfilePatchDto(null, null, budgets.FirstOrDefault() ?? "medium", "balanced",
                    categories, null, null, walkingMinutes), ct));
            if (savedProfile is not null && savedProfile.UserId == sessionService.CurrentUserId && sessionService.CanUseAssistant)
            {
                CachePreferenceProfile(savedProfile);
                _guidedPreferencesDirty = false;
            }
        }
        catch (Exception ex) when (IsTransientNetworkException(ex) && operation.CanPublish)
        {
            // The plan can still be generated. A later profile update may retry.
        }
    }

    private async Task<int> SaveFullDayCardsAsync(
        IReadOnlyList<TravelChatCardViewModel> cards,
        string token,
        CancellationToken cancellationToken,
        Func<TravelChatCardViewModel, int, int, Task>? onCardProcessed = null)
    {
        var contextVersion = sessionService.ContextVersion;
        var savedCount = 0;
        var cardsToProcess = cards.ToList();
        var savedItems = new List<ScheduleItemDto>(cardsToProcess.Count);
        var revisions = new List<int>(cardsToProcess.Count);
        for (var index = 0; index < cardsToProcess.Count; index++)
        {
            var card = cardsToProcess[index];
            if (_adaptationCards.Contains(card) && !_adaptationRevision.HasValue)
            {
                card.FeedbackStatusMessage = Resource("PlannerStaleHelp");
                continue;
            }
            if (sessionService.CanEditItinerary
                && !sessionService.RequiresTripSetup
                && card.RecommendationId.HasValue
                && card.StartsAt.HasValue)
            {
                SaveItineraryItemResponse? result = null;
                try
                {
                    result = await apiClient.SaveItineraryItemAsync(
                        token,
                        new SaveItineraryItemRequest(
                            card.RecommendationId.Value,
                            card.PlanningDate ?? DateOnly.FromDateTime(PlanningDate),
                            card.StartsAt.Value,
                            card.EndsAt,
                            card.SaveMutationId,
                            card.TimePrecision,
                            card.ReservationId,
                            card.ReplacesRecommendationId,
                            _adaptationCards.Contains(card) ? _adaptationRevision : null,
                            _adaptationCards.Contains(card) ? _adaptationTripId : null,
                            card.PeriodKey),
                        cancellationToken);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) when (IsTransientNetworkException(ex))
                {
                    // Keep the generated card visible so the user can save it later.
                }

                if (contextVersion != sessionService.ContextVersion) return savedCount;
                if (result?.Saved == true)
                {
                    card.ReservationId = result.Item?.Id ?? card.ReservationId;
                    card.IsSaved = true;
                    card.FeedbackStatusMessage = Resource("AssistantSavedToToday");
                    savedCount++;
                    if (result.Revision is { } revision) revisions.Add(revision);
                    if (result.Item is not null)
                    {
                        savedItems.Add(result.Item);
                        if (_adaptationCards.Contains(card)) _adaptationRevision = result.Revision;
                    }
                }
                else
                {
                    card.FeedbackStatusMessage = result?.Message ?? Resource("PlanningTryAgain");
                    if (result?.Message.Contains("itinerario cambió", StringComparison.OrdinalIgnoreCase) == true)
                        _adaptationRevision = null;
                }
            }

            if (onCardProcessed is not null)
            {
                await onCardProcessed(card, index + 1, cardsToProcess.Count);
            }
        }
        if (savedCount > 0 && cardsToProcess.Any(_adaptationCards.Contains))
            await analytics.TrackAsync(cardsToProcess.Any(_personalizedCards.Contains)
                ? "personalization_activity_saved" : "adaptation_applied", "assistant", tripId: sessionService.CurrentTripId);
        else if (savedCount > 0 && cardsToProcess.Any(card => card.IsDayPlanCard))
            await analytics.TrackAsync("day_improvement_activity_saved", "assistant", tripId: sessionService.CurrentTripId);

        if (savedCount > 0)
        {
            // Publish the complete day once. Publishing after every stop causes Today
            // refreshes for partial server states; a slower early response can then
            // temporarily hide the last stop (usually dinner).
            await bootstrapStore.ApplyConfirmedAsync(contextVersion, revisions.Count == 0 ? null : revisions.Max(),
                savedCount == savedItems.Count ? () => bootstrapStore.ApplyConfirmedBatchAsync(savedItems, revisions) : null);
        }
        return savedCount;
    }

    private Task PublishFullDayCardAsync(
        TravelChatMessageViewModel progressMessage,
        TravelChatCardViewModel card,
        int completed,
        int total,
        AssistantRequestScope operation)
    {
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            operation.Verify();
            card.AnimateEntrance = true;
            Messages.Add(new TravelChatMessageViewModel(string.Empty, isFromUser: false, [card]));
            var progressIndex = Messages.IndexOf(progressMessage);
            if (progressIndex >= 0 && progressIndex < Messages.Count - 1)
            {
                Messages.Move(progressIndex, Messages.Count - 1);
            }
            progressMessage.UpdateProgress(
                string.Format(CultureInfo.CurrentCulture, Resource("AssistantFullDayProgress"), completed, total),
                isLoading: completed < total);
            OnMessagesChanged();
        });
    }

    private void RemoveProgressMessage(TravelChatMessageViewModel? progressMessage)
    {
        if (progressMessage is not null && Messages.Remove(progressMessage))
        {
            OnMessagesChanged();
        }
    }

    private async Task ApplyChatOfflineFallbackAsync(string message, AssistantRequestScope operation)
    {
        if (!operation.HasCurrentContext || !ReferenceEquals(_assistantOperation, operation)
            || operation.ExplicitlyCancelled) return;
        _lastFailedMessage = message;
        if (string.IsNullOrWhiteSpace(MessageText)) MessageText = message;
        ErrorMessage = null;
        ClearMissingContext();

        var cached = await bootstrapStore.GetCachedAsync();
        if (!operation.HasCurrentContext || !ReferenceEquals(_assistantOperation, operation)
            || operation.ExplicitlyCancelled) return;
        var offlineMessage = cached is null
            ? Resource("AssistantOfflineFallbackNoCache")
            : string.Format(
                CultureInfo.CurrentCulture,
                Resource("AssistantOfflineFallbackWithCache"),
                OfflineCacheService.FormatSavedAt(cached.SavedAt));

        StatusMessage = _quickSearchSubmission ? offlineMessage : cached is null
            ? Resource("AssistantOfflineStatusNoCache")
            : null;

        Messages.Add(new TravelChatMessageViewModel(offlineMessage, isFromUser: false));
        SuggestedReplies.Clear();
        SuggestedReplies.Add(Resource("AssistantRetry"));
        SuggestedReplies.Add(Resource("AssistantOpenToday"));
        SuggestedReplies.Add(Resource("AssistantOpenDiscover"));
        SuggestedReplies.Add(Resource("AssistantOpenDocs"));
        ShowGuidedStep(
            "offline",
            Resource("AssistantGuidedOfflineQuestion"),
            [new TravelChatGuidedOptionViewModel("offline.retry", Resource("AssistantRetry"))]);
        OnMessagesChanged();
    }

    private static bool IsTransientNetworkException(Exception ex)
    {
        return ex is HttpRequestException or TaskCanceledException or IOException;
    }

    private static bool IsRetryReply(string reply)
    {
        return string.Equals(reply.Trim(), Resource("AssistantRetry"), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> TryHandleLocalOfflineActionAsync(string reply)
    {
        var normalized = NormalizeCommandText(reply);
        if (normalized == NormalizeCommandText(Resource("AssistantOpenToday")))
        {
            await Shell.Current.GoToAsync("//main/schedule");
            return true;
        }

        if (normalized == NormalizeCommandText(Resource("AssistantOpenDiscover")))
        {
            await Shell.Current.GoToAsync("//main/map");
            return true;
        }

        if (normalized == NormalizeCommandText(Resource("AssistantOpenDocs")))
        {
            await Shell.Current.GoToAsync(nameof(DocsPage));
            return true;
        }

        return false;
    }

    private async Task ReplayPendingMutationsAsync(string token, CancellationToken cancellationToken)
    {
        var contextVersion = sessionService.ContextVersion;
        var result = await syncCoordinator.SynchronizeAsync(cancellationToken);
        if (contextVersion != sessionService.ContextVersion || cancellationToken.IsCancellationRequested) return;
        if (result.Total == 0)
        {
            return;
        }

        if (result.Succeeded > 0 && result.Failed == 0)
        {
            StatusMessage = result.Succeeded == 1
                ? Resource("AssistantPendingSyncedSingle")
                : string.Format(CultureInfo.CurrentCulture, Resource("AssistantPendingSyncedMany"), result.Succeeded);
            return;
        }

        if (result.Succeeded > 0)
        {
            StatusMessage = string.Format(CultureInfo.CurrentCulture, Resource("AssistantPendingPartial"), result.Succeeded, result.Failed);
        }
        else if (result.PermanentFailures > 0)
        {
            StatusMessage = Resource("AssistantPendingNeedsAttention");
        }
    }

    private async Task<RecommendationDto?> FindRecommendationAsync(Guid recommendationId, string token)
    {
        var contextVersion = sessionService.ContextVersion;
        var pageVersion = _assistantPageOperationVersion;
        var cached = await bootstrapStore.GetCachedAsync();
        if (contextVersion != sessionService.ContextVersion || pageVersion != _assistantPageOperationVersion) return null;
        var recommendation = cached?.Value.Recommendations
            .FirstOrDefault(existing => existing.Id == recommendationId);
        if (recommendation is not null)
        {
            return recommendation;
        }

        var result = await bootstrapStore.RefreshResultAsync(token);
        if (contextVersion != sessionService.ContextVersion || pageVersion != _assistantPageOperationVersion) return null;
        if (result.IsUnauthorized)
        {
            sessionService.Clear();
            await Shell.Current.GoToAsync("//login");
            return null;
        }
        return result.Value?.Recommendations
            .FirstOrDefault(existing => existing.Id == recommendationId);
    }

    private async Task<bool> IsRecommendationUnlockedAsync(RecommendationDto recommendation)
    {
        var currentEntitlements = (await bootstrapStore.GetCachedAsync())?.Value.Entitlements;
        return CatalogAccess.Allows(CatalogAccess.Active(sessionService, currentEntitlements, DateTimeOffset.UtcNow), recommendation);
    }

    private TravelChatCardViewModel? FindLatestSaveableCard()
    {
        return Messages
            .Reverse()
            .SelectMany(message => message.Cards)
            .FirstOrDefault(card => card.CanSave);
    }

    private static bool IsSaveReply(string reply)
    {
        return reply.Contains("guardar plan", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("guardar este plan", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("guardar itinerario", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("save plan", StringComparison.OrdinalIgnoreCase)
            || reply.Contains("save itinerary", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ShouldAttachLocation(string message)
    {
        var normalized = NormalizeCommandText(message);
        if (normalized.Contains("preferencia", StringComparison.Ordinal)
            || normalized.Contains("preference", StringComparison.Ordinal)
            || normalized.Contains("perfil", StringComparison.Ordinal)
            || normalized.Contains("profile", StringComparison.Ordinal)
            || normalized is "ver mi agenda" or "ver agenda" or "mi agenda" or "agenda" or "show my schedule" or "my schedule" or "schedule"
            || normalized.Contains("que puedo pedirte", StringComparison.Ordinal)
            || normalized.Contains("what can i ask", StringComparison.Ordinal)
            || normalized is "ayuda" or "comandos" or "help")
        {
            return false;
        }

        return true;
    }

    private static string NormalizeCommandText(string value)
    {
        return string.Join(
            ' ',
            value
                .Trim()
                .ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private void ApplyMissingContext(MissingContextDto? missingContext)
    {
        if (string.Equals(missingContext?.Field, "preferences", StringComparison.OrdinalIgnoreCase))
        {
            ClearMissingContext();
            _isFullDayFlow = false;
            _guidedCriteria = null;
            _guidedHistory.Clear();
            ShowGuidedStep(
                "category",
                Resource("AssistantGuidedCategoryQuestion"),
                CreateCategoryOptions(includeContinue: true),
                addHistory: false);
            return;
        }

        MissingContextMessage = missingContext?.Message;
        MissingContextField = missingContext?.Field;
        MissingContextSuggestions.Clear();

        if (missingContext is null)
        {
            return;
        }

        foreach (var suggestion in missingContext.Suggestions ?? [])
        {
            MissingContextSuggestions.Add(suggestion);
        }
    }

    private void ClearMissingContext()
    {
        MissingContextMessage = null;
        MissingContextField = null;
        MissingContextSuggestions.Clear();
    }

    private Task RedeemPassAsync() => PaywallNavigation.OpenAsync(TravelCompanion.Shared.Dtos.PaywallEntryPoint.Assistant);

    private bool CheckAssistantAccess()
    {
        if (sessionService.CanUseAssistant) return true;
        ErrorMessage = Resource("ExpressAccessUnavailable");
        return false;
    }

    private bool CanSendMessage()
    {
        return !IsBusy && sessionService.CanUseAssistant && !string.IsNullOrWhiteSpace(MessageText);
    }

    protected override void OnLoadStateChanged()
    {
        OnPropertyChanged(nameof(AssistantSearchAction));
        OnPropertyChanged(nameof(CanSubmitQuickSearch));
        OnPropertyChanged(nameof(ShowFreeTimeCancel));
        SendMessageCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(ShowGlobalLoading));
    }

    private void OnMessagesChanged()
    {
        OnPropertyChanged(nameof(ShowConversationList));
        OnPropertyChanged(nameof(HasMessages));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    private void EnsureLocalizationSubscription()
    {
        if (_isLocalizationSubscribed)
        {
            return;
        }

        _isLocalizationSubscribed = true;
        LocalizationResourceManager.Instance.CultureChanged += OnCultureChanged;
    }

    private void OnCultureChanged(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(RefreshLocalizedContent);

    private void RefreshLocalizedContent()
    {
        RefreshCardLabels();
        NotifyFreeTimeLabels();
        RefreshFreeTimeWindow();
        OnPropertyChanged(nameof(AssistantEyebrow));
        OnPropertyChanged(nameof(AssistantTitle));
        OnPropertyChanged(nameof(EmptyStateTitle));
        OnPropertyChanged(nameof(EmptyStateSubtitle));
        OnPropertyChanged(nameof(MessagePlaceholder));
        OnPropertyChanged(nameof(SendButtonText));
        OnPropertyChanged(nameof(BackText));
        OnPropertyChanged(nameof(RestartText));
        OnPropertyChanged(nameof(WriteRequestText));
        OnPropertyChanged(nameof(MenuText));
        RefreshAssistantLabels();
        SecondaryMenuOptions.Clear();
        foreach (var option in CreateSecondaryMenuOptions())
        {
            SecondaryMenuOptions.Add(option);
        }
        ShowGuidedStepById(_guidedStep, addHistory: false);

        if (!HasMessages)
        {
            MessageText = string.Empty;
            ResetDefaultSuggestedReplies();
        }
    }

    private void ApplyGuidedQuestion(GuidedQuestionDto? question)
    {
        if (question is null)
        {
            return;
        }

        _guidedStep = question.Id;
        GuidedQuestionText = question.Message;
        GuidedOptions.Clear();
        foreach (var option in question.Options)
        {
            GuidedOptions.Add(new TravelChatGuidedOptionViewModel(option.Id, option.Label));
        }

        HasGuidedQuestion = true;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanRestartGuided));
    }

    private string? PlanningCity(DateOnly date) =>
        AssistantPlanningDatePolicy.CityForDate(date, sessionService.CurrentTripId, _assistantSchedule, _assistantSetup);

    private void ApplyPlanningContext(TripScheduleDto? schedule)
    {
        if (schedule is null || schedule.TripId != sessionService.CurrentTripId) return;
        _assistantSchedule = schedule;
        RefreshFreeTimeWindow();
        SetAssistantDateRange(schedule);
        // Returning from the replacement dialog must keep the day being edited.
        var selectedDate = DateOnly.FromDateTime(PlanningDate);
        if (AssistantPlanningDatePolicy.ShouldPreserveSelection(selectedDate, schedule.StartsOn,
                DateOnly.FromDateTime(AssistantMaximumDate), _assistantDateSelectedByTraveler,
                _isFullDayFlow))
        {
            if (!_isFullDayFlow && !_isFreeTimeSearch)
                City = PlanningCity(selectedDate);
            return;
        }
        var tripToday = DateOnly.FromDateTime(UpcomingActivitySelector.GetTripNow(
            schedule.TimeZoneId, DateTimeOffset.UtcNow));
        if (tripToday >= schedule.StartsOn && tripToday <= schedule.EndsOn
            && (!sessionService.IsTrial || FreePlanningPolicy.CanPlanDate(schedule.StartsOn, tripToday)))
        {
            PlanningDate = tripToday.ToDateTime(TimeOnly.MinValue);
            City = PlanningCity(tripToday);
            return;
        }
        var firstUsefulDay = schedule.Items
            .Where(item => !sessionService.IsFreeMapPreview || FreePlanningPolicy.CanPlanDate(schedule.StartsOn, item.Date))
            .GroupBy(item => item.Date)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .FirstOrDefault();

        var date = firstUsefulDay?.Key ?? schedule.StartsOn;
        PlanningDate = date.ToDateTime(TimeOnly.MinValue);
        City = PlanningCity(date);
    }

    public void CancelActiveOperations()
    {
        _assistantPageOperationVersion++;
        _assistantOperation?.Cancel();
        CancelLoading();
        IsBusy = false;
    }

    private AssistantRequestScope BeginAssistantOperation()
    {
        _assistantOperation?.Cancel();
        var scope = new AssistantRequestScope(sessionService, () => DateOnly.FromDateTime(PlanningDate),
            () => _assistantPageOperationVersion);
        _assistantOperation = scope;
        IsBusy = true;
        return scope;
    }

    private void RestartGuidedFlow()
    {
        _isFullDayFlow = false;
        _guidedCriteria = null;
        _pendingGuidedAction = null;
        _pendingReplacementCard = null;
        _guidedHistory.Clear();
        ClearGuidedSelections();
        IsFreeTextVisible = false;
        IsSecondaryMenuVisible = false;
        ShowGuidedStep("category", Resource("AssistantGuidedCategoryQuestion"), CreateCategoryOptions(includeContinue: true), addHistory: false);
    }

    private void ShowGuidedStep(
        string step,
        string question,
        IReadOnlyList<TravelChatGuidedOptionViewModel> options,
        bool addHistory = true)
    {
        if (addHistory && HasGuidedQuestion && !string.Equals(_guidedStep, step, StringComparison.Ordinal))
        {
            _guidedHistory.Push(_guidedStep);
        }

        _guidedStep = step;
        GuidedQuestionText = question;
        GuidedOptions.Clear();
        foreach (var option in options)
        {
            GuidedOptions.Add(option);
        }
        RefreshGuidedSelectionState();

        HasGuidedQuestion = true;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanRestartGuided));
    }

    private void ShowGuidedStepById(string step, bool addHistory)
    {
        switch (step)
        {
            case "category_more":
                ShowGuidedStep(step, Resource("AssistantGuidedMoreQuestion"), CreateMoreCategoryOptions(), addHistory);
                break;
            case "priority":
                ShowGuidedStep(step, Resource("AssistantGuidedPriorityQuestion"), CreatePriorityOptions(), addHistory);
                break;
            case "budget":
                ShowGuidedStep(step, Resource("AssistantGuidedBudgetQuestion"), CreateBudgetOptions(), addHistory);
                break;
            case "distance":
                ShowGuidedStep(step, Resource("AssistantGuidedDistanceQuestion"), CreateDistanceOptions(), addHistory);
                break;
            case "duration":
                ShowGuidedStep(step, Resource("AssistantGuidedDurationQuestion"), CreateDurationOptions(), addHistory);
                break;
            case "adjust":
                ShowGuidedStep(step, Resource("AssistantGuidedAdjustQuestion"), CreateAdjustOptions(), addHistory);
                break;
            default:
                ShowGuidedStep("category", Resource("AssistantGuidedCategoryQuestion"), CreateCategoryOptions(includeContinue: true), addHistory);
                break;
        }
    }

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateCategoryOptions(bool includeContinue)
    {
        var options = new List<TravelChatGuidedOptionViewModel>
        {
            new("category.food", Resource("AssistantGuidedFood")),
            new("category.relax", Resource("AssistantGuidedRelax")),
            new("category.culture", Resource("AssistantGuidedCulture")),
            new("category.walk", Resource("AssistantGuidedWalk")),
            new("category.dance", Resource("AssistantGuidedDance")),
            new("category.nature", Resource("AssistantGuidedNature")),
            new("category.shopping", Resource("AssistantGuidedShopping")),
            new("category.viewpoint", Resource("AssistantGuidedViewpoint")),
            new("category.nightlife", Resource("AssistantGuidedNightlife"))
        };
        if (includeContinue)
        {
            options.Add(new("category.continue", Resource("CommonContinue")));
        }
        return options;
    }

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateMoreCategoryOptions() =>
    [
        new("category.nature", Resource("AssistantGuidedNature")),
        new("category.shopping", Resource("AssistantGuidedShopping")),
        new("category.viewpoint", Resource("AssistantGuidedViewpoint")),
        new("category.nightlife", Resource("AssistantGuidedNightlife"))
    ];

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreatePriorityOptions() =>
    [
        new("priority.budget", Resource("AssistantGuidedBudget")),
        new("priority.distance", Resource("AssistantGuidedDistance")),
        new("priority.duration", Resource("AssistantGuidedDuration")),
        new("priority.direct", Resource("AssistantGuidedRecommendNow"))
    ];

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateBudgetOptions() =>
    [
        new("budget.low", Resource("AssistantGuidedBudgetLow")),
        new("budget.medium", Resource("AssistantGuidedBudgetMedium")),
        new("budget.high", Resource("AssistantGuidedBudgetHigh")),
        new("budget.continue", Resource("CommonContinue"))
    ];

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateDistanceOptions() =>
    [
        new("distance.15", Resource("AssistantGuidedWalk15")),
        new("distance.30", Resource("AssistantGuidedWalk30")),
        new("distance.none", Resource("AssistantGuidedNoPreference")),
        new("distance.continue", Resource("CommonContinue"))
    ];

    private void ClearGuidedSelections()
    {
        _selectedCategories.Clear();
        _selectedBudgets.Clear();
        _selectedWalkingMinutes.Clear();
    }

    private static void ToggleSelection<T>(ISet<T> selections, T value)
    {
        if (!selections.Add(value)) selections.Remove(value);
    }

    private void UpdateGuidedCriteriaFromSelections()
    {
        var categories = _selectedCategories.Order(StringComparer.OrdinalIgnoreCase).ToList();
        var budgets = _selectedBudgets.Order(StringComparer.OrdinalIgnoreCase).ToList();
        var walking = _selectedWalkingMinutes.Where(value => value > 0).Order().ToList();
        _guidedCriteria = new GuidedPlanCriteriaDto(
            categories.FirstOrDefault(),
            GuidedTravelPriorities.Direct,
            budgets.FirstOrDefault(),
            walking.Count == 0 ? null : walking.Max(),
            _guidedCriteria?.MaxDurationMinutes)
        {
            Categories = categories,
            Budgets = budgets,
            WalkingMinuteOptions = walking
        };
    }

    private void RefreshGuidedSelectionState()
    {
        foreach (var option in GuidedOptions)
        {
            option.IsSelected = option.Id switch
            {
                var id when id.StartsWith("category.", StringComparison.Ordinal) && id != "category.continue" =>
                    _selectedCategories.Contains(id["category.".Length..]),
                var id when id.StartsWith("budget.", StringComparison.Ordinal) && id != "budget.continue" =>
                    _selectedBudgets.Contains(id["budget.".Length..]),
                "distance.none" => _selectedWalkingMinutes.Contains(0),
                var id when id is "distance.15" or "distance.30" =>
                    _selectedWalkingMinutes.Contains(int.Parse(id["distance.".Length..], CultureInfo.InvariantCulture)),
                _ => false
            };
        }
    }

    private void ApplyCachedPreferencesForCurrentUser()
    {
        var userId = sessionService.CurrentUserId;
        if (!userId.HasValue)
        {
            return;
        }

        if (_loadedPreferenceUserId != userId)
        {
            _loadedPreferenceUserId = userId;
            _cachedPreferenceProfile = ReadCachedPreferenceProfile(userId.Value);
        }

        if (!_isFullDayFlow && !HasMessages && !_guidedPreferencesDirty
            && TryUseSavedPreferences(CurrentPreferenceProfile))
        {
            HasGuidedQuestion = false;
            IsFreeTextVisible = true;
        }
    }

    private async Task RefreshPreferenceProfileAsync(string token, CancellationToken cancellationToken)
    {
        var contextVersion = sessionService.ContextVersion;
        try
        {
            var profile = await apiClient.GetTravelPreferenceProfileAsync(token, cancellationToken);
            if (contextVersion != sessionService.ContextVersion || cancellationToken.IsCancellationRequested || !sessionService.CanUseAssistant
                || profile?.UserId != sessionService.CurrentUserId) return;
            if (profile is null)
            {
                return;
            }

            CachePreferenceProfile(profile);
            if (!_isFullDayFlow && !HasMessages && !_guidedPreferencesDirty && TryUseSavedPreferences(profile))
            {
                HasGuidedQuestion = false;
                IsFreeTextVisible = true;
            }
        }
        catch (Exception ex) when (IsTransientNetworkException(ex))
        {
            // Keep using the last user-scoped local profile while offline.
        }
    }

    private void CachePreferenceProfile(TravelPreferenceProfileDto profile)
    {
        _loadedPreferenceUserId = profile.UserId;
        _cachedPreferenceProfile = profile;
        Preferences.Default.Set(
            PreferenceCacheKeyPrefix + profile.UserId.ToString("N"),
            JsonSerializer.Serialize(profile, PreferenceJsonOptions));
    }

    private static TravelPreferenceProfileDto? ReadCachedPreferenceProfile(Guid userId)
    {
        var key = PreferenceCacheKeyPrefix + userId.ToString("N");
        var json = Preferences.Default.Get(key, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<TravelPreferenceProfileDto>(json, PreferenceJsonOptions);
        }
        catch (JsonException)
        {
            Preferences.Default.Remove(key);
            return null;
        }
    }

    private bool TryUseSavedPreferences(TravelPreferenceProfileDto? profile)
    {
        ClearGuidedSelections();
        if (profile is null || !profile.HasMinimumPreferences || profile.Interests.Count == 0
            || profile.BudgetLevel is not ("low" or "medium" or "high")
            || profile.MaxWalkingMinutes <= 0)
        {
            return false;
        }

        foreach (var interest in profile.Interests)
        {
            var normalized = interest.Trim().ToLowerInvariant();
            var category = normalized switch
            {
                var value when value.Contains("food") || value.Contains("comida") => GuidedTravelCategories.Food,
                var value when value.Contains("relax") || value.Contains("onsen") => GuidedTravelCategories.Relax,
                var value when value.Contains("culture") || value.Contains("cultura") || value.Contains("history") => GuidedTravelCategories.Culture,
                var value when value.Contains("walk") || value.Contains("pase") => GuidedTravelCategories.Walk,
                var value when value.Contains("dance") || value.Contains("bail") => GuidedTravelCategories.Dance,
                var value when value.Contains("nature") || value.Contains("natur") || value.Contains("garden") => GuidedTravelCategories.Nature,
                var value when value.Contains("shop") || value.Contains("compra") => GuidedTravelCategories.Shopping,
                var value when value.Contains("view") || value.Contains("mirador") || value.Contains("photo") => GuidedTravelCategories.Viewpoint,
                var value when value.Contains("night") || value.Contains("noche") || value.Contains("bar") => GuidedTravelCategories.Nightlife,
                _ => null
            };
            if (category is not null) _selectedCategories.Add(category);
        }
        if (_selectedCategories.Count == 0) return false;

        _selectedBudgets.Add(profile.BudgetLevel);
        _selectedWalkingMinutes.Add(profile.MaxWalkingMinutes >= 180
            ? 0
            : profile.MaxWalkingMinutes <= 15 ? 15 : 30);
        UpdateGuidedCriteriaFromSelections();
        _guidedPreferencesDirty = false;
        return true;
    }

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateDurationOptions() =>
    [
        new("duration.60", Resource("AssistantGuidedDuration60")),
        new("duration.120", Resource("AssistantGuidedDuration120")),
        new("duration.none", Resource("AssistantGuidedNoLimit"))
    ];

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateAdjustOptions() =>
    [
        new("adjust.category", Resource("AssistantGuidedAdjustCategory")),
        new("adjust.budget", Resource("AssistantGuidedBudget")),
        new("adjust.distance", Resource("AssistantGuidedDistance")),
        new("adjust.duration", Resource("AssistantGuidedDuration"))
    ];

    private static IReadOnlyList<TravelChatGuidedOptionViewModel> CreateSecondaryMenuOptions() =>
    [
        new("menu.schedule", Resource("AssistantViewSchedule")),
        new("menu.preferences", Resource("AssistantViewPreferences")),
        new("menu.help", Resource("AssistantHelpCapabilities"))
    ];

    private static string BuildGuidedRequestSummary(GuidedPlanCriteriaDto criteria)
    {
        var category = criteria.Category switch
        {
            GuidedTravelCategories.Food => Resource("AssistantGuidedFood"),
            GuidedTravelCategories.Relax => Resource("AssistantGuidedRelax"),
            GuidedTravelCategories.Culture => Resource("AssistantGuidedCulture"),
            GuidedTravelCategories.Walk => Resource("AssistantGuidedWalk"),
            GuidedTravelCategories.Dance => Resource("AssistantGuidedDance"),
            GuidedTravelCategories.Nature => Resource("AssistantGuidedNature"),
            GuidedTravelCategories.Shopping => Resource("AssistantGuidedShopping"),
            GuidedTravelCategories.Viewpoint => Resource("AssistantGuidedViewpoint"),
            GuidedTravelCategories.Nightlife => Resource("AssistantGuidedNightlife"),
            _ => string.Empty
        };
        return string.Format(CultureInfo.CurrentCulture, Resource("AssistantGuidedRequestSummary"), category);
    }

    private static bool DuplicatesMissingContext(TravelChatResponse response)
    {
        return response.MissingContext is not null
            && (response.Cards?.Count ?? 0) == 0
            && string.Equals(
                response.Message?.Trim(),
                response.MissingContext.Message?.Trim(),
                StringComparison.Ordinal);
    }

    private void ResetDefaultSuggestedReplies()
    {
        SuggestedReplies.Clear();
        SuggestedReplies.Add(Resource("AssistantPlanFood"));
        SuggestedReplies.Add(Resource("AssistantPlanRelax"));
        SuggestedReplies.Add(Resource("AssistantRecommendNearby"));
        SuggestedReplies.Add(Resource("AssistantViewPreferences"));
    }

    private static string Resource(string key)
    {
        return LocalizationResourceManager.Instance[key];
    }

}

public sealed class TravelChatGuidedOptionViewModel(string id, string label) : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private bool _isSelected;
    public string Id { get; } = id;
    public string Label { get; } = label;
    public string DisplayLabel => IsSelected ? $"✓  {Label}" : Label;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value)) OnPropertyChanged(nameof(DisplayLabel));
        }
    }
}
