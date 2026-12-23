using System.Net.Http.Json;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Services;

public sealed partial class TravelCompanionApiClient
{
    // Preserve 401 vs 403 here. The map can keep showing the authorized local
    // catalog when only routing has been withdrawn.
    internal async Task<ApiCallResult<ItineraryRouteDto>> GetDayRouteAsync(string token, Guid destinationId,
        ItineraryRouteRequest route, CancellationToken ct)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"api/mobile/itinerary/{destinationId}/route", token);
        request.Content = JsonContent.Create(route, options: JsonOptions);
        using var response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            return ApiCallResult<ItineraryRouteDto>.FromStatusCode(response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<ItineraryRouteDto>(JsonOptions, ct).ConfigureAwait(false);
        return result is null ? new(ApiCallStatus.InvalidResponse) : ApiCallResult<ItineraryRouteDto>.Success(result);
    }
}
