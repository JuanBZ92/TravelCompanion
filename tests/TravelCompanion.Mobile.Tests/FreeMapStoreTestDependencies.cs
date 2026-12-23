using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

// Controlled I/O for tests that execute the production FreeMapStore.
public sealed partial class TravelCompanionApiClient
{
    public Func<Task<ApiCallResult<MobileDiscoverDto>>> Discover { get; set; } =
        () => Task.FromResult(ApiCallResult<MobileDiscoverDto>.TransientFailure());
    public Task<ApiCallResult<MobileDiscoverDto>> GetMobileDiscoverResultAsync(string token, string? slug, CancellationToken ct) => Discover();
    public Func<PlaceSearchRequest, Task<ApiCallResult<IReadOnlyList<RecommendationDto>>>> SearchPlaces { get; set; }
        = _ => throw new NotSupportedException();
    public Task<ApiCallResult<IReadOnlyList<RecommendationDto>>> SearchPlacesResultAsync(
        string token, PlaceSearchRequest request, CancellationToken ct) => SearchPlaces(request);
    public Task<TravelDocsDto?> GetTravelDocsAsync(string token) => throw new NotSupportedException();
    public Task<RecommendationDto?> GetMobileRecommendationDetailAsync(string token, Guid id, CancellationToken ct = default) =>
        Task.FromResult<RecommendationDto?>(null);
    public Func<Guid, CancellationToken, Task<ApiCallResult<RecommendationDto>>> PlaceDetail { get; set; }
        = (_, _) => Task.FromResult(ApiCallResult<RecommendationDto>.TransientFailure());
    public Task<ApiCallResult<RecommendationDto>> GetPlaceDetailResultAsync(string token, Guid id, CancellationToken ct = default) =>
        PlaceDetail(id, ct);
    public Func<string, CancellationToken, Task<AuthSessionDto?>> LoginWithPin { get; set; }
        = (_, _) => throw new NotSupportedException();
    public Task<AuthSessionDto?> LoginWithPinAsync(string pin, CancellationToken ct = default) => LoginWithPin(pin, ct);
    public Func<string, Task<TravelerAccountDto?>> FetchAccount { get; set; } = _ => throw new NotSupportedException();
    public Func<string, Guid, Task<AuthSessionDto?>> ArchiveTrip { get; set; } = (_, _) => throw new NotSupportedException();
    public Task<TravelerAccountDto?> GetAccountAsync(string token, CancellationToken ct) => FetchAccount(token);
    public Task<AuthSessionDto?> ArchiveAccountTripAsync(string token, Guid trip, CancellationToken ct) => ArchiveTrip(token, trip);
    public Task<bool> DeleteAccountAsync(string token, CancellationToken ct) => throw new NotSupportedException();
    public Func<string, bool, CancellationToken, Task<bool>> UpdateConsent { get; set; } =
        (_, _, _) => throw new NotSupportedException();
    public Func<string, IReadOnlyList<ProductAnalyticsEventDto>, CancellationToken, Task<bool>> SendBatch { get; set; } =
        (_, _, _) => throw new NotSupportedException();
    public Task<bool> UpdateAnalyticsConsentAsync(string token, bool granted, CancellationToken ct = default) =>
        UpdateConsent(token, granted, ct);
    public Task<bool> SendProductAnalyticsBatchAsync(string token, IReadOnlyList<ProductAnalyticsEventDto> events, CancellationToken ct = default) =>
        SendBatch(token, events, ct);
    public Func<string, Guid, bool, Task<ApiCallStatus>> SaveFavorite { get; set; } =
        (_, _, _) => Task.FromResult(ApiCallStatus.Success);
    public Task<ApiCallStatus> SetFavoriteAsync(string token, Guid id, bool adding, CancellationToken ct) =>
        SaveFavorite(token, id, adding);

