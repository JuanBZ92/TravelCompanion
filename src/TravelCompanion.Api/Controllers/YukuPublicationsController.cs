using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/integrations/yuku/v1/trips/publish")]
[EnableRateLimiting("YukuPublish")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class YukuPublicationsController(
    YukuTripSyncService service,
    IOptions<YukuPublishingOptions> options,
    TimeProvider? clock = null) : YukuSignedController
{
    private const int MaxRequestBytes = YukuTripJson.MaxBytes + 1024;

    private sealed record PublicationRequest(JsonElement Trip, int? ExpectedRevision,
        Guid? TripId, string? NewPin, bool ConfirmPrimaryHotel);

    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(MaxRequestBytes)]
    public async Task<ActionResult<YukuPublished>> Publish(CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var signed = await ReadSignedAsync(options.Value.SigningKey, "yuku.publish.v1", MaxRequestBytes, now, ct);
        if (signed.Result is not null) return signed.Result;

        PublicationRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<PublicationRequest>(
                signed.Value!, EnvelopeOptions);
        }
        catch (JsonException)
        {
            return InvalidRequest();
        }

        if (request?.Trip.ValueKind != JsonValueKind.Object || !request.ExpectedRevision.HasValue ||
            (request.TripId is null
                ? request.ExpectedRevision != 0 || request.NewPin is not { Length: 6 } || !request.NewPin.All(char.IsAsciiDigit)
                : request.TripId == Guid.Empty || request.ExpectedRevision < 1 || request.NewPin is not null))
            return InvalidRequest();

        var payload = Encoding.UTF8.GetBytes(request.Trip.GetRawText());
        if (payload.Length > YukuTripJson.MaxBytes) return TooLarge();
        YukuExport export;
        try
        {
            export = YukuTripJson.Parse(payload);
        }
        catch (ValidationException error)
        {
            return Failure(422, "invalid_trip", error.Message);
        }
        if (export.UpdatedAtUtc > now.AddMinutes(5))
            return Failure(422, "invalid_version", "La fecha de versión está en el futuro.");
        if (export.HasAlternativeHotels && !request.ConfirmPrimaryHotel)
            return Failure(422, "confirm_primary_hotel", "Confirmá que se puede compartir el hotel principal con todo el grupo.");

        try
        {
            var target = new YukuPublicationTarget(request.TripId, request.ExpectedRevision.Value);
            var result = await service.PublishFromServerAsync(export, target, request.NewPin, ct);
            return StatusCode(request.TripId is null && result.Changed ? 201 : 200, result);
        }
        catch (ValidationException error)
        {
            return Failure(409, "publication_conflict", error.Message);
        }
        catch (KeyNotFoundException)
        {
            return Failure(409, "publication_conflict", "El viaje ya no está disponible.");
        }
    }

    private ObjectResult InvalidRequest() => Failure(400, "invalid_request", "Revisá el formato, el PIN de alta y la revisión.");
}
