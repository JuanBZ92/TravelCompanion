using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/mobile/pass")]
public sealed class TravelPassController(
    TravelCompanionDbContext dbContext,
    UserSessionService sessionService,
    FreeTrialAccessService freeTrialAccessService,
    IPasswordHasher<BuilderAccessGrant> pinHasher,
    ILogger<TravelPassController> logger) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<TrialAccessStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        var session = await sessionService.GetSessionContextAsync(HttpContext, cancellationToken);
        return session is null
            ? Unauthorized()
            : Ok(await freeTrialAccessService.GetStatusAsync(session.User.Id, cancellationToken));
    }

    [HttpPost("redeem")]
    [EnableRateLimiting("PinLogin")]
    public async Task<ActionResult<AuthSessionDto>> Redeem(
        RedeemTravelPassRequest request,
        CancellationToken cancellationToken)
    {
        if (DbExecutionStrategy.ShouldExecute(dbContext))
            return await DbExecutionStrategy.ExecuteAsync(dbContext,
                () => Redeem(request, cancellationToken), cancellationToken);

        var session = await sessionService.GetSessionContextAsync(HttpContext, cancellationToken);
        if (session is null || session.User.DeletedAtUtc.HasValue) return Unauthorized();
        if (session.AccessMode != SessionAccessMode.FreeMapPreview) return ActivationConflict();
        if (request.ActivationId.HasValue || request.ExpectedUserId.HasValue || request.ExpectedTripId.HasValue)
        {
            if (request.ActivationId.GetValueOrDefault() == Guid.Empty || request.ExpectedUserId != session.User.Id
                || request.ExpectedTripId != session.TripId) return ActivationConflict();
        }

        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken) : null;
        var trial = await freeTrialAccessService.GetGrantAsync(session.User.Id, cancellationToken);
        if (trial is null || trial.TripId != session.TripId || trial.ConvertedAtUtc.HasValue)
            return ActivationConflict();
        if (freeTrialAccessService.ToStatus(trial).State == TrialAccessState.Expired)
            return StatusCode(StatusCodes.Status410Gone, new { code = "expired_trial" });

        Trip? trip = null;
        if (session.TripId is Guid tripId)
        {
            try { await TripConcurrencyLock.LockAsync(dbContext, tripId, cancellationToken); }
            catch (KeyNotFoundException) { return ActivationConflict(); }
            trip = await dbContext.Trips.AsNoTracking().SingleOrDefaultAsync(t => t.Id == tripId
                && t.AppUserId == session.User.Id && !t.IsArchived && t.DestinationId == trial.DestinationId
                && t.ExperienceMode == ExperienceMode.SelfServiceBuilder, cancellationToken);
            if (trip is null) return ActivationConflict();
        }

        var now = DateTimeOffset.UtcNow;
        var candidates = await dbContext.BuilderAccessGrants.Include(g => g.Destination)
            .Where(g => !g.IsTrial && g.DestinationId == trial.DestinationId && g.PinHash != null
                && g.Status == BuilderAccessStatus.Active && g.RevokedAtUtc == null
                && g.TripId == null && g.RedeemedAtUtc == null
                && g.PurchaseTransactionId == null && g.Origin == null && g.PurchasedAtUtc == null
                && (g.OrderReference == null || !g.OrderReference.StartsWith("internal-beta-")
                    && g.OrderReference != "initial-test-access")
                && (!g.ExpiresAtUtc.HasValue || g.ExpiresAtUtc > now))
            .ToListAsync(cancellationToken);
        var paid = candidates.FirstOrDefault(g => MatchesPin(g, request.Pin));
        if (paid is null) return InvalidPin();

        now = DateTimeOffset.UtcNow;
        var maximum = new[] { now.AddYears(1), paid.ExpiresAtUtc ?? DateTimeOffset.MaxValue,
            paid.MaximumExpiresAtUtc ?? DateTimeOffset.MaxValue }.Min();
        if (maximum <= now || trip is not null && !StorePurchaseService.IsTripWithinCoverage(trip, maximum))
            return InvalidPin();
        var end = trip is null ? maximum : StorePurchaseService.CalculateExpiry(trip, maximum);
        if (end <= now || freeTrialAccessService.ToStatus(trial, now).State == TrialAccessState.Expired)
            return StatusCode(StatusCodes.Status410Gone, new { code = "expired_trial" });

        trial.TripId = null;
        trial.ConvertedAtUtc = trial.RevokedAtUtc = now;
        trial.Status = BuilderAccessStatus.Revoked;
        paid.AppUserId = session.User.Id;
        paid.TripId = trip?.Id;
        paid.FreePolicy = trial.FreePolicy;
        paid.TrialEditingStartedAtUtc = trial.TrialEditingStartedAtUtc;
        paid.RedeemedAtUtc = now;
        paid.MaximumExpiresAtUtc = maximum;
        paid.ExpiresAtUtc = end;

        try
        {
            // RedeemedAtUtc is a concurrency token even when both trips are null.
            if (!await ConsumeFreeSessionAsync(session, now, cancellationToken)) return ActivationConflict();
            await dbContext.SaveChangesAsync(cancellationToken);
            var (issued, token) = await sessionService.CreateSessionAsync(session.User, cancellationToken,
                paid.TripId, SessionAccessMode.Builder, end - now);
            if (request.ActivationId is Guid activationId)
            {
                dbContext.PassActivations.Add(new PassActivation
                {
                    SourceSessionId = session.SessionId, ActivationId = activationId,
                    PaidSessionId = issued.Id, GrantId = paid.Id, TripId = paid.TripId
                });
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            if (transaction is not null) await transaction.CommitAsync(cancellationToken);
            logger.LogInformation("Simulated travel pass activated.");
            return Ok(PaidSession(session.User, token, paid));
        }
        catch (DbUpdateConcurrencyException) { return ActivationConflict(); }
    }

    [HttpPost("recover")]
    [EnableRateLimiting("PinLogin")]
    public async Task<ActionResult<AuthSessionDto>> Recover(
        RedeemTravelPassRequest request, CancellationToken cancellationToken)
    {
        if (request.ActivationId is not Guid activationId || activationId == Guid.Empty
            || request.ExpectedUserId is not Guid userId || userId == Guid.Empty) return ActivationConflict();

        var current = await sessionService.GetSessionContextAsync(HttpContext, cancellationToken);
        if (current is not null)
        {
            if (current.AccessMode != SessionAccessMode.FreeMapPreview || current.User.Id != userId
                || current.TripId != request.ExpectedTripId) return ActivationConflict();
            // The original bearer is still live. Do not look up or claim any PIN.
            return Conflict(new { code = "activation_unconfirmed" });
        }
        var activation = await sessionService.FindPassActivationAsync(
            HttpContext, activationId, userId, request.ExpectedTripId, cancellationToken);
        if (activation?.PaidSession.User is not AppUser user) return Unauthorized();
        if (!MatchesPin(activation.Grant, request.Pin)) return InvalidPin();

        // Rotate the original token instead of creating parallel access or storing plaintext.
        var token = UserSessionService.RotatePassSessionToken(activation);
        try { await dbContext.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { return ActivationConflict(); }
        return Ok(PaidSession(user, token, activation.Grant));
    }

    private async Task<bool> ConsumeFreeSessionAsync(UserSessionContext session, DateTimeOffset now, CancellationToken ct)
    {
        var source = dbContext.AppUserSessions.Where(s => s.Id == session.SessionId && s.UserId == session.User.Id
            && s.TripId == session.TripId && s.AccessMode == SessionAccessMode.FreeMapPreview
            && s.RevokedAt == null && s.ExpiresAt > now);
        if (dbContext.Database.IsRelational())
            return await source.ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now), ct) == 1;
        var row = await source.SingleOrDefaultAsync(ct);
        if (row is null) return false;
        row.RevokedAt = now;
        return true;
    }

    private bool MatchesPin(BuilderAccessGrant grant, string pin) =>
        !string.IsNullOrWhiteSpace(grant.PinHash)
        && pinHasher.VerifyHashedPassword(grant, grant.PinHash, pin) != PasswordVerificationResult.Failed;

    private AuthSessionDto PaidSession(AppUser user, string token, BuilderAccessGrant grant) =>
        new(user.Id, user.Email, user.DisplayName, false, token, grant.TripId, grant.Destination?.Name,
            SessionAccessMode.Builder, ExperienceMode.SelfServiceBuilder,
            TravelerAccessService.CreateCapabilities(ExperienceMode.SelfServiceBuilder, !grant.TripId.HasValue),
            freeTrialAccessService.ToStatus(grant), user.EmailVerified);

    private ConflictObjectResult ActivationConflict() => Conflict(new { code = "activation_conflict" });
    private UnprocessableEntityObjectResult InvalidPin() => UnprocessableEntity(new { code = "invalid_pin" });
}
