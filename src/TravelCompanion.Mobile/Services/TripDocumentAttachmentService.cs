namespace TravelCompanion.Mobile.Services;

public sealed record PickedTripDocument(string FileName, Func<Task<Stream>> OpenReadAsync);

public interface ITripDocumentPicker
{
    Task<PickedTripDocument?> PickAsync(string title);
}

public sealed class TripDocumentAttachmentService(
    TripDocumentStore documents,
    TripPreparationOrganizerStore organizer,
    AuthSessionService sessions,
    ITripDocumentPicker picker)
{
    public async Task<LocalTripDocument?> PickAndAttachAsync(
        LocalDocumentCategory category,
        string? preparationKey,
        string pickerTitle,
        CancellationToken ct = default)
    {
        if (!documents.CanAttach) throw new UnauthorizedAccessException();
        var user = sessions.CurrentUserId;
        var trip = sessions.CurrentTripId;
        var contextVersion = sessions.ContextVersion;
        bool IsCurrent() => sessions.HasSession && sessions.CurrentUserId == user && sessions.CurrentTripId == trip
            && sessions.ContextVersion == contextVersion;
        var file = await picker.PickAsync(pickerTitle);
        if (file is null) return null;
        if (!IsCurrent()) return null;
        await using var stream = await file.OpenReadAsync();
        if (!IsCurrent()) return null;
        var document = await documents.AttachAsync(stream, file.FileName, category, ct, contextVersion);
        if (!IsCurrent()) return null;
        if (preparationKey is not null)
        {
            try
            {
                await organizer.SetManualStateAsync(preparationKey, PreparationManualState.Pending, ct, contextVersion);
            }
            catch (Exception) when (!IsCurrent())
            {
                // The original trip can recover the saved file. Never compensate in the next trip.
                return null;
            }
            catch
            {
                try { await documents.DeleteAsync(document.Id, expectedVersion: contextVersion); }
                catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException)
                {
                    // Preserve the original storage error if rollback is unavailable.
                }
                throw;
            }
        }
        return IsCurrent() ? document : null;
    }
}
