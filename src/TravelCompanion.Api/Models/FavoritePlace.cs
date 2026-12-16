namespace TravelCompanion.Api.Models;

public sealed class FavoritePlace
{
    public Guid UserId { get; set; }
    public Guid RecommendationId { get; set; }
}
