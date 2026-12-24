using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed record BuilderDestination(string City, string? District = null, string? Prefecture = null)
{
    public string Label
    {
        get
        {
            var name = (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, City) switch
            {
                ("es", "Tokyo") => "Tokio",
                ("es", "Kyoto") => "Kioto",
                _ => City
            };
            if (Prefecture is not null) name += $" ({Prefecture})";
            return District is null ? name : $"{name} · {District}";
        }
    }

    private string Aliases => CatalogSearch.CityKey(City) switch
    {
        "tokyo" => "Tokyo Tokio 東京",
        "kyoto" => "Kyoto Kioto 京都",
        "osaka" => "Osaka 大阪",
        _ => City
    };

    internal bool Matches(string query) => query.Split([' ', '·'], StringSplitOptions.RemoveEmptyEntries)
        .All(word => CultureInfo.InvariantCulture.CompareInfo.IndexOf($"{Aliases} {Label}", word,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);

    // YUKU imports use City, [Zone,] Japan. Never infer a district from a street address or a map pin.
    internal static IReadOnlyList<BuilderDestination> FromCatalog(MobileBootstrapDto catalog, AuthSessionService session)
    {
        if (!session.HasSession || !session.HasKnownValidAccess || session.CurrentUserId != catalog.Entitlements.UserId
            || CatalogAccess.Denial(session.CurrentUserId, session.CurrentTripId).Length > 0) return [];
        var grants = CatalogAccess.Active(session, catalog.Entitlements, DateTimeOffset.UtcNow);
        var destinations = new Dictionary<string, BuilderDestination>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in catalog.Recommendations)
        {
            if (!string.Equals(place.Provider, "YUKU", StringComparison.OrdinalIgnoreCase)
                || place.Id == Guid.Empty || place.DestinationId != catalog.Destination.Id
                || !CatalogAccess.Allows(grants, place)) continue;
            var parts = place.Neighborhood.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts[0].Length > 120) continue;
            var key = CatalogSearch.CityKey(parts[0]);
            if (key.Length == 0) continue;
            var city = key switch { "tokyo" => "Tokyo", "kyoto" => "Kyoto", "osaka" => "Osaka", _ => parts[0] };
            var end = parts[^1] is "Japan" or "Japón" or "日本" ? parts.Length - 1 : parts.Length;
            if (end == 0) continue;
            string? prefecture = null;
            if (end > 1 && (parts[end - 1].EndsWith(" Prefecture", StringComparison.OrdinalIgnoreCase)
                || parts[end - 1].EndsWith('県') || parts[end - 1].EndsWith('府') || parts[end - 1].EndsWith('都')))
                prefecture = parts[--end];
            var area = $"{key}|{prefecture}";
            destinations.TryAdd(area, new(city, Prefecture: prefecture));
            if (end == 2 && parts[1].Length <= 120 && CatalogSearch.CityKey(parts[1]) != key)
                destinations.TryAdd($"{area}|{parts[1]}", new(destinations[area].City, parts[1], prefecture));
        }
        return destinations.Values.OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}

public sealed partial class BuilderSetupViewModel
{
    private MobileBootstrapDto? _destinationCatalog;
    private BuilderSegmentViewModel? _choosingDestination;
    private IReadOnlyList<BuilderDestination> _available = [];
    [ObservableProperty] private string destinationQuery = "";
    [ObservableProperty] private IReadOnlyList<BuilderDestination> destinations = [];
    [ObservableProperty] private bool choosingDestination;
    [ObservableProperty] private bool loadingDestinations;
    [ObservableProperty] private bool canRetryDestinations;
    [ObservableProperty] private string destinationMessage = "";

