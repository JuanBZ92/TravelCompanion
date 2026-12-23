using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

// Both catalogs feed one order and one selection. Never pass a paid catalog to the Free preview.
public sealed partial class ExploreViewModel(
    AuthSessionService session, FreeMapViewModel free, MapViewModel paid,
    FavoritesService favorites, BuilderTripStore trips, MobileTodayStore days)
    : ViewModelBase, ISessionStateResettable
{
    private CancellationTokenSource? _appearance;
    private (string Scope, bool Free, string Culture)? _scope;
    private DateOnly? _enteredOn;
    private string? _selectedKey;
    private string? _slug;
    private bool _list;
    private bool _locked;
    private string _query = "";
    private int _searchId;
    private IReadOnlyList<ExplorePlace> _source = [];
    private IReadOnlyList<ExploreCity> _cities = [];
    private (string, bool, string) CurrentScope => (session.SyncScope, session.IsFreeMapPreview,
        LocalizationResourceManager.Instance.CurrentCulture.Name);
    private bool Current => _appearance is { IsCancellationRequested: false } && _scope == CurrentScope
        && ExploreMapLayout.CanRead(session);
    private ViewModelBase Provider => IsFree ? free : paid;
    public bool IsFree => _scope?.Free == true;
    public ExploreCity? City => _cities.FirstOrDefault(c => c.Slug == _slug);
    public bool AtCities => City == null;
    public bool InCity => !AtCities;
    public bool ShowList => InCity && _list && !ShowLocked;
    public bool ShowMap => InCity && !ShowList;
    public bool ShowLocked => _locked && Selected?.Locked == true;
    public bool ShowResults => InCity && !ShowLocked;
    public bool ShowFree => IsFree && InCity && _source.Any(p => !p.Locked);
    public string FreeLabel => string.Format(Text("ExploreAccessible"), _source.Count(p => !p.Locked));
    public string CountText => ExploreCatalog.CountText(Results.Count);
    public bool ShowEmpty => !IsBusy && !HasError && (AtCities ? Cities.Count == 0 : Results.Count == 0);
    public string SearchHint => Text(AtCities ? "ExploreCitySearch" : "UxMapSearch");
    public IReadOnlyList<ExploreCity> Cities => _query.Length == 0 || !AtCities ? _cities :
        _cities.Where(c => ExploreCatalog.Slug(c.Name).Contains(ExploreCatalog.Slug(_query)) ||
            c.Japanese.Contains(_query, StringComparison.Ordinal)).ToArray();
    public IReadOnlyList<ExplorePlace> Results { get; private set; } = [];
    public ExplorePlace? Selected => _selectedKey == null ? null : Results.FirstOrDefault(p => p.Key == _selectedKey);
    internal ExploreFilter Filter { get; private set; }
    public string Query
    {
        get => _query;
        set
        {
            if (!SetProperty(ref _query, value ?? "")) return;
            CancelSearch();
            ApplyFilter();
        }
    }

    private static string Text(string key) => LocalizationResourceManager.Instance[key];

    public async Task ActivateAsync(bool refresh = false)
    {
        Deactivate();
        if (_scope != CurrentScope) ResetForNewSession();
        _scope = CurrentScope;
        var appearance = _appearance = new CancellationTokenSource();
        var ct = appearance.Token;
        if (!Current) { ResetForNewSession(); return; }
        Provider.PropertyChanged += OnSourceChanged;
        try
        {
            IsBusy = true;
            ErrorMessage = null;
            var today = TripAppearance.Today(DateTimeOffset.UtcNow);
            if (IsFree)
            {
                if (_slug == null) await free.LoadCityIndexAsync(refresh);
                else if (refresh) await free.RefreshCommand.ExecuteAsync(null);
                else await free.LoadCommand.ExecuteAsync(null);
                if (_slug != null && !ct.IsCancellationRequested && Current && (refresh || free.Cities.Any(c => c.PlaceCount is null)))
                    await free.RefreshCitiesAsync(ct);
            }
            else if (refresh) await paid.LoadNearbyRecommendationsCommand.ExecuteAsync(null);
            else await paid.EnsureLoadedAsync();
            if (ct.IsCancellationRequested || !Current) return;
            Rebuild();
            if (_enteredOn == today || session.CurrentTripId is null || _cities.Count == 0) return;
            var city = session.IsBuilder
                ? TripAppearance.DayBase(await trips.GetLocalSetupAsync(), today)?.City
                : (await days.GetCachedAsync(today))?.Value.City;
            if (ct.IsCancellationRequested || !Current) return;
            _enteredOn = today;
            if (!string.IsNullOrWhiteSpace(city) && _cities.FirstOrDefault(c => c.Slug == ExploreCatalog.Slug(city)) is { } choice)
                OpenCity(choice);
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested && Current) ErrorMessage = Text("MapLoadError");
        }
        finally
        {
            if (ReferenceEquals(_appearance, appearance))
            {
                IsBusy = Provider.IsBusy;
                OnPropertyChanged(nameof(ShowEmpty));
            }
        }
    }

    public void Deactivate()
    {
        free.PropertyChanged -= OnSourceChanged;
        paid.PropertyChanged -= OnSourceChanged;
        _appearance?.Cancel();
        _appearance?.Dispose();
        _appearance = null;
        if (IsFree) { free.CancelCityLoad(); free.CancelLoading(); }
        else paid.CancelLoading();
        CancelSearch();
    }

    public void ResetForNewSession()
    {
        Deactivate();
        _scope = null;
        _cities = [];
        _source = [];
        _enteredOn = null;
        _slug = null;
        ResetFilters();
        ResetLoadState();
        ApplyFilter();
    }

    public void CheckAccess()
    {
        if (_appearance == null) return;
        if (!Current)
        {
            ResetForNewSession();
            ErrorMessage = Text("MapSessionRequired");
            return;
        }
        if (!IsFree) paid.CheckAccess(DateTimeOffset.UtcNow);
    }

    private void OnSourceChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!Current) return;
        if (args.PropertyName is nameof(FreeMapViewModel.Preview) or nameof(FreeMapViewModel.SelectedCity)
            or nameof(MapViewModel.MapRecommendations) or nameof(IsBusy) or nameof(ErrorMessage))
            Rebuild();
    }

    private void Rebuild()
    {
        if (!Current) return;
        ErrorMessage = Provider.ErrorMessage ?? (!IsFree && paid.CatalogUnavailable ? Text("MapLoadError") : null);
        IsBusy = Provider.IsBusy;
        _cities = IsFree ? free.Cities.Select(c => new ExploreCity(c.Slug, c.Name, c.PlaceCount) { FreeCount = c.FreeCount }).ToArray()
            : ExploreCatalog.Cities(paid.MapRecommendations);
        if (City == null) _slug = null;
        var saved = favorites.Snapshot();
        _source = _slug == null ? [] : IsFree ? ExploreCatalog.Preview(free.Preview, _slug, saved)
            : ExploreCatalog.Paid(paid.MapRecommendations, _slug, saved);
        ApplyFilter();
    }

    public void OpenCity(ExploreCity city)
    {
        if (!Current || City == city || !_cities.Contains(city)) return;
        ResetFilters();
        _slug = city.Slug;
        if (IsFree && free.Cities.FirstOrDefault(c => c.Slug == _slug) is { } choice)
        {
            free.ExploreCity(choice);
        }
        Rebuild();
    }

    public void ReturnToCities()
    {
        if (IsFree) free.CancelCityLoad();
        ResetFilters();
        _slug = null;
        Rebuild();
    }

    private void ResetFilters()
    {
        CancelSearch();
        _selectedKey = null;
        _list = false;
        _locked = false;
        _query = "";
        Filter = ExploreFilter.All;
        OnPropertyChanged(nameof(Query));
    }

    public void ToggleList(bool list)
    {
        _list = list;
        _locked = false;
        NotifyPresentation();
    }

    internal void SetFilter(ExploreFilter filter)
    {
        CancelSearch();
        _locked = false;
        Filter = filter;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        Results = ExploreCatalog.Filter(_source, Filter, _query);
        if (Selected == null) { _selectedKey = null; _locked = false; }
        OnPropertyChanged(nameof(Cities));
        OnPropertyChanged(nameof(City));
        OnPropertyChanged(nameof(AtCities));
        OnPropertyChanged(nameof(InCity));
        OnPropertyChanged(nameof(IsFree));
        OnPropertyChanged(nameof(FreeLabel));
        OnPropertyChanged(nameof(ShowFree));
        OnPropertyChanged(nameof(SearchHint));
        NotifyResults();
    }

    private void NotifyResults()
    {
        OnPropertyChanged(nameof(Results));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(ShowEmpty));
        NotifyPresentation();
    }

    private void NotifyPresentation()
    {
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(ShowLocked));
        OnPropertyChanged(nameof(ShowResults));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(ShowMap));
    }

    private void CancelSearch()
    {
        _searchId++;
        StatusMessage = null;
        paid.CancelSearch();
    }

    public async Task SearchExternalAsync()
    {
        if (!Current || IsFree || City is not { } city || Results.Count > 0 || Filter != ExploreFilter.All ||
            !paid.CanSearchGoogle || _query.Trim().Length < 3) return;
        var id = ++_searchId;
        try
        {
            var results = await paid.SearchInCityAsync(city.Name, _query);
            if (id != _searchId || !Current || City != city) return;
            var saved = favorites.Snapshot();
            Results = ExploreCatalog.Paid(results, city.Slug, saved);
            if (Results.Count == 0) Results = ExploreCatalog.Paid(results, city.Slug, saved, external: true);
            StatusMessage = paid.StatusMessage;
            NotifyResults();
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (id == _searchId && Current) StatusMessage = Text("MapSearchFailed"); }
    }

    public void CloseLocked()
    {
        _locked = false;
        NotifyPresentation();
    }

    [RelayCommand]
    private async Task OpenPlaceAsync(ExplorePlace? row)
    {
        if (!Current || row == null || !Results.Contains(row)) return;
        _selectedKey = row.Key;
        _locked = row.Locked;
        NotifyPresentation();
        if (_locked || row.Place is not { } place || City is null) return;
        var args = new ShellNavigationQueryParameters { ["Recommendation"] = place, ["IsUnlocked"] = true };
        if (IsFree)
        {
            if (row.Marker is null || free.Preview is not { } preview || preview.City.Slug != _slug ||
                !preview.Markers.Contains(row.Marker)) return;
            args["FreeMarker"] = row.Marker;
            args["FreeCity"] = preview.City.Slug;
        }
        await Shell.Current.GoToAsync(nameof(RecommendationDetailPage), args);
    }

    [RelayCommand]
    private async Task SaveAsync(ExplorePlace? row)
    {
        if (!Current || row?.CanSave != true || !Results.Contains(row)) return;
        var scope = _scope;
        try { await favorites.ToggleAsync(row.Place!.Id); }
        catch (Exception) { if (Current && _scope == scope) StatusMessage = Text("ExploreSaveError"); }
        if (Current && _scope == scope) Rebuild();
    }
}
