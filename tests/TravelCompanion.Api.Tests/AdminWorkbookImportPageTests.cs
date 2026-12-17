using System.Net;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Pages.Admin;
using TravelCompanion.Api.Services;

namespace TravelCompanion.Api.Tests;

public sealed class AdminWorkbookImportPageTests
{
    [Fact]
    public async Task Trip_preview_and_confirmation_do_not_display_the_external_id_or_pin()
    {
        const string path = "/admin/import/trip";
        const string pin = "823694";
        await using var factory = new AdminPageFactory();
        using var client = factory.CreateBrowser();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await YukuTripSyncTests.SeedAsync(db);
        await AdminPageFactory.LoginAsync(client);

        var page = await client.GetStringAsync(path);
        var template = await client.GetByteArrayAsync(path + "?handler=Template");
        using var upload = new MultipartFormDataContent
        {
            { new StringContent(AdminPageFactory.Token(page)), "__RequestVerificationToken" },
            { new StringContent(string.Empty), "PreviewWorkbookBase64" },
            { new ByteArrayContent(FillTripTemplate(template, pin)), "Workbook", "trip.xlsx" }
        };
        using var previewResponse = await client.PostAsync(path + "?handler=Preview", upload);
        Assert.Equal(HttpStatusCode.OK, previewResponse.StatusCode);
        var preview = await previewResponse.Content.ReadAsStringAsync();
        Assert.Contains("Preview listo", preview);
        Assert.False(await db.Trips.AnyAsync());

        using var confirm = new MultipartFormDataContent
        {
            { new StringContent(AdminPageFactory.Token(preview)), "__RequestVerificationToken" },
            { new StringContent(AdminPageFactory.InputValue(preview, "PreviewWorkbookBase64")), "PreviewWorkbookBase64" }
        };
        using var result = await client.PostAsync(path + "?handler=Import", confirm);
        Assert.Equal(HttpStatusCode.Redirect, result.StatusCode);
        var confirmation = await client.GetStringAsync(result.Headers.Location);
        Assert.Contains("Import completo", confirmation);
        var externalId = await db.Trips.Select(trip => trip.ExternalId).SingleAsync();
        Assert.False(string.IsNullOrWhiteSpace(externalId));
        foreach (var html in new[] { preview, confirmation })
        {
            var text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", ""));
            Assert.DoesNotContain(externalId, text);
            Assert.DoesNotContain(pin, text);
        }
    }

    private static byte[] FillTripTemplate(byte[] template, string pin)
    {
        using var input = new MemoryStream(template);
        using var workbook = new XLWorkbook(input);
        var sheet = workbook.Worksheet("Crear viaje");
        sheet.Cell("B1").Value = pin;
        sheet.Cell("B2").Value = "Cliente prueba";
        sheet.Cell("B3").Value = "japon";
        sheet.Cell("B4").Value = new DateTime(2026, 10, 1);
        sheet.Cell("B5").Value = new DateTime(2026, 10, 3);
        sheet.Cell("B6").Value = "Asia/Tokyo";
        sheet.Cell("A10").Value = 1;
        sheet.Cell("B10").Value = new DateTime(2026, 10, 1);
        sheet.Cell("C10").Value = "Tokyo";
        sheet.Cell("D10").Value = "Hotel Test";
        sheet.Cell("E10").Value = "Tarde";
        sheet.Cell("F10").Value = "autofill";
        sheet.Cell("J10").Value = "No";
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    [Fact]
    public async Task Trip_preview_replaces_the_initial_empty_hidden_field_value()
    {
        await using var dbContext = CreateDbContext();
        var page = new TripImportModel(new TripWorkbookImportService(
            dbContext,
            new PasswordHasher<Trip>(),
            NullLogger<TripWorkbookImportService>.Instance));
        ConfigurePage(page, CreateWorkbook());

        await page.OnPostPreviewAsync();

        Assert.False(page.ModelState.ContainsKey(nameof(page.PreviewWorkbookBase64)));
        Assert.False(string.IsNullOrWhiteSpace(page.PreviewWorkbookBase64));
    }

    private static void ConfigurePage(TripImportModel page, byte[] workbookBytes)
    {
        page.PageContext = CreatePageContext();
        page.Workbook = CreateFormFile(workbookBytes);
        page.ModelState.SetModelValue(
            nameof(page.PreviewWorkbookBase64),
            new ValueProviderResult(string.Empty));
    }

    private static PageContext CreatePageContext() => new()
    {
        HttpContext = new DefaultHttpContext()
    };

    private static FormFile CreateFormFile(byte[] workbookBytes) => new(
        new MemoryStream(workbookBytes),
        0,
        workbookBytes.Length,
        "Workbook",
        "workbook.xlsx");

    private static byte[] CreateWorkbook()
    {
        using var workbook = new XLWorkbook();
        workbook.AddWorksheet("Sheet1").Cell("A1").Value = "Test";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static TravelCompanionDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<TravelCompanionDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new TravelCompanionDbContext(options);
    }
}
