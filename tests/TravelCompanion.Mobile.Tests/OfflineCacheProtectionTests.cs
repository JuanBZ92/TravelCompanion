extern alias Logout;

using System.Globalization;
using System.Security.Cryptography;
using L = Logout::TravelCompanion.Mobile.Services;
using Secure = Logout::SecureStorage;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class OfflineCacheProtectionTests : IDisposable
{
    private const string Secret = "offline_cache_encryption_key_v1";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("cache-protection-");
    private readonly string previousRoot = L.FileSystem.AppDataDirectory;
    private readonly CultureInfo culture = CultureInfo.CurrentUICulture;
    private readonly L.OfflineCacheService disk = new();

    public OfflineCacheProtectionTests()
    {
        L.FileSystem.AppDataDirectory = root.FullName;
        CultureInfo.CurrentUICulture = new("es");
    }

    public void Dispose()
    {
        Secure.Default.BeforeRead = null;
        L.FileSystem.AppDataDirectory = previousRoot;
        CultureInfo.CurrentUICulture = culture;
        root.Delete(recursive: true);
    }

    [Theory]
    [InlineData("es", "en-US")]
    [InlineData("en-US", "es")]
    public async Task Alternate_locale_read_does_not_change_language_or_create_a_local_copy(string from, string to)
    {
        const string key = "mobile-bootstrap-auto-trip-exercise";
        CultureInfo.CurrentUICulture = new(from);
        await disk.SaveAsync(key, "trip");
        CultureInfo.CurrentUICulture = new(to);
        Assert.Null(await disk.GetAsync<string>(key));
        Assert.Equal("trip", (await disk.GetOtherLanguageAsync<string>(key, default))?.Value);
        Assert.Equal(to, CultureInfo.CurrentUICulture.Name);
        Assert.Null(await disk.GetAsync<string>(key));
    }

    public static IEnumerable<object[]> PersonalFailures()
    {
        foreach (var key in new[] { "personal-planner-a", "personal-journal-a-drafts", "personal-expenses-a",
            "personal-document-file-a", "personal-documents-a", "offline-mutation-queue-v1", "document-links-a" })
        foreach (var failure in new[] { "wrong", "missing", "malformed", "damaged", "cancel" })
            yield return [key, failure];
    }

    [Theory]
    [MemberData(nameof(PersonalFailures))]
    public async Task Failed_read_and_direct_save_preserve_the_original_across_restart(string key, string failure)
    {
        await disk.SaveAsync(key, new[] { "original" });
        var path = Assert.Single(root.GetFiles("*.json", SearchOption.AllDirectories)).FullName;
        var pristine = await File.ReadAllBytesAsync(path);
        var secret = await Secure.Default.GetAsync(Secret);
        Assert.NotNull(secret);
        using var cancel = new CancellationTokenSource();
        try
        {
            switch (failure)
            {
                case "missing": Secure.Default.Remove(Secret); break;
                case "wrong": await Secure.Default.SetAsync(Secret, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))); break;
                case "malformed": await Secure.Default.SetAsync(Secret, "invalid"); break;
                case "damaged": await File.WriteAllBytesAsync(path, pristine[..^1]); break;
            }
            var before = await File.ReadAllBytesAsync(path);
            var keyBefore = await Secure.Default.GetAsync(Secret);
            Task Read() => disk.GetAsync<string[]>(key, TimeSpan.Zero, cancel.Token);
            Task Save() => new L.OfflineCacheService().SaveAsync(key, new[] { "replacement" }, cancel.Token);
            if (failure == "cancel")
            {
                Secure.Default.BeforeRead = _ => { cancel.Cancel(); return Task.CompletedTask; };
                await Assert.ThrowsAnyAsync<OperationCanceledException>(Read);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(Save);
            }
            else
            {
                if (failure is "missing" or "malformed")
                {
                    await Assert.ThrowsAsync<L.OfflineCacheKeyUnavailableException>(Read);
                    await Assert.ThrowsAsync<L.OfflineCacheKeyUnavailableException>(() => disk.SaveAsync("mobile-catalog", 42));
                }
                else await Assert.ThrowsAnyAsync<IOException>(Read);
                await Assert.ThrowsAnyAsync<IOException>(Save);
            }
            Assert.Equal(before, await File.ReadAllBytesAsync(path));
            Assert.Equal(keyBefore, await Secure.Default.GetAsync(Secret));
            Assert.Empty(root.GetFiles("*.tmp", SearchOption.AllDirectories));
        }
        finally
        {
            Secure.Default.BeforeRead = null;
            await Secure.Default.SetAsync(Secret, secret);
            if (failure == "damaged") await File.WriteAllBytesAsync(path, pristine);
        }
        var restarted = new L.OfflineCacheService();
        Assert.Equal("original", Assert.Single((await restarted.GetAsync<string[]>(key))!.Value));
        await restarted.SaveAsync(key, new[] { "next" });
        Assert.Equal("next", Assert.Single((await disk.GetAsync<string[]>(key))!.Value));
    }

    [Fact]
    public async Task Incomplete_localized_recovery_never_promotes_a_partial_copy_or_overwrites_another_owner()
    {
        const string key = "preparation-organizer-a";
        const string other = "preparation-organizer-b";
        await disk.SaveAsync(other, "B");
        async Task<string> LocalizedCopy(string language)
        {
            await disk.SaveAsync(key, language);
            var source = Assert.Single(root.GetFiles(key + ".json", SearchOption.AllDirectories),
                file => file.Directory!.Name == "neutral");
            var destination = source.Directory!.Parent!.CreateSubdirectory(language);
            var path = Path.Combine(destination.FullName, source.Name);
            File.Move(source.FullName, path);
            return path;
        }
        var es = await LocalizedCopy("es");
        var en = await LocalizedCopy("en");
        var spanish = await File.ReadAllBytesAsync(es);
        var english = await File.ReadAllBytesAsync(en);
        CultureInfo.CurrentUICulture = new("en");
        var correct = await Secure.Default.GetAsync(Secret);
        Assert.NotNull(correct);
        try
        {
            await Secure.Default.SetAsync(Secret, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
            await Assert.ThrowsAnyAsync<IOException>(() => disk.GetLocalizedCopiesAsync<string>(key));
            await Assert.ThrowsAnyAsync<IOException>(() => disk.SaveAsync(key, "replacement"));
        }
        finally { await Secure.Default.SetAsync(Secret, correct); }
        using var cancel = new CancellationTokenSource();
        Secure.Default.BeforeRead = _ => { cancel.Cancel(); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => disk.GetLocalizedCopiesAsync<string>(key, cancel.Token));
        Secure.Default.BeforeRead = null;
        Assert.Equal(english, await File.ReadAllBytesAsync(en));
        var damaged = english[..^1];
        await File.WriteAllBytesAsync(en, damaged);
        await Assert.ThrowsAnyAsync<IOException>(() => disk.GetLocalizedCopiesAsync<string>(key));
        await Assert.ThrowsAnyAsync<IOException>(() => disk.SaveAsync(key, "partial"));
        Assert.Null(await disk.GetAsync<string>(key));
        Assert.Equal("B", (await disk.GetAsync<string>(other))!.Value);
        Assert.Equal(spanish, await File.ReadAllBytesAsync(es));
        Assert.Equal(damaged, await File.ReadAllBytesAsync(en));
        await File.WriteAllBytesAsync(en, english);
        var recovered = await new L.OfflineCacheService().GetLocalizedCopiesAsync<string>(key);
        Assert.Equal(new[] { "en", "es" }, recovered.Select(entry => entry.Value));
    }

    [Fact]
    public async Task Damaged_regenerable_data_is_a_cache_miss_and_can_be_refreshed()
    {
        await disk.SaveAsync("mobile-catalog", 1);
        var file = Assert.Single(root.GetFiles("*.json", SearchOption.AllDirectories));
        await File.WriteAllTextAsync(file.FullName, "{}");
        Assert.Null(await disk.GetAsync<int>("mobile-catalog"));
        Assert.Equal("{}", await File.ReadAllTextAsync(file.FullName));
        await disk.SaveAsync("mobile-catalog", 2);
        Assert.Equal(2, (await disk.GetAsync<int>("mobile-catalog"))!.Value);
    }
}
