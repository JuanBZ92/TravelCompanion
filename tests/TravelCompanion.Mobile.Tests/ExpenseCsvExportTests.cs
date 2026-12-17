using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.Tests;

public sealed class ExpenseCsvExportTests
{
    [Fact]
    public async Task Delayed_reader_never_sees_the_next_export_and_logout_removes_both()
    {
        var paths = new List<string>();
        Task Capture(string path) { paths.Add(path); return Task.CompletedTask; }
        try
        {
            await ExpenseCsvExport.ShareAsync([1], () => true, Capture);
            await ExpenseCsvExport.ShareAsync([2], () => true, Capture);
            Assert.Equal(2, paths.Distinct().Count());
            Assert.Equal(new byte[] { 1 }, await File.ReadAllBytesAsync(paths[0]));
            Assert.Equal(new byte[] { 2 }, await File.ReadAllBytesAsync(paths[1]));
            await ExpenseCsvExport.ClearAsync();
            await ExpenseCsvExport.ShareAsync([3], () => true, Capture);
            Assert.False(File.Exists(paths[0]));
            Assert.False(File.Exists(paths[1]));
            Assert.Equal(new byte[] { 3 }, await File.ReadAllBytesAsync(paths[2]));
        }
        finally { await ExpenseCsvExport.ClearAsync(); }
        Assert.All(paths, path => Assert.False(File.Exists(path)));
    }

    [Fact]
    public async Task Context_change_before_handoff_and_cancellation_leave_no_export()
    {
        var checks = 0;
        var shared = false;
        await ExpenseCsvExport.ShareAsync([1], () => ++checks == 1, _ =>
        {
            shared = true;
            return Task.CompletedTask;
        });
        Assert.False(shared);
        string? canceled = null;
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            ExpenseCsvExport.ShareAsync([2], () => true, path =>
            {
                canceled = path;
                throw new OperationCanceledException();
            }));
        Assert.NotNull(canceled);
        Assert.False(File.Exists(canceled));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(canceled)!, "expenses-*.csv"));
    }
}
