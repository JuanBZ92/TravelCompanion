using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;

namespace TravelCompanion.Api.Pages.Admin;

public sealed class MobileFeaturesModel(TravelCompanionDbContext db) : PageModel
{
    [TempData] public string? StatusMessage { get; set; }
    public MobileFeatureSettings Settings { get; private set; } = new();
    public (string Key, string Label, bool Visible)[] Choices =>
    [
        (nameof(Settings.Assistant), "Asistente de viaje", Settings.Assistant),
        (nameof(Settings.Journal), "Diario y recuerdos (Gastos sigue disponible al desactivarlo)", Settings.Journal),
        (nameof(Settings.PlanNow), "Un plan para ahora (requiere el Asistente)", Settings.PlanNow),
        (nameof(Settings.Calendar), "Importar y exportar el calendario iCalendar", Settings.Calendar),
        (nameof(Settings.ShareItinerary), "Compartir el itinerario como texto", Settings.ShareItinerary),
        (nameof(Settings.Tomorrow), "Mañana a un vistazo", Settings.Tomorrow),
        (nameof(Settings.JournalPdf), "Exportar el diario a PDF en Android (requiere el Diario)", Settings.JournalPdf),
        (nameof(Settings.ExpensesCsv), "Exportar los gastos a CSV", Settings.ExpensesCsv)
    ];

    public async Task OnGetAsync(CancellationToken ct) =>
        Settings = await db.MobileFeatureSettings.AsNoTracking().SingleAsync(ct);

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!Request.HasFormContentType) return BadRequest();
        var form = await Request.ReadFormAsync(ct);
        var selected = form["enabled"];
        var enabled = selected.ToHashSet(StringComparer.Ordinal);
        if (form.Files.Count != 0
            || form.Keys.Any(key => key is not ("revision" or "enabled" or "__RequestVerificationToken"))
            || form["revision"].Count != 1
            || !long.TryParse(form["revision"], NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            || enabled.Count != selected.Count || enabled.Except(Choices.Select(c => c.Key)).Any())
            return BadRequest("Revisa las funciones seleccionadas y vuelve a cargar la página.");

        var row = await db.MobileFeatureSettings.SingleAsync(ct);
        if (row.Revision != revision) return await ConflictAsync(ct);
        row.Assistant = enabled.Contains(nameof(row.Assistant));
        row.Journal = enabled.Contains(nameof(row.Journal));
        row.PlanNow = enabled.Contains(nameof(row.PlanNow));
        row.Calendar = enabled.Contains(nameof(row.Calendar));
        row.ShareItinerary = enabled.Contains(nameof(row.ShareItinerary));
        row.Tomorrow = enabled.Contains(nameof(row.Tomorrow));
        row.JournalPdf = enabled.Contains(nameof(row.JournalPdf));
        row.ExpensesCsv = enabled.Contains(nameof(row.ExpensesCsv));
        if (db.Entry(row).State == EntityState.Modified)
        {
            row.Revision++;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await ConflictAsync(ct); }
        }

        StatusMessage = "Configuración guardada. Los dispositivos la recibirán al sincronizar.";
        return RedirectToPage();
    }

    private async Task<IActionResult> ConflictAsync(CancellationToken ct)
    {
        await OnGetAsync(ct);
        Response.StatusCode = StatusCodes.Status409Conflict;
        ModelState.AddModelError(string.Empty,
            "Otra persona guardó cambios. Se muestran los valores actuales. Revísalos antes de volver a guardar.");
        return Page();
    }
}
