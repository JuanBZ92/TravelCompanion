using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TravelCompanion.Mobile.Services;

public sealed class OfflineCacheService
{
    private const string EncryptionKeyStorageKey = "offline_cache_encryption_key_v1";
    private const string EncryptionVersion = "v1";
    public const int CurrentCacheFormatVersion = 2;
    private static readonly byte[] EncryptionContext = Encoding.UTF8.GetBytes("travelcompanion-offline-cache");
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks = new(StringComparer.Ordinal);
    private static readonly SemaphoreSlim EncryptionKeyLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task SaveAsync<T>(string key, T value, CancellationToken cancellationToken = default)
    {
        await SaveAsync(key, value, OfflineCacheMetadata.Unscoped(), cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync<T>(
        string key,
        T value,
        OfflineCacheMetadata metadata,
        CancellationToken cancellationToken = default)
    {
        var normalizedMetadata = metadata with
        {
            Language = string.IsNullOrWhiteSpace(metadata.Language)
                ? System.Globalization.CultureInfo.CurrentUICulture.Name
                : metadata.Language,
            CacheFormatVersion = CurrentCacheFormatVersion
        };
        var entry = new OfflineCacheEntry<T>(
            DateTimeOffset.UtcNow,
            value,
            CurrentCacheFormatVersion,
            normalizedMetadata);
        await SaveEntryEncryptedAsync(key, entry, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OfflineCacheResult<T>?> GetAsync<T>(
        string key,
        TimeSpan? maxAge = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(key);
        try
        {
            var entry = await ReadEntryAsync<T>(path, cancellationToken).ConfigureAwait(false);
            if (IsExpired(entry.SavedAt, maxAge))
            {
                if (!IsPersonal(key)) await DeleteAsync(key).ConfigureAwait(false);
                return null;
            }

            return entry;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (Exception error) when (!IsPersonal(key) && error is IOException or UnauthorizedAccessException)
        {
            // Only a regenerable snapshot can safely be replaced after a failed read.
            return null;
        }
    }

    private static bool IsPersonal(string key) =>
        key.StartsWith("personal-", StringComparison.Ordinal)
        || key.StartsWith("offline-mutation-", StringComparison.Ordinal)
        || key.StartsWith("document-links-", StringComparison.Ordinal)
        || key.StartsWith("preparation-organizer-", StringComparison.Ordinal);

    public Task<OfflineCacheResult<T>?> GetAsync<T>(
        string key,
        CancellationToken cancellationToken) =>
        GetAsync<T>(key, maxAge: null, cancellationToken);

    // Read one encrypted snapshot without changing the app culture or scanning personal files.
    public async Task<OfflineCacheResult<T>?> GetOtherLanguageAsync<T>(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var other = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "en" : "es";
        var path = Path.Combine(CacheRoot, other, SanitizeKey(key) + ".json");
        if (!File.Exists(path)) return null;
        try { return await ReadEntryAsync<T>(path, ct).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    // Read-only recovery for personal data that older versions stored per language.
    // The owning store decides how to merge it and saves the neutral replacement.
    public async Task<IReadOnlyList<OfflineCacheResult<T>>> GetLocalizedCopiesAsync<T>(
        string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var copies = new List<OfflineCacheResult<T>>();
        foreach (var path in LocalizedPaths(key))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                copies.Add(await ReadEntryAsync<T>(path, cancellationToken).ConfigureAwait(false));
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            // Never consolidate an incomplete set of personal copies into the neutral file.
        }
        return copies;
    }

    private static IEnumerable<string> LocalizedPaths(string key)
    {
        var fileName = SanitizeKey(key) + ".json";
        return GetKnownCachePaths().Where(path => Path.GetFileName(path) == fileName
                && Path.GetFileName(Path.GetDirectoryName(path)) != "neutral" && File.Exists(path))
            .Order(StringComparer.Ordinal);
    }

    public Task DeleteAsync(string key)
    {
        return DeletePathAsync(GetPath(key));
    }

    public async Task DeleteByPrefixAndSuffixAsync(string keyPrefix, string keySuffix)
    {
        var safePrefix = SanitizeKey(keyPrefix);
        var safeSuffix = SanitizeKey(keySuffix);
        foreach (var path in GetKnownCachePaths())
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name.StartsWith(safePrefix, StringComparison.Ordinal)
                && name.EndsWith(safeSuffix, StringComparison.Ordinal))
            {
                await DeletePathAsync(path).ConfigureAwait(false);
            }
        }
    }

    public async Task DeleteByPrefixAsync(params string[] keyPrefixes)
    {
        var safePrefixes = keyPrefixes
            .Where(prefix => !string.IsNullOrWhiteSpace(prefix))
            .Select(SanitizeKey)
            .ToList();
        foreach (var path in GetKnownCachePaths())
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (safePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                await DeletePathAsync(path).ConfigureAwait(false);
            }
        }
    }

    public static string FormatSavedAt(DateTimeOffset savedAt)
    {
        var local = savedAt.ToLocalTime();
        return $"Datos guardados el {local:dd/MM HH:mm}.";
    }

    private static string GetPath(string key)
    {
        var safeKey = SanitizeKey(key);

        // User attachments are not translated catalog entries. Changing the UI
        // language must not hide their index or create another copy of a file.
        var locale = key.StartsWith("offline-mutation-", StringComparison.Ordinal)
            || key.StartsWith("product-analytics-queue-", StringComparison.Ordinal)
            || key.StartsWith("personal-planner-", StringComparison.Ordinal)
            || key.StartsWith("personal-journal-", StringComparison.Ordinal)
            || key.StartsWith("personal-expenses-", StringComparison.Ordinal)
            || key.StartsWith("personal-documents-", StringComparison.Ordinal)
            || key.StartsWith("personal-document-file-", StringComparison.Ordinal)
            || key.StartsWith("preparation-organizer-", StringComparison.Ordinal)
            ? "neutral" : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return Path.Combine(key.StartsWith("personal-expenses-", StringComparison.Ordinal) ? ExpensesRoot : key.StartsWith("personal-journal-", StringComparison.Ordinal) ? JournalRoot : CacheRoot,
            locale, $"{safeKey}.json");
    }

    private static string CacheRoot => Path.Combine(FileSystem.AppDataDirectory, "offline-cache-catalog-v2");
    private static string JournalRoot => Path.Combine(FileSystem.AppDataDirectory, "personal-journal");
    private static string ExpensesRoot => Path.Combine(FileSystem.AppDataDirectory, "personal-expenses");

    private static string SanitizeKey(string key)
    {
        return string.Concat(key.Select(character =>
            char.IsLetterOrDigit(character) || character is '-' or '_'
                ? character
                : '_'));
    }

    private static bool IsExpired(DateTimeOffset savedAt, TimeSpan? maxAge) =>
        maxAge.HasValue && DateTimeOffset.UtcNow - savedAt > maxAge.Value;

    private static IReadOnlyList<string> GetKnownCachePaths()
    {
        var paths = WriteLocks.Keys.ToHashSet(StringComparer.Ordinal);
        if (Directory.Exists(CacheRoot))
        {
            paths.UnionWith(Directory.EnumerateFiles(CacheRoot, "*.json", SearchOption.AllDirectories));
        }
        if (Directory.Exists(JournalRoot))
            paths.UnionWith(Directory.EnumerateFiles(JournalRoot, "*.json", SearchOption.AllDirectories));
        if (Directory.Exists(ExpensesRoot))
            paths.UnionWith(Directory.EnumerateFiles(ExpensesRoot, "*.json", SearchOption.AllDirectories));

        return paths.ToList();
    }

    private static async Task DeletePathAsync(string path)
    {
        var writeLock = WriteLocks.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        finally
        {
            writeLock.Release();
        }
    }

    private async Task SaveEntryEncryptedAsync<T>(
        string cacheKey,
        OfflineCacheEntry<T> entry,
        CancellationToken cancellationToken)
    {
        var path = GetPath(cacheKey);
        var writeLock = WriteLocks.GetOrAdd(path, static _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        string? temporaryPath = null;
        byte[] plaintext = [];
        byte[] ciphertext = [];
        byte[] tag = [];

        try
        {
            // Some stores save a new draft without reading first. Authenticate the
            // destination under the write lock, with the same key used to replace it.
            var personal = IsPersonal(cacheKey);
            var replacing = File.Exists(path);
            var key = await LoadKeyAsync(!personal || !replacing, cancellationToken).ConfigureAwait(false);
            if (personal && replacing)
                await ReadEntryAsync<T>(path, cancellationToken, key).ConfigureAwait(false);
            else if (cacheKey.StartsWith("preparation-organizer-", StringComparison.Ordinal))
                foreach (var copy in LocalizedPaths(cacheKey))
                    await ReadEntryAsync<T>(copy, cancellationToken, key).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var nonce = RandomNumberGenerator.GetBytes(12);
            plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions);
            ciphertext = new byte[plaintext.Length];
            tag = new byte[16];
            using var aes = new AesGcm(key, tag.Length);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, EncryptionContext);

            var envelope = new OfflineCacheEnvelope(
                EncryptionVersion,
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(tag),
                Convert.ToBase64String(ciphertext));

            var json = JsonSerializer.Serialize(envelope, JsonOptions);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, path, overwrite: !personal || replacing);
            temporaryPath = null;
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
            CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(ciphertext);
            CryptographicOperations.ZeroMemory(tag);
            writeLock.Release();
        }
    }

    private static async Task<OfflineCacheResult<T>> ReadEntryAsync<T>(
        string path, CancellationToken ct, byte[]? key = null)
    {
        var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
#if ANDROID || IOS
        MobileOperationMeasurement.Read(Encoding.UTF8.GetByteCount(json));
#endif
        byte[]? plaintext = null;
        try
        {
            // A damaged encrypted envelope must never be deserialized as a plaintext entry.
            var envelope = JsonSerializer.Deserialize<OfflineCacheEnvelope>(json, JsonOptions);
            if (envelope?.Version != EncryptionVersion) throw new JsonException();
            var nonce = Convert.FromBase64String(envelope.Nonce);
            var tag = Convert.FromBase64String(envelope.Tag);
            var ciphertext = Convert.FromBase64String(envelope.Ciphertext);
            if (nonce.Length != 12 || tag.Length != 16) throw new JsonException();
            key ??= await LoadKeyAsync(false, ct).ConfigureAwait(false);
            plaintext = new byte[ciphertext.Length];
            using var aes = new AesGcm(key, tag.Length);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, EncryptionContext);

            var entry = JsonSerializer.Deserialize<OfflineCacheEntry<T>>(plaintext, JsonOptions);
            if (entry is null || entry.Value is null || entry.SavedAt == default
                || entry.FormatVersion is not (1 or CurrentCacheFormatVersion)) throw new JsonException();
            ct.ThrowIfCancellationRequested();
            return new(entry.Value, entry.SavedAt, entry.Metadata);
        }
        catch (Exception error) when (error is JsonException or CryptographicException or FormatException or ArgumentException)
        {
            throw new IOException("The stored file could not be authenticated or decoded.", error);
        }
        finally
        {
            if (plaintext is not null) CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    // A native key write cannot be interrupted. Keep its exclusive lock until it
    // settles, but release the cancelled caller's file lock without writing a file.
    private static Task<byte[]> LoadKeyAsync(bool allowCreation, CancellationToken ct) =>
        LoadEncryptionKeyAsync(allowCreation, ct).WaitAsync(ct);

    private static async Task<byte[]> LoadEncryptionKeyAsync(bool allowCreation, CancellationToken ct)
    {
        await EncryptionKeyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var encoded = await SecureStorage.Default.GetAsync(EncryptionKeyStorageKey).WaitAsync(ct).ConfigureAwait(false);
            if (encoded is not null)
            {
                var key = Convert.FromBase64String(encoded);
                if (key.Length == 32) return key;
                throw new CryptographicException();
            }

            // Even a catalog refresh must not replace a temporarily inaccessible personal key.
            if (!allowCreation || GetKnownCachePaths().Any(path =>
                IsPersonal(Path.GetFileNameWithoutExtension(path)) && File.Exists(path)))
                throw new CryptographicException();

            ct.ThrowIfCancellationRequested();
            var newKey = RandomNumberGenerator.GetBytes(32);
            await SecureStorage.Default.SetAsync(EncryptionKeyStorageKey, Convert.ToBase64String(newKey)).ConfigureAwait(false);
            return newKey;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            throw new OfflineCacheKeyUnavailableException(error);
        }
        finally { EncryptionKeyLock.Release(); }
    }

    private sealed record OfflineCacheEntry<T>(
        DateTimeOffset SavedAt,
        T Value,
        int FormatVersion = CurrentCacheFormatVersion,
        OfflineCacheMetadata? Metadata = null);
    private sealed record OfflineCacheEnvelope(string Version, string Nonce, string Tag, string Ciphertext);
}

public sealed class OfflineCacheKeyUnavailableException(Exception inner)
    : IOException("The encrypted cache key is unavailable.", inner);

public sealed record OfflineCacheResult<T>(
    T Value,
    DateTimeOffset SavedAt,
    OfflineCacheMetadata? Metadata = null);

public sealed record OfflineCacheMetadata(
    Guid? UserId,
    Guid? TripId,
    Guid? DestinationId,
    string? DestinationSlug,
    string Language,
    string DataScope,
    string DataVersion,
    int CacheFormatVersion = OfflineCacheService.CurrentCacheFormatVersion)
{
    public static OfflineCacheMetadata Unscoped() => new(
        null,
        null,
        null,
        null,
        System.Globalization.CultureInfo.CurrentUICulture.Name,
        "local",
        $"local-{DateTimeOffset.UtcNow.UtcTicks}");
}
