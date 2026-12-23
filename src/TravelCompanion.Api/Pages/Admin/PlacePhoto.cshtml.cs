using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Pages.Admin;

[RequestSizeLimit(PlacePhoto.MaxBytes + 65536)]
[RequestFormLimits(MultipartBodyLengthLimit = PlacePhoto.MaxBytes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PlacePhotoModel(TravelCompanionDbContext db, IPlaceSource source) : PageModel
{
    [TempData] public string? StatusMessage { get; set; }
    public Recommendation Place { get; private set; } = null!;
    public Guid Version { get; private set; }
    public string Text(string english, string spanish) => ProductLanguage.Text(HttpContext, english, spanish);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        var placeId = await LoadPlaceAsync(id, ct);
        if (placeId is null) return NotFound();
        Version = await db.PlacePhotos.Where(p => p.PlaceId == placeId).Select(p => p.Version).SingleOrDefaultAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnGetPreviewAsync([FromRoute] Guid id, Guid version, CancellationToken ct)
    {
        var placeId = await LoadPlaceAsync(id, ct);
        if (placeId is null) return NotFound();
        var content = await db.PlacePhotos.Where(p => p.PlaceId == placeId && p.Version == version)
            .Select(p => p.Content).SingleOrDefaultAsync(ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return content is null ? NotFound() : File(content, "image/png");
    }

    public async Task<IActionResult> OnPostAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (!Request.HasFormContentType) return BadRequest();
        var form = await Request.ReadFormAsync(ct);
        if (form.Keys.Any(k => k is not ("action" or "version" or "owned" or "__RequestVerificationToken"))
            || form["action"].Count != 1 || form["version"].Count != 1
            || !Guid.TryParseExact(form["version"], "D", out var expected)) return BadRequest();

        var placeId = await LoadPlaceAsync(id, ct);
        if (placeId is null) return NotFound();
        var current = await db.PlacePhotos.SingleOrDefaultAsync(p => p.PlaceId == placeId, ct);
        Version = current?.Version ?? Guid.Empty;
        if (Version != expected) return await ConflictAsync(id, ct);

        if (form["action"] == "remove" && current is not null && form.Files.Count == 0)
        {
            db.PlacePhotos.Remove(current);
        }
        else if (form["action"] == "upload" && form["owned"] == "yes" && form.Files.Count == 1
            && form.Files["photo"] is { Length: > 0 and <= PlacePhoto.MaxBytes, ContentType: "image/png" } file)
        {
            var bytes = new byte[file.Length];
            await using var stream = file.OpenReadStream();
            await stream.ReadExactlyAsync(bytes, ct);
            var normalized = PlacePhotoPng.Normalize(bytes);
            if (normalized is null)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                ModelState.AddModelError(string.Empty, Text("Check the PNG format and dimensions.",
                    "Revisa el formato y las dimensiones del PNG."));
                return Page();
            }
            if (current is null)
                db.PlacePhotos.Add(new PlacePhoto { PlaceId = placeId, Content = normalized });
            else
            {
                current.Content = normalized;
                current.Version = Guid.NewGuid();
            }
        }
        else return BadRequest();

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return await ConflictAsync(id, ct); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return await ConflictAsync(id, ct);
        }
        StatusMessage = Text("Photo settings saved. The app will update on sync.",
            "Cambios guardados. La app se actualizará al sincronizar.");
        return RedirectToPage(new { id });
    }

    private async Task<string?> LoadPlaceAsync(Guid id, CancellationToken ct)
    {
        var place = (await PlaceCatalog.ReadAsync(db, source, ct)).Places.SingleOrDefault(p => p.Id == id);
        if (place is null) return null;
        Place = place;
        return PlaceCatalog.StablePlaceId(place);
    }

    private async Task<IActionResult> ConflictAsync(Guid id, CancellationToken ct)
    {
        var result = await OnGetAsync(id, ct);
        Response.StatusCode = StatusCodes.Status409Conflict;
        ModelState.AddModelError(string.Empty, Text("The photo changed. Review it before trying again.",
            "La foto cambió. Revisa los cambios antes de volver a intentarlo."));
        return result;
    }
}
