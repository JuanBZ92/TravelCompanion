using System.Security.Cryptography;
using System.Text.Json;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Shared;

public static class ItineraryCreationIdentity
{
    // A client may reload the itinerary or confirm an overlap while retrying the same creation.
    public static string ContentHash(ItineraryItemMutationRequest request)
    {
        var content = request with { ExpectedRevision = 0, IdempotencyKey = "", ConfirmOverlap = false };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(content);
        try { return Convert.ToHexString(SHA256.HashData(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
