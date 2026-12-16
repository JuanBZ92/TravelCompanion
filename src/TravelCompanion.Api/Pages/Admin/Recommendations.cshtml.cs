using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Pages.Admin;

public sealed class RecommendationsModel(TravelCompanionDbContext db, IPlaceSource? placeSource = null) : PageModel
{
    private const int PageSize = 50;
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public int PageNumber { get; set; } = 1;
    public List<Recommendation> Places { get; private set; } = [];
    public int PageCount { get; private set; }
    public int Total { get; private set; }
    public bool Unavailable { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var catalog = await PlaceCatalog.ReadAsync(db, placeSource, cancellationToken);
            var term = Search?.Trim();
            var matches = catalog.Places.Where(p => string.IsNullOrEmpty(term)
                || p.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || p.Neighborhood.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Title).ThenBy(p => p.Id).ToList();
            Total = matches.Count;
            PageCount = Math.Max(1, (Total + PageSize - 1) / PageSize);
            PageNumber = Math.Clamp(PageNumber, 1, PageCount);
            Places = matches.Skip((PageNumber - 1) * PageSize).Take(PageSize).ToList();
        }
        catch (PlaceSourceUnavailableException)
        {
            Unavailable = true;
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }
}
