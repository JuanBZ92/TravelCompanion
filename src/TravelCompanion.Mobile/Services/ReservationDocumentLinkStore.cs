namespace TravelCompanion.Mobile.Services;

public sealed record ReservationDocumentLink(Guid ReservationId, Guid? LocalDocumentId, string? CuratedUrl, string Title);

// Links are metadata only; document bytes stay in TripDocumentStore.
public sealed class ReservationDocumentLinkStore(OfflineCacheService cache, AuthSessionService sessions)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (Guid User, Guid Trip) Scope() => sessions.HasSession && sessions.CurrentUserId is { } user
        && sessions.CurrentTripId is { } trip ? (user, trip) : throw new UnauthorizedAccessException();
    private static string Key((Guid User, Guid Trip) scope) => $"document-links-{scope.User:N}-{scope.Trip:N}";

    public async Task<ReservationDocumentLink?> GetAsync(Guid reservationId, CancellationToken ct = default) =>
        (await ListAsync(ct)).FirstOrDefault(link => link.ReservationId == reservationId);

    internal async Task<IReadOnlyList<ReservationDocumentLink>> ListAsync(CancellationToken ct)
    {
        var scope = Scope();
        var links = (await cache.GetAsync<List<ReservationDocumentLink>>(Key(scope), cancellationToken: ct))?.Value ?? [];
        if (Scope() != scope) throw new OperationCanceledException("The active trip changed.");
        return links;
    }

    public async Task SetAsync(ReservationDocumentLink link, CancellationToken ct = default)
    {
        if (link.ReservationId == Guid.Empty || (link.LocalDocumentId.HasValue == (link.CuratedUrl is not null)))
            throw new ArgumentException("Choose one document source.");
        var scope = Scope();
        await _gate.WaitAsync(ct);
        try
        {
            var links = (await cache.GetAsync<List<ReservationDocumentLink>>(Key(scope), cancellationToken: ct))?.Value ?? [];
            if (Scope() != scope) throw new OperationCanceledException("The active trip changed.");
            await cache.SaveAsync(Key(scope), links.Where(item => item.ReservationId != link.ReservationId).Append(link).ToList(), ct);
        }
        finally { _gate.Release(); }
    }

    internal async Task UpdateIncludedAsync((Guid User, Guid Trip) expected,
        IReadOnlyDictionary<string, Shared.Dtos.TravelDocumentDto> replacements, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (Scope() != expected) throw new OperationCanceledException();
            var before = await ListAsync(ct);
            var updated = new List<ReservationDocumentLink>();
            foreach (var link in before)
            {
                if (link.CuratedUrl is null) updated.Add(link);
                else if (replacements.TryGetValue(link.CuratedUrl, out var document))
                    updated.Add(link with { CuratedUrl = document.FileUrl, Title = document.Title });
            }
            if (Scope() != expected || !sessions.HasCuratedDocs) throw new OperationCanceledException();
            if (!before.SequenceEqual(updated)) await cache.SaveAsync(Key(expected), updated, ct);
        }
        finally { _gate.Release(); }
    }

    public async Task RemoveDocumentAsync(Guid documentId, CancellationToken ct = default,
        (Guid User, Guid Trip)? expectedScope = null)
    {
        var scope = Scope();
        if (expectedScope.HasValue && scope != expectedScope) throw new OperationCanceledException();
        await _gate.WaitAsync(ct);
        try
        {
            var links = (await cache.GetAsync<List<ReservationDocumentLink>>(Key(scope), cancellationToken: ct))?.Value ?? [];
            if (Scope() != scope) throw new OperationCanceledException("The active trip changed.");
            if (links.Any(item => item.LocalDocumentId == documentId))
                await cache.SaveAsync(Key(scope), links.Where(item => item.LocalDocumentId != documentId).ToList(), ct);
        }
        finally { _gate.Release(); }
    }

    public async Task RemoveReservationAsync(Guid reservationId, CancellationToken ct = default)
    {
        var scope = Scope();
        await _gate.WaitAsync(ct);
        try
        {
            var links = (await cache.GetAsync<List<ReservationDocumentLink>>(Key(scope), cancellationToken: ct))?.Value ?? [];
            if (Scope() != scope) throw new OperationCanceledException("The active trip changed.");
            await cache.SaveAsync(Key(scope), links.Where(item => item.ReservationId != reservationId).ToList(), ct);
        }
        finally { _gate.Release(); }
    }
}
