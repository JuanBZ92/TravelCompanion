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
    MobileBootstrapStore bootstrapStore,
    MobileTodayStore todayStore,
    BuilderTripStore builderTripStore,
    ProductAnalyticsTracker analytics) : ViewModelBase
{
    private DateTime _arrivalDate = TripAppearance.Today(DateTimeOffset.UtcNow).ToDateTime(TimeOnly.MinValue);
    private DateTime _departureDate = TripAppearance.Today(DateTimeOffset.UtcNow).AddDays(6).ToDateTime(TimeOnly.MinValue);
    private BuilderTripSetupDto? _baseline;
    private long? _setupContext;
    private SaveBuilderTripSetupRequest? _lastAttempt;
    private bool _refreshRequired;
    private Guid? _tripId;
    private long? _hotelSuggestionsVersion;
    private readonly Dictionary<string, IReadOnlyList<PlaceSuggestionDto>> _hotelSearchCache = new(StringComparer.Ordinal);

    public ObservableCollection<BuilderSegmentViewModel> Segments { get; } = [];
    public ObservableCollection<string> SuggestedCities { get; } = [];
    public bool HasSuggestedCities => SuggestedCities.Count > 0;
    public bool IsEditing => _tripId.HasValue;
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    public string PrimaryButtonText => Text(_confirmed
        ? _returnPlace is null ? "RevSetupAgenda" : "RevSetupContinue"
        : IsEditing ? "SetupSave" : "SetupCreate");
    public bool CanChangeTrip => !_confirmed;
    public bool IsSaved => _confirmed;
    private bool _bindingTrip;
    internal bool SessionReplaced => !_bindingTrip && _owner is not null && _owner != sessionService.SyncScope;
    public string TransferInfo => Text(sessionService.IsFreeMapPreview ? "RevSetupFreeTimes" : "RevSetupPaidTimes");
    public int NightCount => (DepartureDate - ArrivalDate).Days;
    public string NightSummary => string.Format(Text(NightCount == 1 ? "RevSetupOneNight" : "RevSetupNights"), NightCount);

    public void RefreshLabels()
    {
        OnPropertyChanged(nameof(NightSummary));
        OnPropertyChanged(nameof(PrimaryButtonText));
        OnPropertyChanged(nameof(TransferInfo));
        foreach (var segment in Segments) segment.RefreshLabels();
    }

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
            OnPropertyChanged(nameof(NightSummary));
            OnPropertyChanged(nameof(NightCount));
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
                OnPropertyChanged(nameof(NightSummary));
                OnPropertyChanged(nameof(NightCount));
            }
        }
    }

    [RelayCommand]
    private Task LoadSetupAsync() => LoadAsync(async ct =>
    {
        if (_owner is null) CaptureOwner();
        if (!SameOwner())
        {
            ErrorMessage = Text("SetupSessionExpired");
            return;
        }
        var version = sessionService.ContextVersion;
        var token = await sessionService.GetTokenAsync();
        if (ct.IsCancellationRequested || !SameOwner() || version != sessionService.ContextVersion) return;
        if (string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = Text("SetupSessionExpired");
            return;
        }

        // Applying a day plan advances the trip revision without editing its bases.
        var setup = await builderTripStore.GetAsync(token, forceRefresh: sessionService.CurrentTripId.HasValue, cancellationToken: ct);
        if (ct.IsCancellationRequested || !SameOwner() || version != sessionService.ContextVersion) return;
        if (setup is null || setup.TripId != sessionService.CurrentTripId)
        {
            ErrorMessage = Text("SetupLoadFailed");
            return;
        }
        ApplySetup(setup);
        await LoadSuggestedCitiesAsync(token, ct);
    });

    private void ApplySetup(BuilderTripSetupDto setup)
    {
        CancelHotelSearches();
        // A cached setup can retain an earlier grant after editing was revoked.
        if (!sessionService.IsTrial || sessionService.CanEditItinerary || setup.TrialAccess is { CanEdit: false })
            sessionService.ApplyTrialAccess(setup.TrialAccess);
        _setupContext = sessionService.ContextVersion;
        SetTripId(setup.TripId);
        _baseline = setup;
        _refreshRequired = false;
        _saveAttempted = false;
        _lastAttempt = null;
        Segments.Clear();
        ArrivalDate = (setup.ArrivalDate ?? TripAppearance.Today(DateTimeOffset.UtcNow)).ToDateTime(TimeOnly.MinValue);
        DepartureDate = setup.DepartureDate?.ToDateTime(TimeOnly.MinValue) ?? ArrivalDate.AddDays(6);
        foreach (var segment in setup.Segments) Segments.Add(BuilderSegmentViewModel.FromDto(segment));
        if (Segments.Count == 0) AddDefaultSegment();
        RefreshTimeline();
    }

    private async Task RecoverConflictAsync(string token, CancellationToken ct)
    {
        _refreshRequired = true;
        bool Current() => !ct.IsCancellationRequested && CheckEditAccess();
        // Do not accept the offline fallback as evidence that the conflict is resolved.
        var fresh = await apiClient.GetBuilderTripSetupAsync(token, ct);
        if (!Current()) return;
        if (fresh is null || _baseline is not { } original || fresh.TripId != original.TripId
            || fresh.Revision <= original.Revision)
        {
            ErrorMessage = Text("SetupLoadFailed");
            return;
        }
        if (fresh.ArrivalDate == original.ArrivalDate && fresh.DepartureDate == original.DepartureDate
            && fresh.TimeZoneId == original.TimeZoneId && fresh.Segments.SequenceEqual(original.Segments))
        {
            _baseline = fresh;
            _refreshRequired = false;
            ErrorMessage = Text("SetupReviewChanges");
            return;
        }
        var reload = await Shell.Current.DisplayAlertAsync(Text("SetupEditTitle"), Text("SetupConflict"),
            Text("SetupReload"), Text("SetupKeepDraft"));
        if (!Current()) return;
        if (reload) ApplySetup(fresh);
        else ErrorMessage = Text("SetupDraftKept");
    }

    private async Task LoadSuggestedCitiesAsync(string token, CancellationToken cancellationToken)
    {
        bool Current() => !cancellationToken.IsCancellationRequested && SameOwner()
            && _setupContext == sessionService.ContextVersion;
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
            return;
        }

        var tripDayCount = (DepartureDate.Date - ArrivalDate.Date).Days + 1;
        if (Segments.Count >= tripDayCount)
        {
            ErrorMessage = Text("SetupTooManyCities");
            return;
        }

        // Keep the earlier stays and split just the last one. Both cities
        // include the day of departure, as required by TripCityScope.
        var previous = Segments[^1];
        var days = (DepartureDate.Date - previous.StartsOn.Date).Days;
        var change = previous.StartsOn.Date.AddDays(Math.Max(0, (days + 1) / 2));
        previous.EndsOn = change;
        Segments.Add(new BuilderSegmentViewModel
        {
            DatesExpanded = true,
            StartsOn = change,
            EndsOn = DepartureDate.Date
        });
        RefreshTimeline();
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
            Segments[index - 1].ClearTransport();
        }
        else
        {
            Segments[1].StartsOn = segment.StartsOn;
        }

        segment.CancelHotelSearch();
        segment.NextCity = null;
        Segments.RemoveAt(index);
        RefreshTimeline();
    }

    private bool CurrentHotelContext(BuilderSegmentViewModel segment, long version) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && sessionService.ContextVersion == version
        && (_owner is null || SameOwner()) && !_confirmed && Segments.Contains(segment);

    public async Task SearchHotelSuggestionsAsync(BuilderSegmentViewModel segment)
    {
        if (segment.ApplyingHotelSelection || !string.IsNullOrWhiteSpace(segment.HotelPlaceId)) return;
        var version = sessionService.ContextVersion;
        if (!CurrentHotelContext(segment, version)) return;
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

            if (cached?.Value.CatalogAvailable == false || !sessionService.CanSearchGooglePlaces)
            {
                segment.HotelNotice = StatusMessage = Text("SetupSearchUnavailable");
                return;
            }
            if (query.Length is < 3 or > 200 || city.Length > 120)
            {
                segment.HotelNotice = StatusMessage = Text("SetupNoHotels");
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
            if (results.Count == 0) segment.HotelNotice = StatusMessage = Text("SetupNoResults");
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception) { if (Current()) segment.HotelNotice = StatusMessage = Text("SetupSearchUnavailable"); }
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
                segment.HotelNotice = StatusMessage = Text("SetupHotelSelected");
                return;
            }

            ApplyHotelSelection(segment, hotel.Title, hotel.Neighborhood, hotel.Latitude, hotel.Longitude,
                hotel.ProviderPlaceId ?? suggestion.PlaceId);
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception) { if (Current()) segment.HotelNotice = StatusMessage = Text("SetupHotelSelected"); }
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
            segment.HotelNotice = null;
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
        if (sessionService.HasSession && sessionService.HasKnownValidAccess && _owner == sessionService.SyncScope
            && !sessionService.CanEditItinerary)
        {
            ErrorMessage = Text("ItemEditingUnavailable");
            return false;
        }
        if (_setupContext != sessionService.ContextVersion || _tripId != sessionService.CurrentTripId || !SameOwner())
        {
            ErrorMessage = Text("SetupSessionExpired");
            return false;
        }
        return sessionService.CanEditItinerary;
    }

    [RelayCommand]
    private Task SaveSetupAsync() => LoadAsync(async ct =>
    {
        if (_finished) return;
        if (_confirmed)
        {
            await ContinueAfterSaveAsync(ct);
            return;
        }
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
        if (_refreshRequired)
        {
            await RecoverConflictAsync(token, ct);
            return;
        }
        if (Segments.Count == 0)
        {
            ErrorMessage = Text("SetupCityRequired");
            return;
        }

        if (!TryValidateTripDates(out var validationError))
        {
            ErrorMessage = validationError;
            return;
        }

        CancelHotelSearches();
        var draft = new SaveBuilderTripSetupRequest(
            DateOnly.FromDateTime(ArrivalDate),
            DateOnly.FromDateTime(DepartureDate),
            _baseline.TimeZoneId,
            _baseline.Revision,
            Segments.Select(item => item.ToDto()).ToArray());
        // Keep the key after a timeout. Any changed field or revision is a
        // distinct request, even if it is submitted with the retry button.
        var request = _lastAttempt is { } previous && previous.ArrivalDate == draft.ArrivalDate
            && previous.DepartureDate == draft.DepartureDate && previous.TimeZoneId == draft.TimeZoneId
            && previous.ExpectedRevision == draft.ExpectedRevision && previous.Segments.SequenceEqual(draft.Segments)
                ? previous : draft with { OperationId = Guid.NewGuid() };
        _lastAttempt = request;
        BuilderTripSetupDto? result;
        try { result = await apiClient.SaveBuilderTripSetupAsync(token, request, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            if (!ct.IsCancellationRequested && CheckEditAccess())
                await RecoverConflictAsync(token, ct);
            return;
        }
        if (ct.IsCancellationRequested || !CheckEditAccess()) return;
        if (result is not { IsConfigured: true, TripId: { } savedTrip } || savedTrip == Guid.Empty
            || _tripId.HasValue && _tripId != savedTrip || result.Revision <= request.ExpectedRevision)
        {
            ErrorMessage = Text("SetupLoadFailed");
            return;
        }

        var isNewTrip = !_tripId.HasValue;
        _baseline = result;
        _bindingTrip = true;
        try
        {
            sessionService.ApplyTrialAccess(result.TrialAccess);
            sessionService.MarkTripConfigured(savedTrip, result.Destination);
            CaptureOwner();
        }
        finally { _bindingTrip = false; }
        _confirmed = true;
        SetTripId(savedTrip);
        _setupContext = sessionService.ContextVersion;
        OnPropertyChanged(nameof(CanChangeTrip));
        OnPropertyChanged(nameof(IsSaved));
        OnPropertyChanged(nameof(PrimaryButtonText));
        var configuredVersion = _setupContext.Value;
        await bootstrapStore.ApplyConfirmedAsync(configuredVersion, result.Revision, async () =>
        {
            await builderTripStore.SaveAsync(result, ct);
            if (configuredVersion != sessionService.ContextVersion) return false;
            await todayStore.InvalidateAllAsync();
            if (configuredVersion != sessionService.ContextVersion) return false;
            var schedule = result.Schedule ?? (await apiClient.GetBuilderTripSetupAsync(token!, ct))?.Schedule;
            return configuredVersion == sessionService.ContextVersion && schedule is not null
                && schedule.Revision >= result.Revision && await bootstrapStore.RebindTripAsync(schedule, ct);
        });
        if (!SameOwner() || ct.IsCancellationRequested) return;
        if (Shell.Current is AppShell shell) shell.ApplySessionTabs(sessionService);
        if (isNewTrip) await analytics.TrackAsync("trip_created", "setup", tripId: result.TripId, cancellationToken: ct);
        await ContinueAfterSaveAsync(ct);
    });

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (IsBusy || _finished) return;
        var fromPlace = _returnPlace is not null && !_confirmed;
        _returnPlace = null;
        if (!await CloseSetupAsync() || fromPlace) return;
        await Shell.Current.GoToAsync(IsEditing ? "//main/schedule" : "//main/map");
    }

    private async Task<bool> CloseSetupAsync()
    {
        // Popping the modal can resume the underlying page and invalidate its session.
        await BuilderSetupNavigation.CloseAsync();
        _finished = true;
        if (sessionService.HasSession)
        {
            if (sessionService.HasKnownValidAccess)
            {
                if (!SameOwner()) return false;
                // A tab can retain its own page stack. The pre-trip detail
                // would otherwise be blocked the next time Explore is opened.
                if (_confirmed && Shell.Current.Navigation.NavigationStack.LastOrDefault() is RecommendationDetailPage)
                    await Shell.Current.GoToAsync("..");
                return SameOwner();
            }
            if (_owner != sessionService.SyncScope) return false;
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
        OnPropertyChanged(nameof(PrimaryButtonText));
    }

    private void AddDefaultSegment() => Segments.Add(new BuilderSegmentViewModel
    {
        DatesExpanded = true,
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

    private void RefreshTimeline()
    {
        for (var index = 0; index < Segments.Count; index++)
        {
            Segments[index].NextCity = Segments.ElementAtOrDefault(index + 1);
            Segments[index].CanRemove = Segments.Count > 1;
        }
    }

    private bool TryValidateTripDates(out string error)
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
                error = Text("SetupCityNames");
                return false;
            }

            if ((segment.StartsOn.Date != expectedStart
                    && (ReferenceEquals(segment, Segments[0]) || segment.StartsOn.Date != expectedStart.AddDays(-1)))
                || segment.EndsOn.Date < segment.StartsOn.Date)
            {
                error = string.Format(Text("SetupCityOverlap"), segment.City);
                return false;
            }

            expectedStart = segment.EndsOn.Date.AddDays(1);
        }

        if (expectedStart != DepartureDate.Date.AddDays(1))
        {
            error = Text("SetupCityCoverage");
            return false;
        }

        var route = Segments.Select(segment => segment.ToDto()).ToArray();
        foreach (var segment in route.Where(segment => segment.TransportToNextCity is not null))
        {
            var cities = TripCityScope.TransferRoute(route, segment.EndsOn);
            if (cities.Count != 2 || !string.Equals(cities[0], segment.City, StringComparison.OrdinalIgnoreCase))
            {
                error = string.Format(Text("RevSetupSharedDay"), segment.City);
                return false;
            }
        }
        foreach (var segment in Segments)
        {
            if (segment.HasTransport && segment.HasTimes &&
                (segment.LeaveTime is not { } start || segment.ArriveTime is not { } end || start >= end
                    || start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0))
            {
                error = string.Format(Text("RevSetupInvalidTimes"), segment.City);
                return false;
            }
        }

        error = string.Empty;
        return true;
    }
}

