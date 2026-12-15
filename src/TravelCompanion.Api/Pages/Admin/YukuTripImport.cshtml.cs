using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Pages.Admin;

[RequestSizeLimit(YukuTripJson.MaxBytes + 65536)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class YukuTripImportModel(YukuTripSyncService service, IMemoryCache cache) : PageModel
{
    [TempData] public string? StatusMessage { get; set; }
    public YukuPreview? Preview { get; private set; }
    public Guid Ticket { get; private set; }

    private string CacheKey => $"yuku-preview:{User.Identity!.Name}:{Ticket:N}";

    public async Task<IActionResult> OnPostPreviewAsync(IFormFile? file, bool includeCodes, CancellationToken ct)
    {
        if (file is null || file.Length is 0 or > YukuTripJson.MaxBytes ||
            !string.Equals(Path.GetExtension(file.FileName), ".json", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError("", "Seleccioná un archivo .json de hasta 2 MB.");
            return Page();
        }

        try
        {
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            Preview = await service.PreviewAsync(buffer.ToArray(), includeCodes, ct);
            Ticket = Guid.NewGuid();
            cache.Set(CacheKey, Preview, TimeSpan.FromMinutes(10));
        }
        catch (ValidationException error)
        {
            ModelState.AddModelError("", error.Message);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostPublishAsync(Guid ticket, string? newPin, CancellationToken ct)
    {
        Ticket = ticket;
        if (!cache.TryGetValue<YukuPreview>(CacheKey, out var preview) || preview is null)
        {
            ModelState.AddModelError("", "La vista previa venció o no está disponible. Volvé a subir el JSON.");
            return Page();
        }
        try
        {
            var result = await service.PublishAsync(preview, newPin, ct);
            cache.Remove(CacheKey);
            StatusMessage = result.Changed
                ? $"Viaje Premium publicado. Revisión {result.Revision}."
                : $"Viaje al día. Se mantuvo la revisión {result.Revision}.";
            return RedirectToPage();
        }
        catch (ValidationException error)
        {
            Preview = preview;
            ModelState.AddModelError("", error.Message);
            return Page();
        }
    }
}
