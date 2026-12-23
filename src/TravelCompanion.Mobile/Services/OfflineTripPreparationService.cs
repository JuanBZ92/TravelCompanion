using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed class OfflineTripPreparationService(AuthSessionService sessions, MobileBootstrapStore bootstrap,
    TravelCompanionApiClient api, OfflineCacheService cache, TripDocumentStore documents, ProductAnalyticsTracker analytics,
    MobileSyncStateStore syncState)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static string Key(Guid user, Guid trip) => $"offline-preparation-{user:N}-{trip:N}";

    public async Task<OfflineTripManifest?> GetAsync(CancellationToken ct = default)
    {
        if (!sessions.HasSession || sessions.CurrentUserId is not { } user || sessions.CurrentTripId is not { } trip) return null;
        var manifest = (await cache.GetAsync<OfflineTripManifest>(Key(user, trip), cancellationToken: ct))?.Value;
        if (manifest?.TripId != trip) return null;
        EnsureScope(user, trip);
        var resources = new List<OfflineTripResource>();
        foreach (var item in manifest.Resources)
        {
            if (!documents.CanReadIncluded && (item.SourceUrl is not null || item.Key == "documents")) continue;
            resources.Add(item.State == "available" && item.SourceUrl is not null && !await documents.IsDownloadedAsync(item.SourceUrl, ct)
                ? item with { State = "pending" } : item);
        }
        EnsureScope(user, trip);
        if (!documents.CanReadIncluded) resources.RemoveAll(item => item.SourceUrl is not null || item.Key == "documents");
        return manifest with { Resources = resources, DocumentsVersion = documents.CanReadIncluded ? manifest.DocumentsVersion : null };
    }

    public async Task<OfflineTripManifest> PrepareAsync(CancellationToken ct = default)
    {
        if (!sessions.HasKnownValidAccess || sessions.IsFreeMapPreview || sessions.CurrentUserId is not { } user
            || sessions.CurrentTripId is not { } trip) throw new UnauthorizedAccessException();
        var version = sessions.ContextVersion;
        void Check(bool included = false)
        {
            EnsureScope(user, trip);
            if (version != sessions.ContextVersion) throw new OperationCanceledException();
            if (!sessions.HasKnownValidAccess || sessions.IsFreeMapPreview || included && !documents.CanReadIncluded)
                throw new UnauthorizedAccessException();
        }
        await _gate.WaitAsync(ct);
        try
        {
            Check();
            var previous = await GetAsync(ct);
            Check();
            await cache.SaveAsync(Key(user, trip), previous is null
                ? new OfflineTripManifest(trip, 0, null, [], true) : previous with { Interrupted = true }, ct);
            var token = await sessions.GetTokenAsync() ?? throw new UnauthorizedAccessException();
            Check();
            var versions = (await syncState.CheckAsync(force: true, cancellationToken: ct))?.Current;
            Check();
            var result = await bootstrap.RefreshResultAsync(token, cancellationToken: ct);
            if (!result.IsSuccess || result.Value?.Schedule is not { } schedule || schedule.TripId != trip)
                throw new IOException("Could not download the complete itinerary.");
            Check();
            var resources = new List<OfflineTripResource>
            {
                new("itinerary", "itinerary", "available"),
                new("places", "places", result.Value.CatalogAvailable ? "available" : "pending")
            };
            var includeFiles = documents.CanReadIncluded;
            if (includeFiles)
            {
                var docsResult = await api.GetTravelDocsResultAsync(token, ct);
                Check(included: true);
                if (docsResult.Status is ApiCallStatus.Unauthorized or ApiCallStatus.Forbidden)
                {
                    if (docsResult.IsUnauthorized) sessions.ExpireIfCurrent(version);
                    else sessions.DenyCuratedDocumentsIfCurrent(version);
                    throw new UnauthorizedAccessException();
                }
                if (!docsResult.IsSuccess || docsResult.Value is not { } docs || docs.TripId != trip)
                    resources.Add(new("documents", "documents", "pending"));
                else
                {
                    var metadata = await syncState.CreateCacheMetadataAsync("documents", "downloaded", cancellationToken: ct);
                    Check(included: true);
                    await documents.UpdateIncludedAsync(docs, metadata, ct);
                    foreach (var document in docs.HotelDocuments.Concat(docs.OtherDocuments).DistinctBy(file => file.FileUrl))
                    {
                        Check(included: true);
                        var state = "available";
                        try
                        {
                            var unchanged = versions?.DocumentsVersion is { } revision && previous?.DocumentsVersion == revision
                                && previous.Resources.Any(file => file.Key == document.Id.ToString("N")
                                    && file.SourceUrl == document.FileUrl && file.State == "available")
                                && await documents.IsDownloadedAsync(document.FileUrl, ct);
                            Check(included: true);
                            if (!unchanged) await documents.DownloadAsync(document.FileUrl, document.Title, ct);
                        }
                        catch (InvalidDataException) { state = HasFileExtension(document.FileUrl) ? "pending" : "external"; }
                        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { state = "pending"; }
                        catch (Exception exception) when (exception is HttpRequestException or IOException) { state = "pending"; }
                        resources.Add(new(document.Id.ToString("N"), document.Title, state, document.FileUrl));
                    }
                }
            }
            ct.ThrowIfCancellationRequested();
            Check(includeFiles);
            var manifest = new OfflineTripManifest(trip, schedule.Revision, DateTimeOffset.UtcNow, resources,
                CatalogVersion: result.Value.CatalogAvailable ? versions?.CatalogVersion : null,
                DocumentsVersion: includeFiles ? versions?.DocumentsVersion : null);
            await cache.SaveAsync(Key(user, trip), manifest, ct);
            Check(includeFiles);
            await analytics.TrackAsync(manifest.IsComplete ? "offline_download_completed" : "offline_download_failed", "itinerary", tripId: trip, cancellationToken: ct);
            return manifest;
        }
        catch
        {
            if (sessions.CurrentUserId == user && sessions.CurrentTripId == trip)
                await analytics.TrackAsync("offline_download_failed", "itinerary", tripId: trip);
            throw;
        }
        finally { _gate.Release(); }
    }

    private static bool HasFileExtension(string url) => Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var uri)
        && new[] { ".pdf", ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(uri.IsAbsoluteUri ? uri.AbsolutePath : url).ToLowerInvariant());
    private void EnsureScope(Guid user, Guid trip)
    {
        if (!sessions.HasSession || sessions.CurrentUserId != user || sessions.CurrentTripId != trip)
            throw new OperationCanceledException("The active trip changed.");
    }
}