public sealed partial class BuilderSegmentViewModel : ObservableObject
{
    private static readonly string[] TransportCodes = ["none", "train", "bus", "flight", "car", "ferry", "other"];
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    public string[] TransportChoices => TransportCodes.Select(code => Text("RevSetupMode_" + code)).ToArray();
    public bool HasTransport => TransportIndex > 0 && TransportIndex < TransportCodes.Length;
    public string TransportCaption => HasTransport ? Text("RevSetupMode_" + TransportCodes[TransportIndex]) : Text("RevSetupTransport");
    public string HotelCaption => string.IsNullOrWhiteSpace(HotelName) ? Text("RevSetupHotel") : HotelName;
    [ObservableProperty] private bool _canRemove;
    private BuilderSegmentViewModel? _nextCity;
    internal BuilderSegmentViewModel? NextCity
    {
        get => _nextCity;
        set
        {
            if (ReferenceEquals(_nextCity, value)) return;
            if (_nextCity is not null) _nextCity.PropertyChanged -= OnNextCityChanged;
            _nextCity = value;
            if (_nextCity is not null) _nextCity.PropertyChanged += OnNextCityChanged;
            OnPropertyChanged(nameof(HasNextCity));
            OnPropertyChanged(nameof(NightSummary));
        }
    }