    public Func<Task<BuilderTripSetupDto?>> FetchBuilderSetup { get; set; } = () => Task.FromResult<BuilderTripSetupDto?>(null);
    public Func<SaveBuilderTripSetupRequest, Task<BuilderTripSetupDto?>> SaveBuilderSetup { get; set; }
        = _ => Task.FromResult<BuilderTripSetupDto?>(null);
    public List<SaveBuilderTripSetupRequest> BuilderSaveRequests { get; } = [];
    public Task<BuilderTripSetupDto?> GetBuilderTripSetupAsync(string token, CancellationToken ct = default) => FetchBuilderSetup();
    public Func<Guid?, ItineraryItemMutationRequest, Task<ItineraryItemMutationResponse?>> SaveItinerary { get; set; } =
        (_, _) => throw new NotSupportedException();
    public Task<ItineraryItemMutationResponse?> CreateItineraryItemAsync(string token, ItineraryItemMutationRequest request, CancellationToken ct, bool notifyChanged = true) =>
        SaveItinerary(null, request);
    public Task<ItineraryItemMutationResponse?> UpdateItineraryItemAsync(string token, Guid id, ItineraryItemMutationRequest request, CancellationToken ct) =>
        SaveItinerary(id, request);
    public Task<BuilderTripSetupDto?> SaveBuilderTripSetupAsync(string token, SaveBuilderTripSetupRequest request, CancellationToken ct)
    { BuilderSaveRequests.Add(request); return SaveBuilderSetup(request); }
    public Func<CancellationToken, Task<TripScheduleDto?>> ReadSchedule { get; set; } =
        _ => Task.FromResult<TripScheduleDto?>(null);
    public Task<TripScheduleDto?> GetScheduleAsync(string token, CancellationToken ct) => ReadSchedule(ct);
    public List<PlaceAutocompleteRequest> HotelSearches { get; } = [];
    public Func<string, PlaceAutocompleteRequest, CancellationToken, Task<IReadOnlyList<PlaceSuggestionDto>>> Autocomplete { get; set; }
        = (_, _, _) => Task.FromResult<IReadOnlyList<PlaceSuggestionDto>>([]);
    public Func<string, PlaceDetailsRequest, CancellationToken, Task<RecommendationDto?>> PlaceDetails { get; set; }
        = (_, _, _) => Task.FromResult<RecommendationDto?>(null);
    public Task<IReadOnlyList<PlaceSuggestionDto>> AutocompletePlacesAsync(string token, PlaceAutocompleteRequest request, CancellationToken ct) =>
        Autocomplete(token, request, ct);
    public Task<IReadOnlyList<PlaceSuggestionDto>> AutocompleteHotelsAsync(string token, PlaceAutocompleteRequest request, CancellationToken ct)
    {
        HotelSearches.Add(request);
        return AutocompletePlacesAsync(token, request, ct);
    }
    public Task<RecommendationDto?> GetPlaceDetailsAsync(string token, PlaceDetailsRequest request, CancellationToken ct) =>
        PlaceDetails(token, request, ct);
    public Func<TravelChatRequest, CancellationToken, Task<TravelChatResponse?>> SendTravelChat { get; set; } =
        (_, _) => Task.FromResult<TravelChatResponse?>(null);
    public Task<TravelChatResponse?> SendTravelChatAsync(string token, TravelChatRequest request, CancellationToken ct) =>
        SendTravelChat(request, ct);
    public int OfferRequests;
    public int PurchaseIntentRequests;
    public int VerificationRequests;
    public int PassRestoreRequests;
    public int SelectTripRequests;
    public string? LastOfferToken;
    public Func<Guid, PaywallEntryPoint, Task<PaywallOfferDto?>> FetchOffer { get; set; } = (_, _) => Task.FromResult<PaywallOfferDto?>(null);
    public Func<CreatePurchaseIntentDto, Task<PurchaseIntentDto?>> CreateIntent { get; set; } = _ => Task.FromResult<PurchaseIntentDto?>(null);
    public Func<VerifyPurchaseDto, Task<PassAccessDto?>> VerifyPurchase { get; set; } = _ => Task.FromResult<PassAccessDto?>(null);
    public Func<Task<IReadOnlyList<PassAccessDto>>> RestorePasses { get; set; } = () => Task.FromResult<IReadOnlyList<PassAccessDto>>([]);
    public Func<Guid, Task<AuthSessionDto?>> SelectTrip { get; set; } = _ => Task.FromResult<AuthSessionDto?>(null);
    public Func<string, Task<AuthSessionDto?>> VerifyEmail { get; set; } = _ => Task.FromResult<AuthSessionDto?>(null);
    public Task<PaywallOfferDto?> GetPaywallOfferAsync(string token, Guid trip, PaywallEntryPoint entry, string platform, CancellationToken ct)
    { OfferRequests++; LastOfferToken = token; return FetchOffer(trip, entry); }
    public Task<PurchaseIntentDto?> CreatePurchaseIntentAsync(string token, CreatePurchaseIntentDto request, CancellationToken ct)
    { PurchaseIntentRequests++; return CreateIntent(request); }
    public Task<PurchaseIntentDto?> CancelPurchaseIntentAsync(string token, Guid intent, CancellationToken ct) => Task.FromResult<PurchaseIntentDto?>(null);
    public Task<PassAccessDto?> VerifyPurchaseAsync(string token, VerifyPurchaseDto request, CancellationToken ct)
    { VerificationRequests++; return VerifyPurchase(request); }
    public Task<IReadOnlyList<PassAccessDto>> RestorePassesAsync(string token, CancellationToken ct)
    { PassRestoreRequests++; return RestorePasses(); }
    public Task<AuthSessionDto?> SelectAccountTripAsync(string token, Guid trip, CancellationToken ct)
    { SelectTripRequests++; return SelectTrip(trip); }
    public int EmailCodeRequests;
    public Task<EmailCodeRequestedDto?> RequestEmailCodeAsync(string? token, string email, string locale, CancellationToken ct)
    {
        EmailCodeRequests++;
        return Task.FromResult<EmailCodeRequestedDto?>(new(DateTimeOffset.UtcNow.AddMinutes(10), DateTimeOffset.UtcNow.AddMinutes(1)));
    }
    public Task<AuthSessionDto?> VerifyEmailCodeAsync(string? token, string email, string code, CancellationToken ct) => VerifyEmail(email);
    // Exercise the production pass client with a controlled HTTP boundary.
    internal HttpClient _httpClient = null!;
    private static readonly System.Text.Json.JsonSerializerOptions JsonOptions = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string path, string token) =>
        new(method, path) { Headers = { Authorization = new("Bearer", token) } };
    public int DocumentRequests;
    public Func<CancellationToken, Task<ApiCallResult<TravelDocsDto>>> FetchDocuments { get; set; } = _ =>
        Task.FromResult(ApiCallResult<TravelDocsDto>.TransientFailure());
    public Task<ApiCallResult<TravelDocsDto>> GetTravelDocsResultAsync(string token, CancellationToken ct)
    { DocumentRequests++; return FetchDocuments(ct); }
    public int PreparationRequests;
    public Func<CancellationToken, Task<List<TripPreparationItemDto>?>> FetchPreparation { get; set; } = _ => Task.FromResult<List<TripPreparationItemDto>?>([]);
    public Task<List<TripPreparationItemDto>?> GetPreparationAsync(string token, Guid tripId, CancellationToken ct)
    { PreparationRequests++; return FetchPreparation(ct); }
    public Task NotifyItineraryChangedAsync() => Task.CompletedTask;
    public Func<Task<ExpensesDto>> FetchExpenses = () => throw new HttpRequestException();
    public Func<Guid, SaveExpenseRequest, Task<SaveExpenseResult>> SaveExpense = (_, _) => throw new HttpRequestException();
    public Func<SaveExpenseSettingsRequest, Task<ExpenseSettingsDto?>> SaveExpenseSettings = _ => throw new HttpRequestException();
    public Task<ExpensesDto> GetExpensesAsync(string token, Guid trip, CancellationToken ct) => FetchExpenses();
    public Task<SaveExpenseResult> SaveExpenseAsync(string token, Guid trip, Guid id, SaveExpenseRequest value, CancellationToken ct) => SaveExpense(id, value);
    public Task<ExpenseSettingsDto?> SaveExpenseSettingsAsync(string token, Guid trip, SaveExpenseSettingsRequest value, CancellationToken ct) => SaveExpenseSettings(value);
    public Func<Task<ExpenseRateDto?>> FetchRate { get; set; } = () => Task.FromResult<ExpenseRateDto?>(null);
    public Task<ExpenseRateDto?> GetExpenseRateAsync(string token, Guid trip, string currency, string target, DateOnly date, CancellationToken ct) => FetchRate();
    public Func<Task<List<JournalNoteDto>>> FetchJournal = () => Task.FromResult(new List<JournalNoteDto>());
    public Func<Task<List<JournalFreeEntryDto>>> FetchJournalFree = () => Task.FromResult(new List<JournalFreeEntryDto>());
    public Func<SaveJournalFreeEntryRequest, Task<JournalFreeSaveResult>> SaveJournalFree = _ => throw new HttpRequestException();
    public Func<DeleteJournalFreeEntryRequest, Task<JournalFreeSaveResult>> DeleteJournalFree = _ => throw new HttpRequestException();
    public Task<List<JournalFreeEntryDto>> GetJournalFreeAsync(string token, Guid trip, CancellationToken ct) => FetchJournalFree();
    public Task<JournalFreeSaveResult> SaveJournalFreeAsync(string token, Guid trip, Guid id, SaveJournalFreeEntryRequest request, CancellationToken ct) => SaveJournalFree(request);
    public Task<JournalFreeSaveResult> DeleteJournalFreeAsync(string token, Guid trip, Guid id, DeleteJournalFreeEntryRequest request, CancellationToken ct) => DeleteJournalFree(request);
    public Func<SaveJournalNoteRequest, Task<JournalSaveResult>> SaveJournal = _ => throw new HttpRequestException();
    public Task<List<JournalNoteDto>> GetJournalAsync(string token, Guid trip, CancellationToken ct) => FetchJournal();
    public Task<JournalSaveResult> SaveJournalAsync(string token, Guid trip, Guid activity, SaveJournalNoteRequest request, CancellationToken ct) => SaveJournal(request);
    public Uri BaseAddress { get; init; } = new("https://example.invalid/");
    public int CityRequests;
    public int CitiesRequests;
    public Func<Task<FreeMapPreviewDto?>> FetchCity = () => Task.FromResult<FreeMapPreviewDto?>(null);
    public Func<Task<IReadOnlyList<FreeMapCityDto>?>> FetchCities = () => Task.FromResult<IReadOnlyList<FreeMapCityDto>?>([]);
    public Task<FreeMapPreviewDto?> GetFreeMapCityAsync(string token, string city, CancellationToken ct)
    {
        Interlocked.Increment(ref CityRequests);
        return FetchCity();
    }
    public Task<IReadOnlyList<FreeMapCityDto>?> GetFreeMapCitiesAsync(string token, CancellationToken ct)
    { CitiesRequests++; return FetchCities(); }
}

