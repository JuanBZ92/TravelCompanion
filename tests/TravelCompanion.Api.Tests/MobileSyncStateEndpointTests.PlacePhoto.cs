using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TravelCompanion.Api.Data;
using TravelCompanion.Api.Models;
using TravelCompanion.Api.Options;
using TravelCompanion.Api.Services;
using TravelCompanion.Shared.Dtos;
using static TravelCompanion.Api.Tests.PlacePhotoPngTests;

namespace TravelCompanion.Api.Tests;

public sealed partial class MobileSyncStateEndpointTests
{
    private static readonly Guid OpenId = PlaceSelection.IdFor("ChIJplace");
    private static readonly Guid LockedId = PlaceSelection.IdFor("ChIJPlace");
    private static string PhotoPage(Guid id) => $"/admin/recommendations/{id}/photo";
    private static string Detail(Guid id) => $"/api/mobile/recommendations/{id}";
    private static string Photo(Guid id, Guid version) => $"{Detail(id)}/photo/{version}";

    [Fact]
    public async Task PlacePhoto_requires_admin_antiforgery_ownership_real_png_and_a_published_place()
    {
        await using var factory = new PhotoFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TravelCompanionDbContext>();
        await SeedPhotoCatalogAsync(db);
        using var admin = factory.CreateBrowser();
        var url = PhotoPage(OpenId);
        using var denied = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, denied.StatusCode);
        Assert.Equal("/login", denied.Headers.Location?.AbsolutePath);
        using var unauthorized = await admin.PostAsync(url, null);
        Assert.Equal(HttpStatusCode.Redirect, unauthorized.StatusCode);
        await AdminPageFactory.LoginAsync(admin);
        Assert.Contains(url, await admin.GetStringAsync("/admin/recommendations"), StringComparison.OrdinalIgnoreCase);
        var page = await admin.GetStringAsync(url);
        Assert.Contains("ChIJplace", page);
        Assert.Equal(Guid.Empty.ToString(), AdminPageFactory.InputValue(page, "version"));
        foreach (var form in new[]
        {
            PhotoForm(page, Red, token: false),
            PhotoForm(page, Red, owned: false),
            PhotoForm(page, Red, type: "image/jpeg"),
            PhotoForm(page, "<svg />"u8.ToArray()),
            PhotoForm(page, "https://example.invalid/photo.png"u8.ToArray()),
            PhotoForm(page, null)
        })
        {
            using var invalid = form;
            using var rejected = await admin.PostAsync(url, invalid);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }
        using var tooLarge = PhotoForm(page, new byte[PlacePhoto.MaxBytes + 1]);
        using var oversized = await admin.PostAsync(url, tooLarge);
        Assert.True(oversized.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge);
        using var valid = PhotoForm(page, Red);
        using var unknown = await admin.PostAsync(PhotoPage(Guid.NewGuid()), valid);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Empty(await db.PlacePhotos.ToListAsync());
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PlacePhoto_upload_replace_and_remove_invalidate_sync_and_old_urls_without_refreshing_the_catalog()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        Assert.False(db.Database.HasPendingModelChanges());
        await SeedPhotoCatalogAsync(db);
        await using var factory = new PhotoFactory(database.ConnectionString);
        using var admin = factory.CreateBrowser();
        using var free = factory.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        await LoginMobileAsync(free, FreePreviewOptions.ReservedPin);
        var initial = await ReadStateAsync(free);
        Assert.Equal(0, initial.PlacePhotoVersion);
        var detail = Detail(OpenId);
        Assert.DoesNotContain("photoVersion", await free.GetStringAsync(detail));

