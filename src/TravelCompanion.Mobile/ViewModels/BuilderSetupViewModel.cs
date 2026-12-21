using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class BuilderSetupViewModel(
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    PendingItineraryActionStore pendingStore,
    MobileBootstrapStore bootstrapStore,
    MobileTodayStore todayStore,
    BuilderTripStore builderTripStore,
    ProductAnalyticsTracker analytics) : ViewModelBase
{
    private DateTime _arrivalDate = DateTime.Today;
    private DateTime _departureDate = DateTime.Today.AddDays(6);
    private BuilderTripSetupDto? _baseline;
    private SaveBuilderTripSetupRequest? _unconfirmed;
    private long _setupContext = sessionService.ContextVersion;
    // This modal may finish after another origin has requested its own action.
    private readonly PendingItineraryActionStore.PendingItineraryAction? _initialAction = pendingStore.Action;
    private bool _baselineVerified;
    private bool _revisionConflict;
    private Guid? _tripId;
    private long? _hotelSuggestionsVersion;
    private readonly Dictionary<string, IReadOnlyList<PlaceSuggestionDto>> _hotelSearchCache = new(StringComparer.Ordinal);

    public ObservableCollection<BuilderSegmentViewModel> Segments { get; } = [];
    public ObservableCollection<string> SuggestedCities { get; } = [];
    public bool HasSuggestedCities => SuggestedCities.Count > 0;
    public bool IsFree { get; } = sessionService.IsFreeMapPreview;
    public bool IsPaid => !IsFree;
    public bool IsEditing => _tripId.HasValue;
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    public string HeaderTitle => Text(IsEditing ? "SetupEditTitle" : "KyotoSetupTitle");
    public string HeaderDescription => Text(IsEditing ? "SetupEditDescription" : IsFree ? "KyotoSetupDescription" : "KyotoSetupPassDescription");
    public string PrimaryButtonText => Text(IsEditing ? "SetupSave" : "SetupCreate");
    public DateTime ArrivalDate
    {
        get => _arrivalDate;
        set
        {
            var normalized = value.Date;
            if (!SetProperty(ref _arrivalDate, normalized))
            {
                return;
            }

            if (_departureDate < normalized)
            {
                _departureDate = normalized;
                OnPropertyChanged(nameof(DepartureDate));
            }

            AlignOuterSegmentDates();
        }
    }

    public DateTime DepartureDate
    {
        get => _departureDate;
        set
        {
            var normalized = value.Date < ArrivalDate.Date ? ArrivalDate.Date : value.Date;
            if (SetProperty(ref _departureDate, normalized))
            {
                AlignOuterSegmentDates();
            }
        }
    }

    [RelayCommand]
    private Task LoadSetupAsync() => LoadAsync(async ct =>
    {
        var version = sessionService.ContextVersion;
        var token = await sessionService.GetTokenAsync();
        if (ct.IsCancellationRequested || version != sessionService.ContextVersion) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = Text("SetupSessionExpired");
            return;
        }

        // A previous creation may have committed even if the device never received the response.
        var (setup, verified) = await builderTripStore.ReadAsync(token, forceRefresh: true, cancellationToken: ct);
        if (ct.IsCancellationRequested || version != sessionService.ContextVersion) return;
        if (verified && setup is { IsConfigured: true, TripId: { } createdId }
            && !sessionService.CurrentTripId.HasValue && sessionService.CanEditItinerary && setup.TrialAccess?.CanEdit != false)
            sessionService.MarkTripConfigured(createdId, setup.Destination);
        if (setup is null || setup.TripId != sessionService.CurrentTripId)
        {
            ErrorMessage = Text("SetupLoadFailed");
            return;
        }
        ApplySetup(setup, verified);
        await LoadSuggestedCitiesAsync(token, ct);
    });

    private void ApplySetup(BuilderTripSetupDto setup, bool verified)
    {
        CancelHotelSearches();
        // A cached trial cannot extend an expired or revoked permission.
        if (verified && setup.TrialAccess is { } trial && (!trial.CanEdit || sessionService.CanEditItinerary))
            sessionService.ApplyTrialAccess(trial);
        _setupContext = sessionService.ContextVersion;
        SetTripId(setup.TripId);
        _baseline = setup;
        _baselineVerified = verified;
        _revisionConflict = false;
        _unconfirmed = null;
        _saveAttempted = false;
        Segments.Clear();
        ArrivalDate = setup.ArrivalDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        DepartureDate = setup.DepartureDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today.AddDays(6);
        foreach (var segment in setup.Segments) Segments.Add(BuilderSegmentViewModel.FromDto(segment));
        if (Segments.Count == 0) AddDefaultSegment();
        UpdateSegmentLayout();
    }

    private void UpdateSegmentLayout()
    {
        foreach (var segment in Segments)
            segment.ConfigureLayout(IsFree, Segments.Count > 1, segment == Segments[0]);
        if (Segments.Count == 1) AlignOuterSegmentDates();
    }

    // Only a fresh read of the unchanged revision can authorize replaying an uncertain PUT.
    private async Task<bool> VerifySaveAsync(string token, CancellationToken ct)
    {
        bool Current() => !ct.IsCancellationRequested && CheckEditAccess();
        var fresh = await apiClient.GetBuilderTripSetupAsync(token, ct);
        if (!Current()) return false;
        if (fresh is null || _baseline is not { } original
            || original.TripId.HasValue && fresh.TripId != original.TripId
            || fresh.Revision < original.Revision)
        {
            ErrorMessage = Text("KyotoSetupVerify");
            return false;
        }
        if (fresh.TrialAccess is { } trial)
        {
            sessionService.ApplyTrialAccess(trial);
            _setupContext = sessionService.ContextVersion;
            if (!Current()) return false;
        }
        var unchanged = fresh.TripId == original.TripId && fresh.ArrivalDate == original.ArrivalDate
            && fresh.DepartureDate == original.DepartureDate && fresh.TimeZoneId == original.TimeZoneId
            && fresh.Segments.SequenceEqual(original.Segments);
        if (fresh.Revision == original.Revision)
        {
            if (unchanged && !_revisionConflict)
            {
                _baselineVerified = true;
                return true;
            }
            ErrorMessage = Text("KyotoSetupVerify");
            return false;
        }
        if (_unconfirmed is { } sent && fresh.IsConfigured && fresh.TripId.HasValue
            && fresh.ArrivalDate == sent.ArrivalDate && fresh.DepartureDate == sent.DepartureDate
            && fresh.TimeZoneId == sent.TimeZoneId && fresh.Segments.SequenceEqual(sent.Segments)
            && sent.ArrivalDate == DateOnly.FromDateTime(ArrivalDate) && sent.DepartureDate == DateOnly.FromDateTime(DepartureDate)
            && sent.Segments.SequenceEqual(Segments.Select(segment => segment.ToDto())))
        {
            await CompleteSaveAsync(token, fresh, ct);
            return false;
        }
        if (unchanged)
        {
            _baseline = fresh;
            _baselineVerified = true;
            _revisionConflict = false;
            _unconfirmed = null;
            ErrorMessage = Text("SetupReviewChanges");
            return false;
        }
        var reload = await Shell.Current.DisplayAlertAsync(Text("SetupEditTitle"), Text("SetupConflict"),
            Text("SetupReload"), Text("SetupKeepDraft"));
        if (!Current()) return false;
        if (reload)
        {
            if (!original.TripId.HasValue && fresh.TripId is { } createdId)
                sessionService.MarkTripConfigured(createdId, fresh.Destination);
            ApplySetup(fresh, verified: true);
        }
        else ErrorMessage = Text("SetupDraftKept");
        return false;
    }

    private async Task LoadSuggestedCitiesAsync(string token, CancellationToken cancellationToken)
    {
        bool Current() => !cancellationToken.IsCancellationRequested && sessionService.ContextVersion == _setupContext;
        var cached = await bootstrapStore.GetCachedAsync(cancellationToken: cancellationToken);
        if (!Current()) return;
        var bootstrap = cached?.Value;
        if (bootstrap is null)
        {
            try
            {
                var result = await bootstrapStore.RefreshResultAsync(token, cancellationToken: cancellationToken);
                if (!Current()) return;
                if (result.IsUnauthorized)
                {
                    await BuilderSetupNavigation.CloseAsync();
                    if (!Current()) return;
                    sessionService.Clear();
                    await Shell.Current.GoToAsync("//login");
                    return;
                }
                bootstrap = result.Value;
            }
            catch
            {
                // Free text remains available when the catalog cannot be refreshed.
            }
        }

        if (bootstrap is null)
        {
            return;
        }

        var cities = bootstrap.Recommendations
            .Select(recommendation => recommendation.Neighborhood
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault())
            .Where(city => !string.IsNullOrWhiteSpace(city))
            .Select(city => city!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(city => city, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        SuggestedCities.Clear();
        foreach (var city in cities)
        {
            SuggestedCities.Add(city);
        }

        OnPropertyChanged(nameof(HasSuggestedCities));
    }

    [RelayCommand]
    private void AddSegment()
    {
        ErrorMessage = null;
        if (Segments.Count == 0)
        {
            AddDefaultSegment();
            UpdateSegmentLayout();
            return;
        }

        var tripDayCount = (DepartureDate.Date - ArrivalDate.Date).Days + 1;
        if (Segments.Count >= tripDayCount)
        {
            ErrorMessage = Text("SetupTooManyCities");
            return;
        }

        Segments.Add(new BuilderSegmentViewModel
        {
            StartsOn = DepartureDate.Date,
            EndsOn = DepartureDate.Date
        });
        RedistributeSegmentDates();
        UpdateSegmentLayout();
    }

    [RelayCommand]
    private void RemoveSegment(BuilderSegmentViewModel? segment)
    {
        if (segment is null || Segments.Count <= 1)
        {
            return;
        }

        var index = Segments.IndexOf(segment);
        if (index < 0)
        {
            return;
        }

        if (index > 0)
        {
            Segments[index - 1].EndsOn = segment.EndsOn;
        }
        else
        {
            Segments[1].StartsOn = segment.StartsOn;
        }

        segment.CancelHotelSearch();
        Segments.RemoveAt(index);
        UpdateSegmentLayout();
    }

    private bool CurrentHotelContext(BuilderSegmentViewModel segment, long version) =>
        !IsBusy && sessionService.CanEditItinerary && _setupContext == version && sessionService.ContextVersion == version
        && Segments.Contains(segment);

    public async Task SearchHotelSuggestionsAsync(BuilderSegmentViewModel segment)
    {
        if (segment.ApplyingHotelSelection || !string.IsNullOrWhiteSpace(segment.HotelPlaceId)) return;
        var version = sessionService.ContextVersion;
        if (!CurrentHotelContext(segment, version)) return;
        segment.ExpandHotel();
        CancelHotelSearches();
        StatusMessage = null;
        var query = NormalizeSearchText(segment.HotelName);
        var city = segment.City.Trim();
        if (query.Length < 2 || string.IsNullOrWhiteSpace(city)) return;

        using var operation = new CancellationTokenSource();
        segment.HotelSearch = operation;
        var session = segment.HotelSessionToken;
        var locale = CultureInfo.CurrentUICulture.Name;
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(segment.HotelSearch, operation)
            && CurrentHotelContext(segment, version) && segment.HotelSessionToken == session
            && CultureInfo.CurrentUICulture.Name == locale && segment.City.Trim() == city
            && NormalizeSearchText(segment.HotelName) == query;
        try
        {
            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: operation.Token);
            if (!Current()) return;
            var matches = CatalogSearch.Suggest(cached?.Value.Recommendations ?? [], query, [city], PlaceAutocompleteMode.Hotel);
            _hotelSuggestionsVersion = version;
            foreach (var match in matches) segment.HotelSuggestions.Add(match);
            if (matches.Count > 0) return;

            if (cached?.Value.CatalogAvailable == false)
            {
                StatusMessage = Text("SetupSearchUnavailable");
                return;
            }
            if (query.Length is < 3 or > 200 || city.Length > 120 || !sessionService.CanSearchGooglePlaces)
            {
                StatusMessage = Text("SetupNoHotels");
                return;
            }

            await Task.Delay(350, operation.Token);
            if (!Current() || !sessionService.CanSearchGooglePlaces) return;
            var cacheKey = $"{version}:{session}:{locale}:{city.ToUpperInvariant()}:{query.ToUpperInvariant()}";
            if (!_hotelSearchCache.TryGetValue(cacheKey, out var results))
            {
                var token = await sessionService.GetTokenAsync();
                if (string.IsNullOrWhiteSpace(token) || !Current() || !sessionService.CanSearchGooglePlaces) return;
                var suggestions = await apiClient.AutocompleteHotelsAsync(token, new PlaceAutocompleteRequest(query, city,
                    session, locale), operation.Token);
                if (!Current() || !sessionService.CanSearchGooglePlaces) return;
                results = suggestions.DistinctBy(item => item.PlaceId).ToList();
                if (results.Count > 0 && results.All(item => !item.RecommendationId.HasValue))
                {
                    if (_hotelSearchCache.Count >= 20) _hotelSearchCache.Remove(_hotelSearchCache.Keys.First());
                    _hotelSearchCache[cacheKey] = results;
                }
            }
            foreach (var result in results.Take(5)) segment.HotelSuggestions.Add(result);
            if (results.Count == 0) StatusMessage = Text("SetupNoResults");
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception) { if (Current()) StatusMessage = Text("SetupSearchUnavailable"); }
        finally
        {
            if (ReferenceEquals(segment.HotelSearch, operation)) segment.HotelSearch = null;
        }
    }

    public async Task SelectHotelAsync(BuilderSegmentViewModel segment, PlaceSuggestionDto suggestion)
    {
        if (_hotelSuggestionsVersion is not { } version || !CurrentHotelContext(segment, version)
            || !segment.HotelSuggestions.Any(item => ReferenceEquals(item, suggestion))) return;
        var local = suggestion.RecommendationId.HasValue || suggestion.Provider.Equals("YUKU", StringComparison.OrdinalIgnoreCase);
        if (!local && !sessionService.CanSearchGooglePlaces) return;

        segment.CancelHotelSearch();
        var city = segment.City;
        var session = segment.HotelSessionToken;
        var locale = CultureInfo.CurrentUICulture.Name;
        ApplyHotelSelection(segment, suggestion.Name, suggestion.Address, suggestion.Latitude, suggestion.Longitude, suggestion.PlaceId);
        segment.HotelSuggestions.Clear();
        StatusMessage = null;
        if (local || suggestion.Latitude.HasValue && suggestion.Longitude.HasValue)
        {
            segment.HotelSessionToken = Guid.NewGuid().ToString();
            return;
        }

        using var operation = new CancellationTokenSource();
        segment.HotelSearch = operation;
        bool Current() => !operation.IsCancellationRequested && ReferenceEquals(segment.HotelSearch, operation)
            && CurrentHotelContext(segment, version) && sessionService.CanSearchGooglePlaces
            && segment.HotelSessionToken == session && CultureInfo.CurrentUICulture.Name == locale
            && segment.City == city && segment.HotelPlaceId == suggestion.PlaceId && segment.HotelAddress == suggestion.Address;
        try
        {
            var token = await sessionService.GetTokenAsync();
            if (string.IsNullOrWhiteSpace(token) || !Current()) return;
            var hotel = await apiClient.GetPlaceDetailsAsync(token, new PlaceDetailsRequest(
                suggestion.PlaceId, session, locale), operation.Token);
            if (!Current()) return;
            if (hotel is null)
            {
                StatusMessage = Text("SetupHotelSelected");
                return;
            }

            ApplyHotelSelection(segment, hotel.Title, hotel.Neighborhood, hotel.Latitude, hotel.Longitude,
                hotel.ProviderPlaceId ?? suggestion.PlaceId);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception) { if (Current()) StatusMessage = Text("SetupHotelSelected"); }
        finally
        {
            if (ReferenceEquals(segment.HotelSearch, operation))
            {
                segment.HotelSessionToken = Guid.NewGuid().ToString();
                segment.HotelSearch = null;
            }
        }
    }

    private static void ApplyHotelSelection(
        BuilderSegmentViewModel segment,
        string name,
        string address,
        decimal? latitude,
        decimal? longitude,
        string placeId)
    {
        segment.ApplyingHotelSelection = true;
        try
        {
            segment.HotelName = name;
            segment.HotelAddress = address;
            segment.HotelLatitude = latitude;
            segment.HotelLongitude = longitude;
            segment.HotelPlaceId = placeId;
        }
        finally
        {
            segment.ApplyingHotelSelection = false;
        }
    }

    public void CancelHotelSearches()
    {
        _hotelSuggestionsVersion = null;
        foreach (var segment in Segments)
        {
            segment.CancelHotelSearch();
            segment.HotelSuggestions.Clear();
        }
    }

    private static string NormalizeSearchText(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [RelayCommand]
    private Task RetryAsync() => _saveAttempted ? SaveSetupAsync() : LoadSetupAsync();

    private bool _saveAttempted;

    private bool CheckEditAccess()
    {
        if (_setupContext != sessionService.ContextVersion || _tripId != sessionService.CurrentTripId
            || !sessionService.HasSession || !sessionService.HasKnownValidAccess)
        {
            ErrorMessage = Text("SetupSessionExpired");
            return false;
        }
        if (sessionService.CanEditItinerary) return true;
        ErrorMessage = Text("ItemEditingUnavailable");
        return false;
    }

    [RelayCommand]
    private Task SaveSetupAsync() => LoadAsync(async ct =>
    {
        if (_baseline is null)
        {
            ErrorMessage = Text("SetupLoadFailed");
            return;
        }
        // A denied retry must keep the draft instead of reloading the saved hotel.
        _saveAttempted = true;
        if (!CheckEditAccess()) return;
        var token = await sessionService.GetTokenAsync();
        if (ct.IsCancellationRequested || !CheckEditAccess()) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = Text("SetupSessionExpired");
            return;
        }
        if ((!_baselineVerified || _unconfirmed is not null) && !await VerifySaveAsync(token, ct)) return;
        if (Segments.Count == 0)
        {
            ErrorMessage = Text("SetupCityRequired");
            return;
        }

        if (!TryValidateTrip(out var validationError))
        {
            ErrorMessage = validationError;
            return;
        }

        // A pending place detail must not change the draft after we snapshot the request.
        CancelHotelSearches();
        var request = new SaveBuilderTripSetupRequest(
            DateOnly.FromDateTime(ArrivalDate),
            DateOnly.FromDateTime(DepartureDate),
            _baseline.TimeZoneId,
            _baseline.Revision,
            Segments.Select(item => item.ToDto()).ToList());
        BuilderTripSetupDto? result;
        _unconfirmed = request;
        try { result = await apiClient.SaveBuilderTripSetupAsync(token, request, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            _revisionConflict = true;
            if (!ct.IsCancellationRequested && CheckEditAccess())
                await VerifySaveAsync(token, ct);
            return;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or System.Text.Json.JsonException)
        {
            if (!ct.IsCancellationRequested && CheckEditAccess()) ErrorMessage = Text("KyotoSetupVerify");
            return;
        }
        if (ct.IsCancellationRequested || !CheckEditAccess()) return;
        if (result?.TripId is null)
        {
            ErrorMessage = Text("KyotoSetupVerify");
            return;
        }
        await CompleteSaveAsync(token, result, ct);
    });

    private async Task CompleteSaveAsync(string token, BuilderTripSetupDto result, CancellationToken ct)
    {
        if (result.TripId is not { } tripId || _tripId.HasValue && _tripId != tripId)
        {
            ErrorMessage = Text("KyotoSetupVerify");
            return;
        }
        _unconfirmed = null;
        _baselineVerified = true;
        _revisionConflict = false;
        var isNewTrip = !_tripId.HasValue;
        _baseline = result;
        sessionService.ApplyTrialAccess(result.TrialAccess);
        SetTripId(result.TripId);
        sessionService.MarkTripConfigured(tripId, result.Destination);
        var configuredVersion = sessionService.ContextVersion;
        await bootstrapStore.ApplyConfirmedAsync(configuredVersion, result.Revision, async () =>
        {
            await builderTripStore.SaveAsync(result, ct);
            if (configuredVersion != sessionService.ContextVersion) return false;
            await todayStore.InvalidateAllAsync();
            if (configuredVersion != sessionService.ContextVersion) return false;
            var schedule = result.Schedule ?? await apiClient.GetScheduleAsync(token!, ct);
            return configuredVersion == sessionService.ContextVersion && schedule is not null
                && schedule.Revision >= result.Revision && await bootstrapStore.RebindTripAsync(schedule, ct);
        });
        if (configuredVersion != sessionService.ContextVersion || ct.IsCancellationRequested) return;
        if (Shell.Current is AppShell shell) shell.ApplySessionTabs(sessionService);
        if (isNewTrip) await analytics.TrackAsync("trip_created", "setup", tripId: result.TripId, cancellationToken: ct);
        if (!await CloseSetupAsync(configuredVersion)) return;
        var pending = TakeInitialPlace();
        if (pending is not null)
        {
            await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), new Dictionary<string, object> { ["Recommendation"] = pending });
        }
        else
        {
            await Shell.Current.GoToAsync("//main/schedule", new ShellNavigationQueryParameters { ["InitialDate"] = DateOnly.FromDateTime(ArrivalDate) });
        }
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (IsBusy) return;
        TakeInitialPlace();
        if (!await CloseSetupAsync(_setupContext)) return;
        // Free creation can also start in the journal or in a place sheet. Popping restores its origin.
        if (IsFree) return;
        await Shell.Current.GoToAsync(IsEditing ? "//main/schedule" : "//main/map");
    }

    private RecommendationDto? TakeInitialPlace() =>
        _initialAction is not null && ReferenceEquals(pendingStore.Action, _initialAction)
            ? pendingStore.Take() : null;

    private async Task<bool> CloseSetupAsync(long expectedVersion)
    {
        // Popping the modal can resume the underlying page and invalidate its session.
        await BuilderSetupNavigation.CloseAsync();
        if (sessionService.HasSession)
        {
            if (sessionService.ContextVersion != expectedVersion) return false;
            if (sessionService.HasKnownValidAccess) return true;
            sessionService.Clear();
        }

        // Shell hides the main tabs once the session ends.
        await Shell.Current.GoToAsync("//login");
        return false;
    }

    private void SetTripId(Guid? tripId)
    {
        if (_tripId == tripId)
        {
            return;
        }

        _tripId = tripId;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(HeaderDescription));
        OnPropertyChanged(nameof(PrimaryButtonText));
    }

    private void AddDefaultSegment() => Segments.Add(new BuilderSegmentViewModel
    {
        StartsOn = ArrivalDate,
        EndsOn = DepartureDate
    });

    private void AlignOuterSegmentDates()
    {
        if (Segments.Count == 0)
        {
            return;
        }

        Segments[0].StartsOn = ArrivalDate.Date;
        Segments[^1].EndsOn = DepartureDate.Date;
    }

    private void RedistributeSegmentDates()
    {
        var totalDays = (DepartureDate.Date - ArrivalDate.Date).Days + 1;
        var baseDays = totalDays / Segments.Count;
        var extraDays = totalDays % Segments.Count;
        var cursor = ArrivalDate.Date;

        for (var index = 0; index < Segments.Count; index++)
        {
            var segmentDays = baseDays + (index < extraDays ? 1 : 0);
            Segments[index].StartsOn = cursor;
            Segments[index].EndsOn = cursor.AddDays(segmentDays - 1);
            cursor = Segments[index].EndsOn.AddDays(1);
        }
    }

    private bool TryValidateTrip(out string error)
    {
        if (DepartureDate.Date < ArrivalDate.Date)
        {
            error = Text("SetupInvalidDeparture");
            return false;
        }

        if ((DepartureDate.Date - ArrivalDate.Date).TotalDays >= 91)
        {
            error = Text("SetupMaxDays");
            return false;
        }

        var expectedStart = ArrivalDate.Date;
        foreach (var segment in Segments)
        {
            if (string.IsNullOrWhiteSpace(segment.City))
            {
                segment.ExpandCity();
                error = Text("SetupCityNames");
                return false;
            }
            // Same limits as BuilderTripSetupSegmentDto, including values supplied by suggestions.
            if (segment.City.Trim().Length > 120)
            {
                segment.ExpandCity();
                error = Text("KyotoSetupCityLimit");
                return false;
            }
            if (segment.HotelName.Trim().Length > 180 || segment.HotelAddress.Trim().Length > 300
                || segment.HotelPlaceId.Trim().Length > 160)
            {
                segment.ExpandHotel();
                error = Text("KyotoSetupHotelLimit");
                return false;
            }

            if ((segment.StartsOn.Date != expectedStart
                    && (ReferenceEquals(segment, Segments[0]) || segment.StartsOn.Date != expectedStart.AddDays(-1)))
                || segment.EndsOn.Date < segment.StartsOn.Date)
            {
                segment.ExpandCity();
                error = string.Format(Text("SetupCityOverlap"), segment.City);
                return false;
            }

            expectedStart = segment.EndsOn.Date.AddDays(1);
        }

        if (expectedStart != DepartureDate.Date.AddDays(1))
        {
            Segments[^1].ExpandCity();
            error = Text("SetupCityCoverage");
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed partial class BuilderSegmentViewModel : ObservableObject
{
    [ObservableProperty] private bool _isFree;
    [ObservableProperty] private bool _showSegmentDates;
    [ObservableProperty] private bool _showFirstCity;
    [ObservableProperty] private bool _showCityFields;
    [ObservableProperty] private bool _showHotelFields;
    public bool IsPaid => !IsFree;
    public bool ShowCitySummary => !ShowCityFields;
    public bool ShowHotelSummary => IsPaid && !ShowHotelFields;
    public bool CanAddHotel => IsFree && !ShowHotelFields;
    public bool CanChangeCity => IsFree && !ShowSegmentDates && !string.IsNullOrWhiteSpace(City);
    public bool CanFinishCity => IsPaid && !string.IsNullOrWhiteSpace(City);
    public string HotelSummary => !string.IsNullOrWhiteSpace(HotelName) ? HotelName.Trim()
        : !string.IsNullOrWhiteSpace(HotelAddress) ? HotelAddress.Trim()
        : LocalizationResourceManager.Instance["KyotoSetupHotel"];
    public string DateSummary
    {
        get
        {
            var culture = CultureInfo.CurrentCulture;
            var english = culture.TwoLetterISOLanguageName == "en";
            var format = english ? "MMM d" : "d MMM";
            if (StartsOn.Year != EndsOn.Year) format = english ? "MMM d, yyyy" : "d MMM yyyy";
            if (StartsOn == EndsOn) return StartsOn.ToString(format, culture);
            var sameMonth = StartsOn.Year == EndsOn.Year && StartsOn.Month == EndsOn.Month;
            var start = StartsOn.ToString(sameMonth && !english ? "%d" : format, culture);
            var end = EndsOn.ToString(sameMonth && english ? "%d" : format, culture);
            return $"{start}–{end}";
        }
    }

    public string EditCityLabel => string.Format(LocalizationResourceManager.Instance["KyotoSetupEditCity"], City, DateSummary);
    public string EditHotelLabel => string.IsNullOrWhiteSpace(City)
        ? HotelSummary : string.Format(LocalizationResourceManager.Instance["KyotoSetupEditHotel"], City, HotelSummary);

    internal void ConfigureLayout(bool free, bool multiple, bool first)
    {
        IsFree = free;
        ShowFirstCity = free && first;
        ShowSegmentDates = multiple;
        if (free || string.IsNullOrWhiteSpace(City)) ExpandCity();
        if (free && (!string.IsNullOrWhiteSpace(HotelName) || !string.IsNullOrWhiteSpace(HotelAddress)
            || !string.IsNullOrWhiteSpace(HotelPlaceId) || HotelLatitude.HasValue || HotelLongitude.HasValue))
            ExpandHotel();
        OnPropertyChanged(nameof(IsPaid));
        OnPropertyChanged(nameof(ShowHotelSummary));
        OnPropertyChanged(nameof(CanAddHotel));
        OnPropertyChanged(nameof(CanFinishCity));
        OnPropertyChanged(nameof(CanChangeCity));
    }

    [RelayCommand]
    internal void ExpandCity() => ShowCityFields = true;

    [RelayCommand]
    private void FinishCity()
    {
        if (!CanFinishCity) return;
        CitySuggestions.Clear();
        ShowCityFields = false;
    }

    partial void OnShowCityFieldsChanged(bool value) => OnPropertyChanged(nameof(ShowCitySummary));

    [RelayCommand]
    internal void ExpandHotel() => ShowHotelFields = true;

    [RelayCommand]
    private void FinishHotel()
    {
        if (IsFree) return;
        CancelHotelSearch();
        HotelSuggestions.Clear();
        ShowHotelFields = false;
    }

    partial void OnShowHotelFieldsChanged(bool value)
    {
        OnPropertyChanged(nameof(CanAddHotel));
        OnPropertyChanged(nameof(ShowHotelSummary));
    }

    public ObservableCollection<string> CitySuggestions { get; } = [];
    public ObservableCollection<PlaceSuggestionDto> HotelSuggestions { get; } = [];
    public CancellationTokenSource? HotelSearch { get; set; }
    public string HotelSessionToken { get; set; } = Guid.NewGuid().ToString();
    public bool ApplyingHotelSelection { get; set; }
    public void CancelHotelSearch() { HotelSearch?.Cancel(); HotelSearch = null; }
    partial void OnHotelNameChanged(string value)
    {
        if (IsFree && !string.IsNullOrWhiteSpace(value)) ExpandHotel();
        InvalidateHotel(cityChanged: false);
        OnPropertyChanged(nameof(HotelSummary));
        OnPropertyChanged(nameof(EditHotelLabel));
    }
    partial void OnHotelAddressChanged(string value)
    {
        if (IsFree && !string.IsNullOrWhiteSpace(value)) ExpandHotel();
        OnPropertyChanged(nameof(HotelSummary));
        OnPropertyChanged(nameof(EditHotelLabel));
    }
    partial void OnCityChanged(string value)
    {
        OnPropertyChanged(nameof(CanChangeCity));
        OnPropertyChanged(nameof(CanFinishCity));
        OnPropertyChanged(nameof(EditCityLabel));
        OnPropertyChanged(nameof(EditHotelLabel));
        InvalidateHotel(cityChanged: true);
    }

    partial void OnStartsOnChanged(DateTime value) => RefreshDates();
    partial void OnEndsOnChanged(DateTime value) => RefreshDates();
    private void RefreshDates()
    {
        OnPropertyChanged(nameof(DateSummary));
        OnPropertyChanged(nameof(EditCityLabel));
    }
    private void InvalidateHotel(bool cityChanged)
    {
        if (ApplyingHotelSelection) return;
        CancelHotelSearch();
        // A manually entered address is independent of spelling corrections to the name.
        if (cityChanged || !string.IsNullOrEmpty(HotelPlaceId) || HotelLatitude.HasValue || HotelLongitude.HasValue)
            HotelAddress = string.Empty;
        HotelPlaceId = string.Empty;
        HotelLatitude = null;
        HotelLongitude = null;
        HotelSuggestions.Clear();
    }
    [ObservableProperty] private string _city = string.Empty;
    [ObservableProperty] private DateTime _startsOn = DateTime.Today;
    [ObservableProperty] private DateTime _endsOn = DateTime.Today;
    [ObservableProperty] private string _hotelName = string.Empty;
    [ObservableProperty] private string _hotelAddress = string.Empty;
    [ObservableProperty] private decimal? _hotelLatitude;
    [ObservableProperty] private decimal? _hotelLongitude;
    [ObservableProperty] private string _hotelPlaceId = string.Empty;

    public BuilderTripSetupSegmentDto ToDto() => new(
        City.Trim(), DateOnly.FromDateTime(StartsOn), DateOnly.FromDateTime(EndsOn),
        string.IsNullOrWhiteSpace(HotelName) ? null : HotelName.Trim(),
        string.IsNullOrWhiteSpace(HotelAddress) ? null : HotelAddress.Trim(),
        HotelLatitude, HotelLongitude,
        string.IsNullOrWhiteSpace(HotelPlaceId) ? null : HotelPlaceId);

    public static BuilderSegmentViewModel FromDto(BuilderTripSetupSegmentDto dto) => new()
    {
        City = dto.City,
        StartsOn = dto.StartsOn.ToDateTime(TimeOnly.MinValue),
        EndsOn = dto.EndsOn.ToDateTime(TimeOnly.MinValue),
        HotelName = dto.HotelName ?? string.Empty,
        HotelAddress = dto.HotelAddress ?? string.Empty,
        HotelLatitude = dto.HotelLatitude,
        HotelLongitude = dto.HotelLongitude,
        HotelPlaceId = dto.HotelPlaceId ?? string.Empty
    };
}
