using System.Net.Http.Headers;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public enum LocalDocumentCategory { Transport, Accommodation, Reservations, TravelDocuments, Other }
public enum PreparationManualState { Pending, OutsideApp, NotNeeded }
public sealed record LocalTripDocument(Guid Id, string Title, string Extension, long Size, DateTimeOffset SavedAt,
    string? SourceUrl = null, LocalDocumentCategory? Category = null);
public sealed record LocalDocumentPayload(byte[] Bytes);
internal sealed record BookingDocument(ReservationDocumentLink Link, string StatusKey)
{
    public bool IsReady => StatusKey == "OfflineReady";
}

// Personal files use the existing encrypted, atomic cache writer, but a separate
// namespace: ordinary session/cache invalidation must not delete user attachments.
public sealed class TripDocumentStore(OfflineCacheService cache, AuthSessionService sessions, TravelCompanionApiClient api,
    ReservationDocumentLinkStore links)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<Guid> _deletedAccounts = [];
    private readonly HashSet<(Guid User, Guid Trip)> _deletedTrips = [];
    private static readonly HttpClient DownloadClient = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(60) };
    private readonly HttpClient _downloadClient = DownloadClient;
    private long _includedGeneration;

    internal TripDocumentStore(OfflineCacheService cache, AuthSessionService sessions, TravelCompanionApiClient api,
        ReservationDocumentLinkStore links, HttpClient downloadClient) : this(cache, sessions, api, links) =>
        _downloadClient = downloadClient;

    public bool CanAttach => sessions.HasSession && sessions.CurrentTripId.HasValue;
    internal long ContextVersion => sessions.ContextVersion;
    internal bool CanReadIncluded => CanAttach && sessions.HasCuratedDocs && sessions.HasKnownValidAccess;

    private (Guid User, Guid Trip) Scope() => sessions.HasSession && sessions.CurrentUserId is { } user && sessions.CurrentTripId is { } trip
        ? (user, trip) : throw new UnauthorizedAccessException();
    private static string IndexKey((Guid User, Guid Trip) scope) => $"personal-documents-{scope.User:N}-{scope.Trip:N}";
    private static string FileKey((Guid User, Guid Trip) scope, Guid id) => $"personal-document-file-{scope.User:N}-{scope.Trip:N}-{id:N}";

    public async Task<IReadOnlyList<LocalTripDocument>> ListAsync(CancellationToken ct = default)
    {
        var scope = Scope();
        var result = await cache.GetAsync<List<LocalTripDocument>>(IndexKey(scope), cancellationToken: ct);
        EnsureScope(scope);
        return result?.Value ?? [];
    }

    public async Task<LocalTripDocument> AttachAsync(Stream source, string name,
        LocalDocumentCategory category = LocalDocumentCategory.Other, CancellationToken ct = default, long? expectedVersion = null)
    {
        if (!CanAttach) throw new UnauthorizedAccessException();
        var scope = Scope();
        if (expectedVersion.HasValue && sessions.ContextVersion != expectedVersion) throw new OperationCanceledException();
        var bytes = await LocalDocumentPolicy.ReadAsync(source, name, ct);
        if (expectedVersion.HasValue && sessions.ContextVersion != expectedVersion) throw new OperationCanceledException();
        return await SaveAsync(scope, name, bytes, null, category, ct);
    }

    private async Task<LocalTripDocument> SaveAsync((Guid User, Guid Trip) scope, string name, byte[] bytes,
        string? url, LocalDocumentCategory? category, CancellationToken ct, long? generation = null)
    {
        await _gate.WaitAsync(ct);
        try
        {
            EnsureScope(scope);
            if (generation.HasValue && generation != _includedGeneration) throw new OperationCanceledException();
            if (_deletedAccounts.Contains(scope.User) || _deletedTrips.Contains(scope))
                throw new OperationCanceledException("The document owner was deleted.");
            if (url is null ? !CanAttach : !sessions.HasCuratedDocs || !sessions.HasKnownValidAccess)
                throw new UnauthorizedAccessException();
            var index = (await cache.GetAsync<List<LocalTripDocument>>(IndexKey(scope), cancellationToken: ct))?.Value ?? [];
            var old = url is null ? null : index.FirstOrDefault(item => item.SourceUrl == url);
            var document = new LocalTripDocument(Guid.NewGuid(), Path.GetFileNameWithoutExtension(name),
                LocalDocumentPolicy.Extension(name), bytes.Length, DateTimeOffset.UtcNow, url, category);
            await cache.SaveAsync(FileKey(scope, document.Id), new LocalDocumentPayload(bytes), ct);
            try
            {
                EnsureScope(scope);
                await cache.SaveAsync(IndexKey(scope), index.Where(item => item.Id != old?.Id).Append(document).ToList(), ct);
            }
            catch { await cache.DeleteAsync(FileKey(scope, document.Id)); throw; }
            if (old is not null) await cache.DeleteAsync(FileKey(scope, old.Id));
            return document;
        }
        finally { _gate.Release(); }
    }

    public async Task RenameAsync(Guid id, string title, CancellationToken ct = default)
    {
        title = title.Trim();
        if (title.Length is < 1 or > 120) throw new ArgumentException("Title must contain 1–120 characters.");
        var scope = Scope();
        await _gate.WaitAsync(ct);
        try
        {
            var index = await ListAsync(ct);
            EnsureScope(scope);
            await cache.SaveAsync(IndexKey(scope), index.Select(item => item.Id == id ? item with { Title = title } : item).ToList(), ct);
        }
        finally { _gate.Release(); }
    }

    public async Task SetCategoryAsync(Guid id, LocalDocumentCategory category, CancellationToken ct = default)
    {
        var scope = Scope();
        await _gate.WaitAsync(ct);
        try
        {
            var index = await ListAsync(ct);
            EnsureScope(scope);
            if (!index.Any(item => item.Id == id && item.SourceUrl is null)) throw new KeyNotFoundException();
            await cache.SaveAsync(IndexKey(scope), index.Select(item => item.Id == id ? item with { Category = category } : item).ToList(), ct);
        }
        finally { _gate.Release(); }
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default, long? expectedVersion = null)
    {
        var scope = Scope();
        await _gate.WaitAsync(ct);
        try
        {
            var index = (await cache.GetAsync<List<LocalTripDocument>>(IndexKey(scope), cancellationToken: ct))?.Value ?? [];
            EnsureScope(scope);
            if (expectedVersion.HasValue && sessions.ContextVersion != expectedVersion) throw new OperationCanceledException();
            if (!index.Any(item => item.Id == id)) return;
            await cache.SaveAsync(IndexKey(scope), index.Where(item => item.Id != id).ToList(), ct);
            await cache.DeleteAsync(FileKey(scope, id));
            await links.RemoveDocumentAsync(id, ct, scope);
        }
        finally { _gate.Release(); }
    }

    public async Task OpenAsync(Guid id, CancellationToken ct = default)
    {
        var scope = Scope();
        var generation = _includedGeneration;
        var document = (await ListAsync(ct)).Single(item => item.Id == id);
        EnsureDocumentAccess(document);
        var payload = await cache.GetAsync<LocalDocumentPayload>(FileKey(scope, id), cancellationToken: ct)
            ?? throw new FileNotFoundException();
        EnsureScope(scope);
        EnsureDocumentAccess(document);
        if (document.SourceUrl is not null && generation != _includedGeneration) throw new OperationCanceledException();
        if (payload.Value.Bytes.Length != document.Size || document.Size == 0) throw new InvalidDataException();
        var directory = Path.Combine(FileSystem.CacheDirectory, "document-preview");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, id.ToString("N") + document.Extension);
        try
        {
            await File.WriteAllBytesAsync(path, payload.Value.Bytes, ct);
            EnsureScope(scope);
            EnsureDocumentAccess(document);
            if (document.SourceUrl is not null && generation != _includedGeneration) throw new OperationCanceledException();
            if (!await Launcher.OpenAsync(new OpenFileRequest(document.Title, new ReadOnlyFile(path))))
                throw new IOException("No compatible viewer is installed.");
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    private void EnsureDocumentAccess(LocalTripDocument document)
    {
        if (document.SourceUrl is not null && (!sessions.HasCuratedDocs || !sessions.HasKnownValidAccess))
            throw new UnauthorizedAccessException();
    }

    public async Task<bool> ExistsAsync(Guid id, CancellationToken ct = default)
    {
        var scope = Scope();
        var document = (await ListAsync(ct)).FirstOrDefault(doc => doc.Id == id);
        return document is not null && await HasFileAsync(scope, document, ct);
    }

    private async Task<bool> HasFileAsync((Guid User, Guid Trip) scope, LocalTripDocument document, CancellationToken ct)
    {
        if (document.SourceUrl is not null && !CanReadIncluded) return false;
        var payload = await cache.GetAsync<LocalDocumentPayload>(FileKey(scope, document.Id), cancellationToken: ct);
        EnsureScope(scope);
        return payload?.Value.Bytes is { Length: > 0 } bytes && bytes.Length == document.Size
            && (document.SourceUrl is null || CanReadIncluded);
    }

    // Resolve only files linked to visible reservations. Read the encrypted index once per list.
    internal async Task<Dictionary<Guid, BookingDocument>> BookingDocumentsAsync(
        IReadOnlySet<Guid> reservations, CancellationToken ct = default)
    {
        var scope = Scope();
        var version = ContextVersion;
        var linked = (await links.ListAsync(ct)).Where(link => reservations.Contains(link.ReservationId)).ToList();
        var result = new Dictionary<Guid, BookingDocument>();
        if (linked.Count == 0) return result;
        var index = await ListAsync(ct);
        foreach (var link in linked)
        {
            var file = link.LocalDocumentId is { } id
                ? index.FirstOrDefault(document => document.Id == id)
                : index.FirstOrDefault(document => document.SourceUrl == link.CuratedUrl);
            if (link.LocalDocumentId.HasValue && file is null) continue;
            var included = link.CuratedUrl is not null || file?.SourceUrl is not null;
            if (included && !CanReadIncluded) continue;
            var ready = file is not null && await HasFileAsync(scope, file, ct);
            if (included && !CanReadIncluded) continue;
            var resolved = file?.SourceUrl is { } source ? link with { LocalDocumentId = null, CuratedUrl = source, Title = file.Title }
                : file is null ? link : link with { Title = file.Title };
            result[link.ReservationId] = new(resolved,
                ready ? "OfflineReady" : file is null ? "BookingPending" : "BookingFailed");
        }
        EnsureScope(scope);
        if (version != ContextVersion) throw new OperationCanceledException();
        return result;
    }

    public async Task OpenLinkedAsync(ReservationDocumentLink link, CancellationToken ct = default)
    {
        if (link.LocalDocumentId is { } id)
        {
            await OpenAsync(id, ct);
            return;
        }
        if (link.CuratedUrl is not { } url || !CanReadIncluded)
            throw new UnauthorizedAccessException();
        var scope = Scope();
        var local = (await ListAsync(ct)).FirstOrDefault(doc => doc.SourceUrl == url);
        if (local is null || !await HasFileAsync(scope, local, ct))
        {
            EnsureScope(scope);
            if (Connectivity.Current.NetworkAccess != NetworkAccess.Internet) throw new FileNotFoundException();
            await DownloadAsync(url, link.Title, ct);
            EnsureScope(scope);
            local = (await ListAsync(ct)).FirstOrDefault(doc => doc.SourceUrl == url);
        }
        EnsureScope(scope);
        if (local is null) throw new FileNotFoundException();
        await OpenAsync(local.Id, ct);
    }

    public async Task<bool> IsDownloadedAsync(string url, CancellationToken ct = default)
    {
        var scope = Scope();
        var document = (await ListAsync(ct)).FirstOrDefault(item => item.SourceUrl == url);
        return document is not null && await HasFileAsync(scope, document, ct);
    }

    // Both the document list and offline preparation publish the same authoritative trip snapshot.
    // Only server files are invalidated. Personal attachments have no source URL.
    internal async Task UpdateIncludedAsync(TravelDocsDto docs, OfflineCacheMetadata metadata, CancellationToken ct)
    {
        var scope = Scope();
        var version = ContextVersion;
        var key = $"mobile-docs-{scope.Trip}-{scope.User}";
        void Check()
        {
            EnsureScope(scope);
            if (scope.Trip != docs.TripId || version != ContextVersion || !CanReadIncluded)
                throw new OperationCanceledException();
        }
        await _gate.WaitAsync(ct);
        try
        {
            Check();
            var previous = await cache.GetAsync<TravelDocsDto>(key, cancellationToken: ct);
            var newVersion = long.TryParse(metadata.DataVersion, out var revision);
            var changed = newVersion && long.TryParse(previous?.Metadata?.DataVersion, out var oldRevision) && revision != oldRevision;
            var current = docs.HotelDocuments.Concat(docs.OtherDocuments).ToArray();
            var replacements = current.DistinctBy(doc => doc.FileUrl).ToDictionary(doc => doc.FileUrl);
            if (previous?.Value.TripId == scope.Trip)
                foreach (var old in previous.Value.HotelDocuments.Concat(previous.Value.OtherDocuments))
                {
                    if (current.FirstOrDefault(doc => doc.Id == old.Id) is { } next) replacements[old.FileUrl] = next;
                    else if (!current.Any(doc => doc.FileUrl == old.FileUrl)) replacements.Remove(old.FileUrl);
                }
            var files = await ListAsync(ct);
            var outdated = files.Where(file => file.SourceUrl is { } url && (changed
                || !replacements.TryGetValue(url, out var next) || next.FileUrl != url)).ToList();
            Check();
            _includedGeneration++;
            if (outdated.Count > 0)
            {
                await cache.SaveAsync(IndexKey(scope), files.Except(outdated).ToList(), ct);
                foreach (var file in outdated) await cache.DeleteAsync(FileKey(scope, file.Id));
            }
            Check();
            await links.UpdateIncludedAsync(scope, replacements, ct);
            Check();
            await cache.SaveAsync(key, docs, metadata, ct);
        }
        finally { _gate.Release(); }
    }

    public async Task DownloadAsync(string url, string title, CancellationToken ct = default)
    {
        if (!sessions.HasCuratedDocs || !sessions.HasKnownValidAccess) throw new UnauthorizedAccessException();
        var scope = Scope();
        var version = ContextVersion;
        var generation = _includedGeneration;
        var snapshot = await cache.GetAsync<TravelDocsDto>($"mobile-docs-{scope.Trip}-{scope.User}", cancellationToken: ct);
        if (snapshot is not null && (snapshot.Value.TripId != scope.Trip
            || !snapshot.Value.HotelDocuments.Concat(snapshot.Value.OtherDocuments).Any(file => file.FileUrl == url)))
            throw new FileNotFoundException();
        var uri = new Uri(api.BaseAddress!, url);
        for (var redirect = 0; redirect < 4; redirect++)
        {
            var sameOrigin = api.BaseAddress is { } origin && uri.GetLeftPart(UriPartial.Authority) == origin.GetLeftPart(UriPartial.Authority);
#if INTERNAL_BETA
            if (!sameOrigin) throw new InvalidDataException("External downloads are disabled for the beta.");
#endif
            if (uri.Scheme != "https" && !(sameOrigin && uri.Scheme == "http")) throw new InvalidDataException("Unsupported document URL.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (sameOrigin) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await sessions.GetTokenAsync());
            EnsureScope(scope);
            if (version != ContextVersion || generation != _includedGeneration || !CanReadIncluded)
                throw new UnauthorizedAccessException();
            using var response = await _downloadClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            { uri = new Uri(uri, location); continue; }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > LocalDocumentPolicy.MaximumBytes) throw new InvalidDataException("File exceeds 20 MB.");
            var extension = response.Content.Headers.ContentType?.MediaType switch
            {
                "application/pdf" => ".pdf", "image/jpeg" => ".jpg", "image/png" => ".png",
                _ => LocalDocumentPolicy.Extension(uri.AbsolutePath)
            };
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var bytes = await LocalDocumentPolicy.ReadAsync(stream, "file" + extension, ct);
            if (version != ContextVersion) throw new OperationCanceledException();
            await SaveAsync(scope, title + extension, bytes, url, null, ct, generation);
            return;
        }
        throw new HttpRequestException("Too many document redirects.");
    }

    public static Task ClearPreviewsAsync()
    {
        var directory = Path.Combine(FileSystem.CacheDirectory, "document-preview");
        if (Directory.Exists(directory)) foreach (var file in Directory.EnumerateFiles(directory)) File.Delete(file);
        return Task.CompletedTask;
    }

    // Call only after the corresponding server deletion succeeds. Ordinary
    // logout never calls these methods, so personal attachments remain recoverable.
    public Task DeleteTripAsync(Guid userId, Guid tripId) => DeleteScopeAsync(userId, tripId);
    public Task DeleteAccountAsync(Guid userId) => DeleteScopeAsync(userId, null);

    private async Task DeleteScopeAsync(Guid userId, Guid? tripId)
    {
        if (userId == Guid.Empty || tripId == Guid.Empty) throw new ArgumentException("A valid owner is required.");
        var suffix = tripId.HasValue ? $"{userId:N}-{tripId.Value:N}" : $"{userId:N}-";
        await _gate.WaitAsync();
        try
        {
            if (tripId.HasValue) _deletedTrips.Add((userId, tripId.Value));
            else _deletedAccounts.Add(userId);
            await cache.DeleteByPrefixAsync($"personal-document-file-{suffix}", $"personal-documents-{suffix}",
                $"offline-preparation-{suffix}", $"document-links-{suffix}", $"preparation-organizer-{suffix}");
            await ClearPreviewsAsync();
        }
        finally { _gate.Release(); }
    }

    private void EnsureScope((Guid User, Guid Trip) expected)
    {
        if (Scope() != expected) throw new OperationCanceledException("The active trip changed.");
    }
}
