using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class RecommendationDetailViewModel(
    FavoritesService favoritesService,
    TravelCompanionApiClient apiClient,
    AuthSessionService sessionService,
    MobileBootstrapStore bootstrap) : ViewModelBase, IQueryAttributable
{
    private RecommendationDto? _recommendation;
    private long _detailContext;
    private string? _catalogScope;
    private bool _isFavorite;
    private bool _isUnlocked = true;
    private bool _isLoadingDetail;
    private bool _detailUnavailable;
    public bool DetailUnavailable
    {
        get => _detailUnavailable;
        private set => SetProperty(ref _detailUnavailable, value);
    }
    public bool ShowFavorite => IsUnlocked && !IsLoadingDetail && Recommendation is { Id: var id } && id != Guid.Empty;
    public bool ShowBlocked => !IsUnlocked;

    public RecommendationDto? Recommendation
    {
        get => _recommendation;
        set
        {
            if (SetProperty(ref _recommendation, value))
            {
                IsFavorite = value is not null && favoritesService.IsFavorite(value.Id);
                OnPropertyChanged(nameof(ShowFavorite));
                OnPropertyChanged(nameof(RecommendationTags));
                OnPropertyChanged(nameof(HasRecommendationTags));
                OnPropertyChanged(nameof(CostLevelText));
                OnPropertyChanged(nameof(EditorialStatus));
            }
        }
    }

    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (SetProperty(ref _isFavorite, value))
            {
                OnPropertyChanged(nameof(FavoriteButtonText));
            }
        }
    }

    public string FavoriteButtonText => LocalizationResourceManager.Instance[IsFavorite ? "PlaceRemoveFavorite" : "PlaceAddFavorite"];
    public bool IsLoadingDetail
    {
        get => _isLoadingDetail;
        set { if (SetProperty(ref _isLoadingDetail, value)) OnPropertyChanged(nameof(ShowFavorite)); }
    }

    public string AccessStatus => IsUnlocked ? "Incluido en tu acceso" : "Contenido bloqueado";
    public string AccessLevelText => Recommendation is null
        ? string.Empty
        : GetAccessLevelText(Recommendation.AccessLevel);
    public string CostLevelText => Recommendation is null
        ? string.Empty
        : RecommendationPriceFormatter.Format(Recommendation.PriceLevel);
    public IReadOnlyList<string> RecommendationTags => Recommendation is null
        ? []
        : Recommendation.Tags.Count > 0
            ? Recommendation.Tags
            : [Recommendation.Category.ToLowerInvariant()];
    public bool HasRecommendationTags => RecommendationTags.Count > 0;
    public string EditorialStatus
    {
        get
        {
            var reviewed = Recommendation?.EditorialReviewedOn;
            var text = LocalizationResourceManager.Instance;
            return reviewed is null ? text["EditorialPending"] : string.Format(text[
                EditorialReviewPolicy.NeedsReview(reviewed, DateOnly.FromDateTime(DateTime.UtcNow))
                    ? "EditorialStale" : "EditorialReviewed"], reviewed.Value);
        }
    }
    public bool IsUnlocked
    {
        get => _isUnlocked;
        set
        {
            if (SetProperty(ref _isUnlocked, value))
            {
                OnPropertyChanged(nameof(ShowFavorite));
                OnPropertyChanged(nameof(ShowBlocked));
                OnPropertyChanged(nameof(AccessStatus));
            }
        }
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        IsUnlocked = sessionService.HasSession && sessionService.HasKnownValidAccess
            && (!query.TryGetValue("IsUnlocked", out var unlockedValue) || unlockedValue is true);
        DetailUnavailable = false;

        if (query.TryGetValue("Recommendation", out var value) && value is RecommendationDto selectedRecommendation)
        {
            _detailContext = sessionService.ContextVersion;
            _catalogScope = sessionService.CatalogCachePrefix;
            IsUnlocked = IsUnlocked && HasAccess(selectedRecommendation, DateTimeOffset.UtcNow);
            Recommendation = IsUnlocked ? selectedRecommendation : null;
            OnPropertyChanged(nameof(AccessLevelText));
            OnPropertyChanged(nameof(CostLevelText));
            if (selectedRecommendation.Id != Guid.Empty) _ = LoadFullRecommendationAsync(selectedRecommendation.Id);
        }
    }

    [RelayCommand]
    private Task RetryDetailAsync() => Recommendation is { } place && _detailContext == sessionService.ContextVersion
        ? LoadFullRecommendationAsync(place.Id) : Task.CompletedTask;

    private bool HasAccess(RecommendationDto place, DateTimeOffset now) =>
        _detailContext == sessionService.ContextVersion && _catalogScope == sessionService.CatalogCachePrefix
        && sessionService.HasSession && sessionService.HasKnownValidAccess
        && CatalogAccess.Allows(CatalogAccess.Active(sessionService, bootstrap.CurrentEntitlements, now), place);

    public void CheckAccess() => CheckAccess(DateTimeOffset.UtcNow);

    internal void CheckAccess(DateTimeOffset now)
    {
        if (Recommendation is { } place && HasAccess(place, now)) return;
        IsUnlocked = false;
        DetailUnavailable = false;
        Recommendation = null;
    }

    private async Task LoadFullRecommendationAsync(Guid recommendationId)
    {
        CheckAccess();
        if (!IsUnlocked || sessionService.CurrentUserId is not Guid userId || !sessionService.HasKnownValidAccess)
        {
            return;
        }

        var context = _detailContext;
        var token = await sessionService.GetTokenAsync();
        if (context != sessionService.ContextVersion || string.IsNullOrWhiteSpace(token))
        {
            return;
        }

        try
        {
            IsLoadingDetail = true;
            DetailUnavailable = false;
            var result = await apiClient.GetPlaceDetailResultAsync(token, recommendationId);
            if (context != sessionService.ContextVersion || Recommendation?.Id != recommendationId) return;
            if (!HasAccess(Recommendation, DateTimeOffset.UtcNow) || result.Status is ApiCallStatus.NotFound or ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
            {
                IsUnlocked = false;
                Recommendation = null;
                return;
            }
            if (result.Value is { } detail)
            {
                if (detail.IsFavorite is bool saved)
                    await favoritesService.ObserveAsync(userId, recommendationId, saved, context);
                if (context != sessionService.ContextVersion || Recommendation?.Id != recommendationId) return;
                if (!HasAccess(detail, DateTimeOffset.UtcNow))
                {
                    IsUnlocked = false;
                    Recommendation = null;
                    return;
                }
                Recommendation = detail;
                IsFavorite = favoritesService.IsFavorite(detail.Id);
                OnPropertyChanged(nameof(AccessLevelText));
                OnPropertyChanged(nameof(CostLevelText));
            }
            else DetailUnavailable = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            if (context == sessionService.ContextVersion && Recommendation?.Id == recommendationId)
                DetailUnavailable = true;
        }
        finally
        {
            IsLoadingDetail = false;
        }
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        CheckAccess();
        if (Recommendation is not { } place || !IsUnlocked || _detailContext != sessionService.ContextVersion) return;
        await favoritesService.ToggleAsync(place.Id);
        if (_detailContext == sessionService.ContextVersion && Recommendation?.Id == place.Id)
            IsFavorite = favoritesService.IsFavorite(place.Id);
    }

    [RelayCommand]
    private async Task OpenMapsAsync()
    {
        CheckAccess();
        if (Recommendation is null || !IsUnlocked || !sessionService.HasKnownValidAccess || _detailContext != sessionService.ContextVersion)
        {
            return;
        }

        await GoogleMapsLauncher.OpenAsync(Recommendation);
    }

    private static string GetAccessLevelText(ContentAccessLevel accessLevel) =>
        ProductAccessModel.GetLabel(accessLevel);

}
