namespace TravelCompanion.Mobile.Services;

internal static class ExpenseCsvExport
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private static string DirectoryPath => Path.Combine(FileSystem.CacheDirectory, "expense-export");

    internal static async Task ShareAsync(byte[] content, Func<bool> isCurrent, Func<string, Task> share)
    {
        if (!isCurrent()) return;
        Directory.CreateDirectory(DirectoryPath);
        var path = Path.Combine(DirectoryPath, $"expenses-{Guid.NewGuid():N}.csv");
        var created = false;
        var handedOff = false;
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                await file.WriteAsync(content);
            }
            if (!isCurrent()) return;

            // A receiver may open the URI after the native share UI has returned.
            _ = ExpireAsync(path);
            await share(path);
            handedOff = true;
        }
        finally
        {
            if (created && (!handedOff || !isCurrent())) Delete(path);
        }
    }

    private static async Task ExpireAsync(string path)
    {
        await Task.Delay(Lifetime).ConfigureAwait(false);
        Delete(path);
    }

    internal static Task ClearAsync()
    {
        if (Directory.Exists(DirectoryPath))
            foreach (var path in Directory.EnumerateFiles(DirectoryPath, "expenses-*.csv"))
                Delete(path);
        return Task.CompletedTask;
    }

    private static void Delete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Retry on logout or next cold start if a receiver still has the file open.
        }
    }
}
