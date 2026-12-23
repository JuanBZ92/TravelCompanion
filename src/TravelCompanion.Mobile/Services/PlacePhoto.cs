using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;

namespace TravelCompanion.Mobile.Services;

// Only an authorized place detail supplies a version. Never fetch a URL from a
// catalog entry or give a remote URI to MAUI's persistent image cache.
internal static partial class PlacePhoto
{
    private const int MaxBytes = 4 * 1024 * 1024;

    public static async Task<ApiCallResult<byte[]>> LoadAsync(
        HttpClient client, string token, Guid placeId, Guid version, CancellationToken ct)
    {
        if (placeId == Guid.Empty || version == Guid.Empty || string.IsNullOrWhiteSpace(token))
            return ApiCallResult<byte[]>.InvalidResponse();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/mobile/recommendations/{placeId}/photo/{version}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new("image/png"));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK) return ApiCallResult<byte[]>.FromStatusCode(response.StatusCode);
        if (response.RequestMessage?.RequestUri is { } uri && uri != request.RequestUri
            || response.Content.Headers.ContentLength is > MaxBytes
            || !string.Equals(response.Content.Headers.ContentType?.MediaType, "image/png", StringComparison.OrdinalIgnoreCase))
            return ApiCallResult<byte[]>.InvalidResponse();

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var bytes = new MemoryStream();
        var buffer = new byte[16384];
        int count;
        while ((count = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if (bytes.Length + count > MaxBytes) return ApiCallResult<byte[]>.InvalidResponse();
            bytes.Write(buffer, 0, count);
        }
        var data = bytes.ToArray();
        if (!IsPng(data)) return ApiCallResult<byte[]>.InvalidResponse();
#if ANDROID || IOS || MACCATALYST
        if (!await Task.Run(() => CanDecode(data), ct).ConfigureAwait(false))
            return ApiCallResult<byte[]>.InvalidResponse();
#endif
        return ApiCallResult<byte[]>.Success(data);
    }

    private static bool IsPng(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (data.Length < 57 || !data.StartsWith(signature) || !data.Slice(12, 4).SequenceEqual("IHDR"u8)
            || !data.Slice(data.Length - 8, 4).SequenceEqual("IEND"u8)) return false;
        var width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
        return width is > 0 and <= 4096 && height is > 0 and <= 4096 && width * height <= 4_000_000;
    }
}
