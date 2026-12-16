using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;

namespace TravelCompanion.Api.Controllers;

public abstract class YukuSignedController : ControllerBase
{
    protected static readonly JsonSerializerOptions EnvelopeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 33
    };

    protected async Task<ActionResult<byte[]>> ReadSignedAsync(
        string signingKey, string purpose, int maxBytes, DateTimeOffset now, CancellationToken ct)
    {
        // Only a signed server request can publish. Never use a traveler token or an admin cookie here.
        var key = new byte[32];
        if (signingKey is not { Length: 44 } configured ||
            !Convert.TryFromBase64String(configured, key, out var length) || length != key.Length)
            return Failure(503, "integration_disabled", "La publicación desde Yuku no está configurada.");

        var timestamp = Request.Headers["X-Yuku-Timestamp"].ToString();
        var signature = Request.Headers["X-Yuku-Signature"].ToString();
        var supplied = new byte[32];
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
            seconds < now.ToUnixTimeSeconds() - 300 || seconds > now.ToUnixTimeSeconds() + 300 ||
            signature.Length != 47 || !signature.StartsWith("v1=", StringComparison.Ordinal) ||
            !Convert.TryFromBase64String(signature[3..], supplied, out var count) || count != supplied.Length)
            return InvalidSignature();

        if (Request.ContentLength > maxBytes)
            return TooLarge();
        using var buffer = new MemoryStream();
        try
        {
            var chunk = new byte[16384];
            int read;
            while ((read = await Request.Body.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > maxBytes) return TooLarge();
                buffer.Write(chunk, 0, read);
            }
        }
        catch (BadHttpRequestException e) when (e.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }

        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, key);
        mac.AppendData(Encoding.ASCII.GetBytes($"{purpose}\n{timestamp}\n"));
        mac.AppendData(buffer.GetBuffer(), 0, (int)buffer.Length);
        if (!CryptographicOperations.FixedTimeEquals(mac.GetHashAndReset(), supplied))
            return InvalidSignature();

        return buffer.ToArray();
    }

    protected ObjectResult Failure(int status, string code, string title) =>
        Problem(statusCode: status, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    private ObjectResult InvalidSignature() => Failure(401, "invalid_signature", "Firma ausente, inválida o vencida.");
    protected ObjectResult TooLarge() => Failure(413, "payload_too_large", "El envío supera el tamaño permitido.");
}