    private void OnNextCityChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StartsOn)) OnPropertyChanged(nameof(NightSummary));
    }

    public bool HasNextCity => NextCity is not null;
    public string CityCaption => string.IsNullOrWhiteSpace(City) ? Text("SetupCity") : City;
    public string DateRange
    {
        get
        {
            var culture = LocalizationResourceManager.Instance.CurrentCulture;
            return StartsOn.Date == EndsOn.Date ? StartsOn.ToString("d MMM", culture)
                : StartsOn.ToString("d MMM", culture) + " – " + EndsOn.ToString("d MMM", culture);
        }
    }

    public string NightSummary
    {
        get
        {
            // Older stays may end on the day before the next one begins.
            var nights = Math.Max(0, ((NextCity?.StartsOn ?? EndsOn).Date - StartsOn.Date).Days);
            return string.Format(Text(nights == 1 ? "RevSetupOneNight" : "RevSetupNights"), nights);
        }
    }

    [ObservableProperty] private bool _datesExpanded;
    [RelayCommand]
    private void ToggleDates() => DatesExpanded = !DatesExpanded;
    [ObservableProperty] private bool _hotelExpanded;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasHotelNotice))] private string? _hotelNotice;
    public bool HasHotelNotice => !string.IsNullOrWhiteSpace(HotelNotice);
    [ObservableProperty] private bool _transportExpanded;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TransportCaption)), NotifyPropertyChangedFor(nameof(HasTransport))]
    private int _transportIndex;
    [ObservableProperty] private bool _hasTimes;
    [ObservableProperty] private TimeSpan? _leaveTime;
    [ObservableProperty] private TimeSpan? _arriveTime;

    [RelayCommand]
    private void ToggleHotel()
    {
        HotelExpanded = !HotelExpanded;
        if (HotelExpanded) return;
        CancelHotelSearch();
        HotelSuggestions.Clear();
    }

    [RelayCommand]
    private void ToggleTransport() => TransportExpanded = !TransportExpanded;

    internal void ClearTransport()
    {
        TransportIndex = 0;
        LeaveTime = ArriveTime = null;
        HasTimes = TransportExpanded = false;
    }

    internal void RefreshLabels()
    {
        var index = TransportIndex;
        OnPropertyChanged(nameof(CityCaption));
        OnPropertyChanged(nameof(DateRange));
        OnPropertyChanged(nameof(NightSummary));
        OnPropertyChanged(nameof(HotelCaption));
        OnPropertyChanged(nameof(TransportCaption));
        OnPropertyChanged(nameof(TransportChoices));
        TransportIndex = index;
    }

    public ObservableCollection<string> CitySuggestions { get; } = [];
    public ObservableCollection<PlaceSuggestionDto> HotelSuggestions { get; } = [];
    public CancellationTokenSource? HotelSearch { get; set; }
    public string HotelSessionToken { get; set; } = Guid.NewGuid().ToString();
    public bool ApplyingHotelSelection { get; set; }
    public void CancelHotelSearch() { HotelSearch?.Cancel(); HotelSearch = null; }
    partial void OnHotelNameChanged(string value) => InvalidateHotel(cityChanged: false);
    partial void OnCityChanged(string value) => InvalidateHotel(cityChanged: true);
    partial void OnHotelAddressChanged(string value)
    {
        if (ApplyingHotelSelection) return;
        // A manually corrected address cannot keep pointing to the former pin.
        CancelHotelSearch();
        HotelNotice = null;
        HotelPlaceId = string.Empty;
        HotelLatitude = null;
        HotelLongitude = null;
    }
    private void InvalidateHotel(bool cityChanged)
    {
        if (ApplyingHotelSelection) return;
        CancelHotelSearch();
        HotelNotice = null;
        // A manually entered address is independent of spelling corrections to the name.
        if (cityChanged || !string.IsNullOrEmpty(HotelPlaceId) || HotelLatitude.HasValue || HotelLongitude.HasValue)
            HotelAddress = string.Empty;
        HotelPlaceId = string.Empty;
        HotelLatitude = null;
        HotelLongitude = null;
        HotelSuggestions.Clear();
    }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CityCaption))] private string _city = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DateRange)), NotifyPropertyChangedFor(nameof(NightSummary))]
    private DateTime _startsOn = DateTime.Today;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DateRange)), NotifyPropertyChangedFor(nameof(NightSummary))]
    private DateTime _endsOn = DateTime.Today;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HotelCaption))] private string _hotelName = string.Empty;
    [ObservableProperty] private string _hotelAddress = string.Empty;
    [ObservableProperty] private decimal? _hotelLatitude;
    [ObservableProperty] private decimal? _hotelLongitude;
    [ObservableProperty] private string _hotelPlaceId = string.Empty;

    public BuilderTripSetupSegmentDto ToDto() => new(
        City.Trim(), DateOnly.FromDateTime(StartsOn), DateOnly.FromDateTime(EndsOn),
        string.IsNullOrWhiteSpace(HotelName) ? null : HotelName.Trim(),
        string.IsNullOrWhiteSpace(HotelAddress) ? null : HotelAddress.Trim(),
        HotelLatitude, HotelLongitude,
        string.IsNullOrWhiteSpace(HotelPlaceId) ? null : HotelPlaceId,
        HasTransport ? TransportCodes[TransportIndex] : null,
        HasTransport && HasTimes && LeaveTime is { } start ? TimeOnly.FromTimeSpan(start) : null,
        HasTransport && HasTimes && ArriveTime is { } end ? TimeOnly.FromTimeSpan(end) : null);

    public static BuilderSegmentViewModel FromDto(BuilderTripSetupSegmentDto dto) => new()
    {
        City = dto.City,
        StartsOn = dto.StartsOn.ToDateTime(TimeOnly.MinValue),
        EndsOn = dto.EndsOn.ToDateTime(TimeOnly.MinValue),
        HotelName = dto.HotelName ?? string.Empty,
        HotelAddress = dto.HotelAddress ?? string.Empty,
        HotelLatitude = dto.HotelLatitude,
        HotelLongitude = dto.HotelLongitude,
        HotelPlaceId = dto.HotelPlaceId ?? string.Empty,
        TransportIndex = Math.Max(0, Array.IndexOf(TransportCodes, dto.TransportToNextCity)),
        HasTimes = dto.TransferDeparture.HasValue || dto.TransferArrival.HasValue,
        LeaveTime = dto.TransferDeparture?.ToTimeSpan(),
        ArriveTime = dto.TransferArrival?.ToTimeSpan()
    };
}