public sealed class OfflineCacheService
{
    public static string FormatSavedAt(DateTimeOffset savedAt) => savedAt.ToString("g");
    public readonly Dictionary<string, object> Entries = [];
    public readonly Dictionary<(string Language, string Key), object> LocalizedEntries = [];
    public int Reads;
    public int Writes;
    public Func<Task>? BeforeRead;
    public Func<Task>? BeforeSave;
    public Action? BeforeDelete;
    public Func<Task>? BeforeLocalizedRead;
    public async Task<OfflineCacheResult<T>?> GetAsync<T>(string key, TimeSpan? maxAge = null, CancellationToken cancellationToken = default)
    {
        Reads++;
        if (BeforeRead is not null) await BeforeRead();
        cancellationToken.ThrowIfCancellationRequested();
        return Entries.GetValueOrDefault(key) as OfflineCacheResult<T>;
    }
    public Task<OfflineCacheResult<T>?> GetAsync<T>(string key, CancellationToken ct) => GetAsync<T>(key, null, ct);
    public async Task<IReadOnlyList<OfflineCacheResult<T>>> GetLocalizedCopiesAsync<T>(string key, CancellationToken ct = default)
    {
        if (BeforeLocalizedRead is not null) await BeforeLocalizedRead();
        ct.ThrowIfCancellationRequested();
        return LocalizedEntries.Where(entry => entry.Key.Key == key)
            .OrderBy(entry => entry.Key.Language, StringComparer.Ordinal)
            .Select(entry => entry.Value).OfType<OfflineCacheResult<T>>().ToList();
    }
    public Task SaveAsync<T>(string key, T value, CancellationToken ct = default) => SaveAsync(key, value, new OfflineCacheMetadata(), ct);
    public async Task SaveAsync<T>(string key, T value, OfflineCacheMetadata metadata, CancellationToken ct = default)
    {
        Writes++;
        if (BeforeSave is not null) await BeforeSave();
        ct.ThrowIfCancellationRequested();
        Entries[key] = new OfflineCacheResult<T>(value, DateTimeOffset.UtcNow, metadata);
    }
    public Task DeleteAsync(string key) { BeforeDelete?.Invoke(); Entries.Remove(key); return Task.CompletedTask; }
    public Task DeleteByPrefixAndSuffixAsync(string prefix, string suffix)
    {
        foreach (var key in Entries.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)
                     && key.EndsWith(suffix, StringComparison.Ordinal)).ToArray()) Entries.Remove(key);
        return Task.CompletedTask;
    }
    public Task DeleteByPrefixAsync(params string[] prefixes)
    {
        BeforeDelete?.Invoke();
        foreach (var key in Entries.Keys.Where(key => prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal))).ToArray()) Entries.Remove(key);
        foreach (var key in LocalizedEntries.Keys.Where(key => prefixes.Any(prefix => key.Key.StartsWith(prefix, StringComparison.Ordinal))).ToArray()) LocalizedEntries.Remove(key);
        return Task.CompletedTask;
    }
}
public sealed record OfflineCacheResult<T>(T Value, DateTimeOffset SavedAt, OfflineCacheMetadata? Metadata = null);
public sealed record OfflineCacheMetadata(string? DataVersion = null);
public sealed class MobileSyncStateStore
{
    public MobileSyncStateDto? CachedState { get; set; }
    public Task<MobileSyncComparison?> CheckAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<MobileSyncComparison?>(CachedState is { } state
            ? new MobileSyncCacheEntry(state, null, DateTimeOffset.UtcNow).Compare(state) : null);
    }
    public Task<MobileSyncStateDto?> GetCachedStateAsync(CancellationToken ct = default) => Task.FromResult(CachedState);
    public Task<OfflineCacheMetadata> CreateCacheMetadataAsync(string scope, string version,
        Guid? destinationId = null, string? destinationSlug = null, CancellationToken cancellationToken = default) => Task.FromResult(new OfflineCacheMetadata());
}
