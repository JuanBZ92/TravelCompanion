using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Api.Models;

// One set per environment. Visibility is independent of product and traveler permissions.
public sealed class MobileFeatureSettings
{
    public int Id { get; set; } = 1;
    public bool PlanNow { get; set; }
    public bool Assistant { get; set; }
    public bool Journal { get; set; }
    public bool Calendar { get; set; }
    public bool ShareItinerary { get; set; }
    public bool Tomorrow { get; set; }
    public bool JournalPdf { get; set; }
    public bool ExpensesCsv { get; set; }
    public long Revision { get; set; }

    public MobileFeatureFlagsDto ToDto() =>
        new(PlanNow, Calendar, ShareItinerary, Tomorrow, JournalPdf, ExpensesCsv, Revision, Assistant, Journal);
}