    private async Task LoadDestinationsAsync(string token, bool refresh, CancellationToken ct)
    {
        bool Current() => !ct.IsCancellationRequested && SameOwner() && _setupContext == sessionService.ContextVersion;
        LoadingDestinations = true;
        try
        {
            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: ct);
            if (!Current()) return;
            _destinationCatalog = cached?.Value;
            if (refresh || _destinationCatalog is null)
            {
                var response = await bootstrapStore.RefreshResultAsync(token, cancellationToken: ct);
                if (!Current()) return;
                if (response.IsUnauthorized)
                {
                    await BuilderSetupNavigation.CloseAsync();
                    if (!Current()) return;
                    sessionService.Clear();
                    await Shell.Current.GoToAsync("//login");
                    return;
                }
                if (response.Status == ApiCallStatus.Forbidden) _destinationCatalog = null;
                else if (response.Value is not null) _destinationCatalog = response.Value;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { ClientDiagnostics.Record("setup_destinations_failed", exception: ex); }
        finally
        {
            LoadingDestinations = false;
            RefreshDestinations();
        }
    }

    [RelayCommand]
    private async Task RetryDestinationsAsync(CancellationToken ct)
    {
        if (!ChoosingDestination || !SameOwner()) return;
        var token = await sessionService.GetTokenAsync();
        if (SameOwner() && !string.IsNullOrEmpty(token)) await LoadDestinationsAsync(token, true, ct);
    }

    public void RefreshDestinations()
    {
        var current = SameOwner() && _setupContext == sessionService.ContextVersion;
        if (!current) _destinationCatalog = null;
        _available = _destinationCatalog is null ? [] : BuilderDestination.FromCatalog(_destinationCatalog, sessionService);
        CanRetryDestinations = _destinationCatalog is not { CatalogAvailable: true } || _available.Count == 0;
        FilterDestinations();
    }

    partial void OnDestinationQueryChanged(string value) => FilterDestinations();
    private void FilterDestinations()
    {
        Destinations = _available.Where(x => x.Matches(DestinationQuery)).ToArray();
        DestinationMessage = Destinations.Count != 0 ? "" : Text(_destinationCatalog is not { CatalogAvailable: true }
            ? "SetupDestinationUnavailable" : _available.Count == 0 ? "SetupNoDestinations" : "SetupNoMatch");
    }

    [RelayCommand]
    private async Task ShowDestinationsAsync(BuilderSegmentViewModel segment, CancellationToken ct)
    {
        if (!Segments.Contains(segment) || !CheckEditAccess()) return;
        _choosingDestination = segment;
        DestinationQuery = "";
        RefreshDestinations();
        ChoosingDestination = true;
        // A catalog synchronization can have completed while the traveler was editing dates.
        if (_destinationCatalog is not null)
        {
            try
            {
                var cached = await bootstrapStore.GetCachedAsync(cancellationToken: ct);
                if (ct.IsCancellationRequested || !ChoosingDestination || !ReferenceEquals(segment, _choosingDestination)) return;
                _destinationCatalog = cached?.Value;
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                ClientDiagnostics.Record("setup_destination_cache_failed", exception: ex);
                _destinationCatalog = null;
            }
            RefreshDestinations();
        }
    }

    [RelayCommand]
    public void CloseDestinations()
    {
        _choosingDestination = null;
        ChoosingDestination = false;
        RetryDestinationsCommand.Cancel();
    }

    [RelayCommand]
    private void SelectDestination(BuilderDestination choice)
    {
        if (_choosingDestination is not { } segment || !Segments.Contains(segment) || !CheckEditAccess()) return;
        RefreshDestinations();
        if (!_available.Contains(choice)) return;
        if (segment.City == choice.City && segment.Prefecture != choice.Prefecture)
            segment.ClearHotelForDestination();
        segment.City = choice.City;
        segment.District = choice.District;
        segment.Prefecture = choice.Prefecture;
        CloseDestinations();
    }

    private bool DestinationAllowed(BuilderSegmentViewModel segment) =>
        _baseline?.Segments.Any(old => old.City == segment.City && old.District == segment.District
            && old.Prefecture == segment.Prefecture) == true
        || _available.Contains(new(segment.City, segment.District, segment.Prefecture));
}