        var adminUrl = PhotoPage(OpenId);
        var empty = await admin.GetStringAsync(adminUrl);
        await SavePhotoAsync(admin, adminUrl, empty, Red);
        var added = await ReadStateAsync(free);
        Assert.True(added.PlacePhotoVersion > 0);
        Assert.Equal(initial with { PlacePhotoVersion = added.PlacePhotoVersion }, added);
        var first = await PhotoVersionAsync(free, OpenId);
        var photoUrl = Photo(OpenId, first);
        var current = await admin.GetStringAsync(adminUrl);
        Assert.Equal(first.ToString(), AdminPageFactory.InputValue(current, "version"));
        var preview = $"{adminUrl}?handler=Preview&version={first}";
        Assert.Equal(PlacePhotoPng.Normalize(Red), await admin.GetByteArrayAsync(preview));
        using var response = await free.GetAsync(photoUrl);
        response.EnsureSuccessStatusCode();
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.Private);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Contains("Authorization", response.Headers.Vary);
        Assert.Contains("nosniff", response.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(PlacePhotoPng.Normalize(Red), await response.Content.ReadAsByteArrayAsync());
        Assert.NotNull(response.Headers.ETag);
        using var unchanged = await ConditionalPhotoAsync(free, photoUrl, response.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        Assert.Empty(await unchanged.Content.ReadAsByteArrayAsync());
        using var anonymous = factory.CreateBrowser();
        using var denied = await ConditionalPhotoAsync(anonymous, photoUrl, response.Headers.ETag);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Null(denied.Headers.ETag);

        var stale = await db.PlacePhotos.SingleAsync();
        Assert.Equal("ChIJplace", stale.PlaceId);
        await SavePhotoAsync(admin, adminUrl, current, Blue);
        var replaced = await ReadStateAsync(free);
        Assert.True(replaced.PlacePhotoVersion > added.PlacePhotoVersion);
        Assert.Equal(initial with { PlacePhotoVersion = replaced.PlacePhotoVersion }, replaced);
        var second = await PhotoVersionAsync(free, OpenId);
        Assert.NotEqual(first, second);
        using var old = await ConditionalPhotoAsync(free, photoUrl, response.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);
        Assert.Null(old.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(preview)).StatusCode);
        Assert.Equal(PlacePhotoPng.Normalize(Blue), await free.GetByteArrayAsync(Photo(OpenId, second)));
        stale.Content = Red;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        using var conflict = PhotoForm(current, null);
        using var refused = await admin.PostAsync(adminUrl, conflict);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NotModified, (await free.GetAsync(SyncState)).StatusCode);

        await SavePhotoAsync(admin, adminUrl, await admin.GetStringAsync(adminUrl), null);
        var removed = await ReadStateAsync(free);
        Assert.True(removed.PlacePhotoVersion > replaced.PlacePhotoVersion);
        Assert.Equal(initial with { PlacePhotoVersion = removed.PlacePhotoVersion }, removed);
        Assert.DoesNotContain("photoVersion", await free.GetStringAsync(detail));
        Assert.Equal(HttpStatusCode.NotFound, (await free.GetAsync(Photo(OpenId, second))).StatusCode);
        Assert.False(await db.PlacePhotos.AnyAsync());
    }

    [PostgresItineraryIdempotencyTests.PostgresFact]
    public async Task PlacePhoto_never_leaks_to_markers_locked_places_revoked_sessions_or_withdrawn_places()
    {
        await using var database = new PerformanceDatabase();
        await database.InitializeAsync();
        await using var db = database.Open();
        await SeedPhotoCatalogAsync(db);
        await using var factory = new PhotoFactory(database.ConnectionString);
        using var admin = factory.CreateBrowser();
        using var free = factory.CreateBrowser();
        using var paid = factory.CreateBrowser();
        await AdminPageFactory.LoginAsync(admin);
        await LoginMobileAsync(free, FreePreviewOptions.ReservedPin);
        foreach (var id in new[] { OpenId, LockedId })
        {
            var url = PhotoPage(id);
            await SavePhotoAsync(admin, url, await admin.GetStringAsync(url), id == OpenId ? Red : Blue);
        }
        const string access = "/admin/builder-access";
        using var createForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AdminPageFactory.Token(await admin.GetStringAsync(access)),
            ["Input.CustomerName"] = "Prueba"
        });
        using var created = await admin.PostAsync(access + "?handler=Create", createForm);
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        var accessPage = await admin.GetStringAsync(access);
        await LoginMobileAsync(paid, Regex.Match(accessPage, @"PIN: (\d{6})").Groups[1].Value);

        var open = await PhotoVersionAsync(free, OpenId);
        var locked = await PhotoVersionAsync(paid, LockedId);
        var lockedUrl = Photo(LockedId, locked);
        using var image = await paid.GetAsync(lockedUrl);
        image.EnsureSuccessStatusCode();
        Assert.Equal(PlacePhotoPng.Normalize(Blue), await image.Content.ReadAsByteArrayAsync());
        Assert.NotNull(image.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotFound, (await paid.GetAsync(Photo(OpenId, locked))).StatusCode);
        var map = await free.GetStringAsync("/api/mobile/free-map/tokyo");
        Assert.Contains(OpenId.ToString(), map);
        Assert.DoesNotContain("photoVersion", map);
        Assert.DoesNotContain(open.ToString(), map);
        Assert.DoesNotContain(LockedId.ToString(), map);
        Assert.DoesNotContain(locked.ToString(), map);
        Assert.Equal(HttpStatusCode.NotFound, (await free.GetAsync(Detail(LockedId))).StatusCode);
        using var inaccessible = await ConditionalPhotoAsync(free, lockedUrl, image.Headers.ETag);
        Assert.Equal(HttpStatusCode.NotFound, inaccessible.StatusCode);
        Assert.Null(inaccessible.Headers.ETag);
        using var revoke = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = AdminPageFactory.Token(accessPage),
            ["id"] = AdminPageFactory.InputValue(accessPage, "id")
        });
        using var revoked = await admin.PostAsync(access + "?handler=Revoke", revoke);
        Assert.Equal(HttpStatusCode.Redirect, revoked.StatusCode);
        using var denied = await ConditionalPhotoAsync(paid, lockedUrl, image.Headers.ETag);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Null(denied.Headers.ETag);

        factory.Items[0] = factory.Items[0] with { Name = "Renamed" };
        Assert.Equal(open, await PhotoVersionAsync(free, OpenId));
        factory.Items[0] = factory.Items[0] with { Free = false };
        Assert.Equal(HttpStatusCode.NotFound, (await free.GetAsync(Photo(OpenId, open))).StatusCode);
        factory.Items[0] = factory.Items[0] with { GooglePlaceId = "Other", Free = true };
        Assert.Equal(HttpStatusCode.NotFound, (await free.GetAsync(Photo(OpenId, open))).StatusCode);
        Assert.DoesNotContain("photoVersion", await free.GetStringAsync(Detail(PlaceSelection.IdFor("Other"))));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(PhotoPage(OpenId))).StatusCode);
    }

    private static async Task<Guid> PhotoVersionAsync(HttpClient client, Guid id)
    {
        var detail = await client.GetFromJsonAsync<RecommendationDto>(Detail(id), JsonOptions);
        Assert.NotNull(detail?.PhotoVersion);
        return detail.PhotoVersion.Value;
    }

    private static async Task<HttpResponseMessage> ConditionalPhotoAsync(HttpClient client, string url, EntityTagHeaderValue etag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.IfNoneMatch.Add(etag);
        return await client.SendAsync(request);
    }

    private static async Task SavePhotoAsync(HttpClient admin, string url, string page, byte[]? content)
    {
        using var form = PhotoForm(page, content);
        using var saved = await admin.PostAsync(url, form);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal(url, saved.Headers.Location?.OriginalString);
    }

    private static MultipartFormDataContent PhotoForm(string page, byte[]? bytes, bool token = true,
        bool owned = true, string type = "image/png")
    {
        var form = new MultipartFormDataContent();
        if (token) form.Add(new StringContent(AdminPageFactory.Token(page)), "__RequestVerificationToken");
        form.Add(new StringContent(AdminPageFactory.InputValue(page, "version")), "version");
        form.Add(new StringContent(bytes is null ? "remove" : "upload"), "action");
        if (bytes is null) return form;
        if (owned) form.Add(new StringContent("yes"), "owned");
        var photo = new ByteArrayContent(bytes);
        photo.Headers.ContentType = new MediaTypeHeaderValue(type);
        form.Add(photo, "photo", "synthetic.png");
        return form;
    }

    private static async Task SeedPhotoCatalogAsync(TravelCompanionDbContext db)
    {
        var destination = new Destination
        {
            Id = Guid.NewGuid(), Name = "Japan", Slug = "japon", Country = "Japan",
            HeroImageUrl = "", ShortDescription = "Test"
        };
        db.Destinations.Add(destination);
        db.FreeMapCities.Add(new FreeMapCity
        {
            Id = Guid.NewGuid(), DestinationId = destination.Id, CitySlug = "tokyo", DisplayName = "Tokyo",
            CenterLatitude = 35.681236m, CenterLongitude = 139.767125m
        });
        await db.SaveChangesAsync();
    }

    private sealed class PhotoFactory(string? postgres = null) : AdminPageFactory(postgres)
    {
        public YukuCatalogItem[] Items { get; } =
        [
            new("ChIJplace", "Synthetic", "Tokyo", "place", 35.681236m, 139.767125m, Free: true),
            new("ChIJPlace", "Synthetic", "Tokyo", "place", 35.681m, 139.768m)
        ];

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPlaceSource>();
                services.AddSingleton<IPlaceSource>(new SyntheticPlaces(Items));
            });
        }
    }
}
