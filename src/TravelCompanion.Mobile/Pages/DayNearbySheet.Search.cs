using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Mobile.Pages.EditorialUi;

namespace TravelCompanion.Mobile.Pages;

internal sealed partial class DayNearbySheet
{
    private CancellationTokenSource? _search;
    private string _searchSession = Guid.NewGuid().ToString();
    private bool CanUseGoogle => _model.CanEditSelectedDay && !_session.IsFreeMapPreview
        && _session.HasKnownValidAccess && _session.CanSearchGooglePlaces;

    // Let the list use the map's space while the keyboard is open. Leave the filters reachable.
    private void SetSearchFocused(bool focused) =>
        RowDefinitions[0].Height = focused ? new GridLength(62) : new GridLength(42, GridUnitType.Star);

    private void AddActivitySearch(DayNearbyResult result, Grid header, CollectionView list)
    {
        var query = new Entry
        {
            Placeholder = TextResource("ExploreSearch"), FontFamily = "Outfit", FontSize = 16,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing, ReturnType = ReturnType.Search,
            MinimumHeightRequest = 48, MaxLength = 200, Text = Selection.Query, IsTextPredictionEnabled = false
        };
        query.SetDynamicResource(Entry.TextColorProperty, "RevInk");
        query.SetDynamicResource(Entry.PlaceholderColorProperty, "RevMuted");
        SemanticProperties.SetDescription(query, query.Placeholder);
        header.RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)];
        header.Add(query, 0, 1);
        Grid.SetColumnSpan(query, 2);
        var provider = new VerticalStackLayout { Spacing = 4 };
        list.Header = provider;
        query.Focused += (_, _) => SetSearchFocused(true);
        query.Unfocused += (_, _) => SetSearchFocused(false);
        query.TextChanged += async (_, e) =>
        {
            if (!Current(result) || !ReferenceEquals(header.Parent, _body)) return;
            Selection = Selection with { Query = e.NewTextValue ?? "", FirstVisiblePlace = null };
            var places = result.Search(Selection.Filter, Selection.Query);
            CloseMapCards();
            list.ItemsSource = places;
            _map.UpdateSuggestions(places);
            await OfferProviderAsync(result, query, provider, places.Count);
        };
        query.Completed += (_, _) => query.Unfocus();
        _ = OfferProviderAsync(result, query, provider, result.Search(Selection.Filter, Selection.Query).Count);
    }

    private Task OfferProviderAsync(DayNearbyResult result, Entry entry, VerticalStackLayout provider, int count)
    {
        _search?.Cancel();
        provider.Clear();
        var query = (entry.Text ?? "").Trim();
        if (result.Offline) provider.Add(Text(TextResource("RevNearbyOffline"), 13));
        if (query.Length < 3 || !CanUseGoogle || result.Offline)
        {
            if (count == 0) provider.Add(Text(TextResource("MapSearchEmpty"), 15));
            return Task.CompletedTask;
        }
        if (count == 0) return QueryGoogleAsync(result, entry, provider, query, delay: true);
        provider.Add(Button(TextResource("VisitGoogleAction"), () => QueryGoogleAsync(result, entry, provider, query)));
        return Task.CompletedTask;
    }

    private async Task QueryGoogleAsync(DayNearbyResult result, Entry entry, VerticalStackLayout provider,
        string query, bool delay = false, PlaceSuggestionDto? selected = null)
    {
        if (!Current(result) || !CanUseGoogle || _lifetime.IsCancellationRequested || entry.Text?.Trim() != query) return;
        _search?.Cancel();
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _search = operation;
        var scope = _session.AccessDenials;
        var session = _searchSession;
        var locale = LocalizationResourceManager.Instance.CurrentCulture.Name;
        bool Valid() => !operation.IsCancellationRequested && ReferenceEquals(_search, operation)
            && Current(result) && CanUseGoogle && scope == _session.AccessDenials && entry.Text?.Trim() == query
            && locale == LocalizationResourceManager.Instance.CurrentCulture.Name;
        void Retry()
        {
            provider.Clear();
            provider.Add(Text(TextResource("MapSearchFailed"), 15));
            provider.Add(Button(TextResource("UxRetry"), () => QueryGoogleAsync(result, entry, provider, query)));
        }
        try
        {
            provider.Clear();
            var progress = new ActivityIndicator { IsRunning = true, HeightRequest = 32 };
            progress.SetDynamicResource(ActivityIndicator.ColorProperty, "RevAccent");
            provider.Add(progress);
            if (delay) await Task.Delay(350, operation.Token);
            if (!Valid()) return;
            var api = MauiProgram.Services.GetRequiredService<TravelCompanionApiClient>();
            var token = await _session.GetTokenAsync();
            if (!Valid()) return;
            if (string.IsNullOrEmpty(token)) { Retry(); return; }
            if (selected is not null)
            {
                entry.Unfocus();
                _searchSession = Guid.NewGuid().ToString();
                var place = await api.GetPlaceDetailsAsync(token, new(selected.PlaceId, session, locale)
                    { ForActivity = true }, operation.Token);
                if (!Valid()) return;
                if (place is null || place.ProviderPlaceId != selected.PlaceId) { Retry(); return; }
                provider.Clear();
                provider.Add(Button(TextResource("VisitGoogleAction"), () => QueryGoogleAsync(result, entry, provider, query)));
                await _add(result, new(place, null));
                return;
            }
            var suggestions = await api.AutocompletePlacesAsync(token, new(query, result.City, session, locale,
                PlaceAutocompleteMode.Place) { AllJapan = true, GoogleOnly = true }, operation.Token);
            if (!Valid()) return;
            provider.Clear();
            if (suggestions.Count == 0) { provider.Add(Text(TextResource("MapSearchEmpty"), 15)); return; }
            provider.Add(Text("Google Maps", 13));
            foreach (var item in suggestions.DistinctBy(item => item.PlaceId))
            {
                var choose = Button($"{item.Name}\n{item.Address}",
                    () => QueryGoogleAsync(result, entry, provider, query, selected: item));
                choose.TextTransform = TextTransform.None;
                choose.FontSize = 15;
                choose.CharacterSpacing = 0;
                choose.SetDynamicResource(BackgroundColorProperty, "RevCard");
                provider.Add(choose);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Valid()) Retry();
        }
        finally
        {
            if (ReferenceEquals(_search, operation)) _search = null;
        }
    }
}
