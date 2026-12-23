using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

internal enum PassStatus
{
    Confirmed, InvalidPin, Expired, Conflict, Unconfirmed, Unauthorized, Limited, Disabled, Uncertain, Stale
}

internal sealed class PassResponse(PassStatus status, AuthSessionDto? session = null)
{
    public PassStatus Status { get; } = status;
    public AuthSessionDto? Session { get; } = session;
}

public sealed partial class TravelCompanionApiClient
{
    internal async Task<PassResponse> RedeemTravelPassAsync(string token, RedeemTravelPassRequest activation,
        bool recover, CancellationToken ct)
    {
        var path = recover ? "api/mobile/pass/recover" : "api/mobile/pass/redeem";
        using var request = CreateAuthorizedRequest(HttpMethod.Post, path, token);
        request.Content = JsonContent.Create(activation, options: JsonOptions);
        try
        {
            using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    var session = await response.Content.ReadFromJsonAsync<AuthSessionDto>(JsonOptions, ct).ConfigureAwait(false);
                    return session is null ? new(PassStatus.Uncertain) : new(PassStatus.Confirmed, session);
                case HttpStatusCode.BadRequest:
                case HttpStatusCode.UnprocessableEntity: return new(PassStatus.InvalidPin);
                case HttpStatusCode.Gone: return new(PassStatus.Expired);
                case HttpStatusCode.Unauthorized:
                case HttpStatusCode.Forbidden: return new(PassStatus.Unauthorized);
                case HttpStatusCode.TooManyRequests: return new(PassStatus.Limited);
                case HttpStatusCode.NotFound: return new(PassStatus.Disabled);
                case HttpStatusCode.Conflict:
                    var error = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct).ConfigureAwait(false);
                    return new(error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code)
                        && code.ValueKind == JsonValueKind.String && code.GetString() == "activation_unconfirmed"
                        ? PassStatus.Unconfirmed : PassStatus.Conflict);
                default: return new(PassStatus.Uncertain);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // A timeout, broken response or native transport error can follow a committed exchange.
            // Never log its request, error body or exception text. Only recovery can resolve it.
            return new(PassStatus.Uncertain);
        }
    }
}
