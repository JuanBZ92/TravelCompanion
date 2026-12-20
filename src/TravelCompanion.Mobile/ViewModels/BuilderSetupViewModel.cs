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
    private long? _setupContext;
    private bool _refreshRequired;
    private Guid? _tripId;
    private long? _hotelSuggestionsVersion;
    private readonly Dictionary<string, IReadOnlyList<PlaceSuggestionDto>> _hotelSearchCache = new(StringComparer.Ordinal);

    public ObservableCollection<BuilderSegmentViewModel> Segments { get; } = [];
    public ObservableCollection<string> SuggestedCities { get; } = [];
    public bool HasSuggestedCities => SuggestedCities.Count > 0;
    public bool IsEditing => _tripId.HasValue;
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    public string HeaderEyebrow => Text(IsEditing ? "SetupEditEyebrow" : "SetupCreateEyebrow");
    public string HeaderTitle => Text(IsEditing ? "SetupEditTitle" : "SetupCreateTitle");
    public string HeaderDescription => Text(IsEditing ? "SetupEditDescription" : "SetupCreateDescription");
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

        // Applying a day plan advances the trip revision without editing its bases.
        var setup = await builderTripStore.GetAsync(token, forceRefresh: sessionService.CurrentTripId.HasValue, cancellationToken: ct);
        if (ct.IsCancellationRequested || version != sessionService.ContextVersion) return;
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
        sessionService.ApplyTrialAccess(setup.TrialAccess);
        _setupContext = sessionService.ContextVersion;
        SetTripId(setup.TripId);
        _baseline = setup;
        _refreshRequired = false;
        _saveAttempted = false;
        Segments.Clear();
        ArrivalDate = setup.ArrivalDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today;
        DepartureDate = setup.DepartureDate?.ToDateTime(TimeOnly.MinValue) ?? DateTime.Today.AddDays(6);
        foreach (var segment in setup.Segments) Segments.Add(BuilderSegmentViewModel.FromDto(segment));
        if (Segments.Count == 0) AddDefaultSegment();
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
        var cached = await bootstrapStore.GetCachedAsync(cancellationToken: cancellationToken);
        var bootstrap = cached?.Value;
        if (bootstrap is null)
        {
            try
            {
                var result = await bootstrapStore.RefreshResultAsync(token, cancellationToken: cancellationToken);
                if (result.IsUnauthorized)
                {
                    await BuilderSetupNavigation.CloseAsync();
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

        Segments.Add(new BuilderSegmentViewModel
        {
            StartsOn = DepartureDate.Date,
            EndsOn = DepartureDate.Date
        });
        RedistributeSegmentDates();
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

        Segments.RemoveAt(index);
    }

    private bool CurrentHotelContext(BuilderSegmentViewModel segment, long version) =>
        sessionService.HasSession && sessionService.HasKnownValidAccess && sessionService.ContextVersion == version
        && Segments.Contains(segment);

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

        var request = new SaveBuilderTripSetupRequest(
            DateOnly.FromDateTime(ArrivalDate),
            DateOnly.FromDateTime(DepartureDate),
            _baseline.TimeZoneId,
            _baseline.Revision,
            Segments.Select(item => item.ToDto()).ToList());
        BuilderTripSetupDto? result;
        try { result = await apiClient.SaveBuilderTripSetupAsync(token, request, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Conflict)
        {
            if (!ct.IsCancellationRequested && CheckEditAccess())
                await RecoverConflictAsync(token, ct);
            return;
        }
        if (!CheckEditAccess()) return;
        if (result?.TripId is null)
        {
            ErrorMessage = Text("SetupDateGaps");
            return;
        }

        var isNewTrip = !_tripId.HasValue;
        _baseline = result;
        sessionService.ApplyTrialAccess(result.TrialAccess);
        SetTripId(result.TripId);
        sessionService.MarkTripConfigured(result.TripId.Value, result.Destination);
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
        var pending = pendingStore.Take();
        if (pending is not null)
        {
            await Shell.Current.GoToAsync(nameof(ItineraryItemEditorPage), new Dictionary<string, object> { ["Recommendation"] = pending });
        }
        else
        {
            await Shell.Current.GoToAsync("//main/schedule", new ShellNavigationQueryParameters { ["InitialDate"] = DateOnly.FromDateTime(ArrivalDate) });
        }
    });

    [RelayCommand]
    private async Task CancelAsync()
    {
        pendingStore.Clear();
        if (!await CloseSetupAsync(_setupContext ?? sessionService.ContextVersion)) return;
        await Shell.Current.GoToAsync(IsEditing ? "//main/schedule" : "//main/map");
    }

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
        OnPropertyChanged(nameof(HeaderEyebrow));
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

        error = string.Empty;
        return true;
    }
}

public sealed partial class BuilderSegmentViewModel : ObservableObject
{
    public ObservableCollection<string> CitySuggestions { get; } = [];
    public ObservableCollection<PlaceSuggestionDto> HotelSuggestions { get; } = [];
    public CancellationTokenSource? HotelSearch { get; set; }
    public string HotelSessionToken { get; set; } = Guid.NewGuid().ToString();
    public bool ApplyingHotelSelection { get; set; }
    public void CancelHotelSearch() { HotelSearch?.Cancel(); HotelSearch = null; }
    partial void OnHotelNameChanged(string value) => InvalidateHotel(cityChanged: false);
    partial void OnCityChanged(string value) => InvalidateHotel(cityChanged: true);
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
