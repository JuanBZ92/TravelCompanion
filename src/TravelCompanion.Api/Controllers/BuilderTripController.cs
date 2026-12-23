using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/mobile/builder/setup")]
public sealed class BuilderTripController(BuilderTripService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BuilderTripSetupDto>> Get(CancellationToken cancellationToken)
    {
        var result = await service.GetAsync(HttpContext, cancellationToken);
        return result is null ? Forbid() : Ok(result);
    }

    [HttpPut]
    public async Task<ActionResult<BuilderTripSetupDto>> Save(SaveBuilderTripSetupRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.SaveAsync(HttpContext, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (BuilderRevisionConflictException exception)
        {
            return Conflict(new { message = exception.Message, currentRevision = exception.CurrentRevision });
        }
        catch (TrialUpgradeRequiredException exception)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, exception.Status);
        }
        catch (TransferConflictException exception)
        {
            return BadRequest(new { code = "transfer_conflict", message = exception.Message });
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_BuilderSetupReceipts" })
        {
            return Conflict(new { code = "setup_conflict" });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpDelete]
    public async Task<ActionResult<BuilderTripSetupDto>> Delete(
        DeleteBuilderTripSetupRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.DeleteAsync(HttpContext, request, cancellationToken));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (BuilderRevisionConflictException exception)
        {
            return Conflict(new { message = exception.Message, currentRevision = exception.CurrentRevision });
        }
        catch (TrialUpgradeRequiredException exception)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired, exception.Status);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }
}
