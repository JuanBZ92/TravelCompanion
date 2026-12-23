using Microsoft.AspNetCore.Mvc;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[Route("api/mobile/itinerary")]
public sealed class TravelerItineraryController(TravelerItineraryService service) : ControllerBase
{
    [HttpPost]
    public Task<ActionResult<ItineraryItemMutationResponse>> Create(ItineraryItemMutationRequest request, CancellationToken cancellationToken) =>
        Execute(() => service.CreateAsync(HttpContext, request, cancellationToken));

    [HttpPatch("{id:guid}")]
    public Task<ActionResult<ItineraryItemMutationResponse>> Update(Guid id, ItineraryItemMutationRequest request, CancellationToken cancellationToken) =>
        Execute(() => service.UpdateAsync(HttpContext, id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public Task<ActionResult<ItineraryItemMutationResponse>> Delete(Guid id, [FromQuery] int expectedRevision,
        CancellationToken cancellationToken, [FromQuery] bool undo = false, [FromQuery] Guid? expectedTripId = null) =>
        Execute(() => service.DeleteAsync(HttpContext, id, expectedRevision, cancellationToken, undo, expectedTripId));

    private async Task<ActionResult<ItineraryItemMutationResponse>> Execute(Func<Task<ItineraryItemMutationResponse>> action)
    {
        try
        {
            var result = await action();
            return result.Success ? Ok(result) : Conflict(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (BuilderRevisionConflictException exception)
        {
            return Conflict(new ItineraryItemMutationResponse(false, exception.Message, exception.CurrentRevision));
        }
        catch (TrialUpgradeRequiredException exception)
        {
            return StatusCode(StatusCodes.Status402PaymentRequired,
                new { message = exception.Message, trialAccess = exception.Status });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = exception.Message });
        }
    }
}
