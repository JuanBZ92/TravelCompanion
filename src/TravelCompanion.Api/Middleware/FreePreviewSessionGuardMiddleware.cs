using TravelCompanion.Api.Services;
using TravelCompanion.Shared;

namespace TravelCompanion.Api.Middleware;

public sealed class FreePreviewSessionGuardMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, UserSessionService sessionService)
    {
        if (context.Request.Path.StartsWithSegments("/api")
            && context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var session = await sessionService.GetSessionContextAsync(context, context.RequestAborted);
            if (session?.AccessMode == SessionAccessMode.FreeMapPreview
                && !IsAllowedFreePreviewPath(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await Results.Problem(
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "This session only provides access to the free map preview.")
                    .ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }

    private static bool IsAllowedFreePreviewPath(HttpRequest request)
    {
        var parts = request.Path.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (parts.Length == 5 && parts[0] == "api" && parts[1] == "mobile" && parts[2] == "recommendations"
            && Guid.TryParse(parts[3], out _) && parts[4] == "favorite"
            && (HttpMethods.IsPut(request.Method) || HttpMethods.IsDelete(request.Method))) return true;
        if (HttpMethods.IsGet(request.Method) && request.Path.Equals("/api/ai/day-plans/options")
            || HttpMethods.IsPost(request.Method) && (request.Path.Equals("/api/ai/day-plans")
                || request.Path.Equals("/api/ai/day-plans/apply")
                || request.Path.Equals("/api/ai/day-plans/replace"))) return true;
        if (parts.Length is 5 or 6 && parts[0] == "api" && parts[1] == "mobile" && parts[2] == "trips"
            && Guid.TryParse(parts[3], out _) && parts[4] == "preparation"
            && (HttpMethods.IsGet(request.Method) || HttpMethods.IsPut(request.Method))) return true;
        if (HttpMethods.IsPost(request.Method)
            && string.Equals(request.Path.Value, "/api/auth/logout", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // These endpoints validate identity and ownership before exposing data or granting access.
        if (request.Path.StartsWithSegments("/api/mobile/conversion")
            || request.Path.StartsWithSegments("/api/mobile/account")
            || request.Path.StartsWithSegments("/api/mobile/purchases")
            || request.Path.StartsWithSegments("/api/mobile/builder/setup")
            || request.Path.StartsWithSegments("/api/mobile/itinerary")
            || request.Path.StartsWithSegments("/api/mobile/places")
            || request.Path.StartsWithSegments("/api/mobile/pass")
            || request.Path.StartsWithSegments("/api/ai/travel-chat")
            || request.Path.StartsWithSegments("/api/ai/save-itinerary-item")
            || request.Path.StartsWithSegments("/api/ai/save_itinerary_item")
            || request.Path.StartsWithSegments("/api/ai/feedback")
            || request.Path.StartsWithSegments("/api/me/travel-preference-profile")
            || request.Path.StartsWithSegments("/api/mobile/proposals"))
        {
            return true;
        }

        if (HttpMethods.IsGet(request.Method)
            && (request.Path.Equals("/api/notifications/reminders")
                || request.Path.StartsWithSegments("/api/mobile/sync-state")
                || request.Path.StartsWithSegments("/api/mobile/bootstrap")
                || request.Path.StartsWithSegments("/api/mobile/today")
                || request.Path.StartsWithSegments("/api/mobile/recommendations")))
        {
            return true;
        }

        return HttpMethods.IsGet(request.Method)
            && request.Path.StartsWithSegments("/api/mobile/free-map");
    }
}
