using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/integrations/yuku/v1/catalog/sync")]
[EnableRateLimiting("YukuCatalog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class YukuCatalogController(
    YukuCatalogSyncService service,
    IOptions<YukuPublishingOptions> options,
    TimeProvider? clock = null) : YukuSignedController
{
    private const int MaxBytes = 4 * 1024 * 1024;

    [HttpPost]
    [Consumes("application/json")]
    [RequestSizeLimit(MaxBytes)]
    public async Task<ActionResult<YukuCatalogResult>> Sync(CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var key = options.Value.CatalogSigningKey;
        if (key == options.Value.SigningKey) key = "";
        var signed = await ReadSignedAsync(key, "yuku.catalog.v1", MaxBytes, now, ct);
        if (signed.Result is not null) return signed.Result;

        try
        {
            var batch = JsonSerializer.Deserialize<YukuCatalogBatch>(signed.Value!, EnvelopeOptions);
            if (batch is null) throw new JsonException();
            return Ok(await service.SyncAsync(batch, now, ct));
        }
        catch (JsonException)
        {
            return Failure(400, "invalid_request", "Revisá el formato del catálogo.");
        }
        catch (ValidationException error)
        {
            return Failure(422, "invalid_catalog", error.Message);
        }
        catch (YukuCatalogConflict error)
        {
            return Failure(409, "catalog_conflict", error.Message);
        }
    }
}
