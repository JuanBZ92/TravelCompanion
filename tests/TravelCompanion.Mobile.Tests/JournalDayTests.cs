using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class JournalDayTests : IDisposable
{
    private readonly AuthSessionService _sessions = new();
    private readonly MobileBootstrapStore _bootstrap = new();
    private readonly OfflineCacheService _disk = new();
    private readonly JournalStore _store;
    private readonly JournalViewModel _vm;
    private readonly AuthSessionDto _account = new(Guid.NewGuid(), "journal@example.invalid", "Test", false, "local",
        Guid.NewGuid(), AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.FreePreview);
    private readonly DateOnly _date = new(2026, 12, 12);
    private readonly Shell _original = Shell.Current;
    private readonly NetworkAccess _network = Connectivity.Current.NetworkAccess;

    public JournalDayTests()
    {
        Shell.Current = new();
        _sessions.Clear();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        _store = new(_disk, _sessions, new());
        _vm = new(_bootstrap, _sessions, _store);
        var reservation = MobileSyncFixture.Item("Dinner", 19) with { City = "Kyoto", Date = _date };
        _bootstrap.Value = new(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "Japan", "japan", "JP", "", ""),
            new(_account.UserId, "", "", [], [], [], []), [], [],
            new(_account.TripId!.Value, "Test", "Japan", _date.AddDays(-1), _date.AddDays(1), [reservation]));
    }

    public void Dispose()
    {
        _vm.ResetForNewSession();
        _sessions.Clear();
        Shell.Current = _original;
        Connectivity.Current.NetworkAccess = _network;
    }

    [Fact]
    public async Task Opening_the_expense_tab_with_a_date_reads_only_trip_dates_and_keeps_selection_in_both_directions()
    {
        await _sessions.SaveAsync(_account);
        var target = JournalOpenRequest.From(new Dictionary<string, object> { ["ShowExpenses"] = true, ["InitialDate"] = _date });
        Assert.Equal(new JournalOpenRequest(true, _date), target);
        Assert.Null(JournalOpenRequest.From(new Dictionary<string, object> { ["InitialDate"] = "2026-12-12" }));
        var reads = _disk.Reads;
        _vm.SelectSection(target!.Value.Expenses, target.Value.Date);
        await _vm.LoadExpenseDatesAsync(default);
        _vm.SetExpenseDates([_date, _date.AddDays(5)]);
        await _vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(reads, _disk.Reads);
        Assert.True(_vm.ShowingExpenses);
        Assert.False(_vm.CanAddMemory);
        Assert.Equal([_date.AddDays(-1), _date, _date.AddDays(1), _date.AddDays(5)], _vm.Dates);
        _vm.SelectSection(false);
        await _vm.LoadAsync();
        var day = Assert.Single(_vm.Days);
        Assert.Equal(_date, day.Date);
        Assert.Equal(2, day.Number);
        Assert.Equal("Kyoto", day.City);
        _vm.SelectDate(_date.AddDays(5));
        Assert.Null(Assert.Single(_vm.Days).Number);
        var fromPass = JournalOpenRequest.From(new Dictionary<string, object> { ["ShowExpenses"] = true });
        _vm.SelectSection(fromPass!.Value.Expenses, fromPass.Value.Date);
        Assert.Equal(_date.AddDays(5), _vm.SelectedDate);
        _vm.SelectDate(_date.AddDays(20));
        Assert.Equal(_date.AddDays(5), _vm.SelectedDate);
        _vm.SelectDate(null);
        _vm.SelectSection(false);
        await _vm.LoadAsync();
        Assert.Null(_vm.SelectedDate);
        Assert.Equal(3, _vm.Days.Count);
    }

    [Fact]
    public async Task Language_switch_on_the_expense_tab_relabels_reused_diary_rows_without_losing_filter_or_photos()
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture("es");
            await _sessions.SaveAsync(_account);
            var scope = _store.Scope();
            var draft = await _store.AddDraftPhotosAsync(scope, JournalMemory.NewFree(scope.TripId, _date),
                "Mi cena · 夜", [new()]);
            await _store.SaveAsync(scope, draft, "Mi cena · 夜");
            _vm.SelectSection(false, _date);
            await _vm.LoadAsync();
            var day = Assert.Single(_vm.Days);
            var entry = Assert.Single(day.Entries);
            var photo = Assert.Single(day.Photos);
            var image = photo.Source;
            var spanishDate = _vm.SelectedDayTitle;
            Assert.StartsWith("Sábado 12", day.Title);
            Assert.Equal("1 foto", day.PhotoCount);
            _vm.SelectSection(true);
            var reads = _disk.Reads;
            var notifications = new List<string?>();
            _vm.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
            day.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
            entry.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
            photo.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

            // The account chooser runs in a different async context than an existing tab.
            await Task.Run(() => resources.SetCulture("en-US"));
            _vm.SelectSection(true);
            Assert.True(_vm.ShowingExpenses);
            Assert.Equal(_date, _vm.SelectedDate);
            Assert.Contains("Dec", _vm.SelectedDayTitle);
            Assert.Contains(nameof(_vm.SelectedDayTitle), notifications);
            Assert.Contains(nameof(day.Subtitle), notifications);
            Assert.Contains(nameof(entry.Status), notifications);
            Assert.Contains(nameof(photo.Description), notifications);
            Assert.Equal(reads, _disk.Reads);
            _vm.SelectSection(false);
            await _vm.LoadAsync();
            Assert.Same(day, Assert.Single(_vm.Days));
            Assert.Same(entry, Assert.Single(day.Entries));
            Assert.Same(image, day.Cover!.Source);
            Assert.Equal("Saturday 12, Kyoto", day.Title);
            Assert.StartsWith("Day 2", day.Subtitle);
            Assert.Equal("1 photo", day.PhotoCount);
            Assert.Equal("Open photo 1 of 1", photo.Description);
            Assert.Contains("December", day.AddDescription);
            Assert.Equal(resources["JournalLocalOnly"], entry.Status);
            Assert.Equal("Mi cena · 夜", entry.Notes);

            resources.SetCulture("es");
            _vm.RefreshLabels();
            Assert.Equal(spanishDate, _vm.SelectedDayTitle);
            Assert.Equal("1 foto", day.PhotoCount);
            Assert.Equal("Mi cena · 夜", entry.Notes);
            Assert.True(_store.IsCurrent(scope));
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Daily_montage_keeps_the_chosen_cover_and_original_viewer_indices_and_the_reservation_note()
    {
        await _sessions.SaveAsync(_account);
        var scope = _store.Scope();
        var activity = Assert.Single(_bootstrap.Value!.Schedule!.Items);
        var note = new JournalMemory(new(activity.Id, scope.TripId, activity.Title, activity.City, activity.Date,
            "", 0, DateTimeOffset.UtcNow));
        await _store.SaveAsync(scope, note, "Dinner note");
        var draft = await _store.AddDraftPhotosAsync(scope, JournalMemory.NewFree(scope.TripId, _date),
            "Photos", [new(), new(), new(), new()]);
        var cover = draft.Images[2].Id;
        await _store.SaveAsync(scope, draft with { CoverId = cover }, "Photos");
        await _vm.LoadAsync();
        Assert.Null(_vm.SelectedDate);
        Assert.Equal(3, _vm.Days.Count);
        var day = _vm.Days[1];
        Assert.True(day.HasThird);
        Assert.Equal(cover, day.Cover!.PhotoId);
        Assert.Equal([2, 0, 1], day.Photos.Select(p => p.Index));
        Assert.NotNull(day.Cover.Source.OpenStream);
        var linked = Assert.Single(day.Entries, x => x.HasActivity);
        Assert.Equal(activity.Date, linked.Memory.Date);
        Assert.Equal("Dinner note", linked.Notes);
        Assert.True(linked.LocalOnly);
        await _vm.OpenPhotoCommand.ExecuteAsync(day.Cover);
        var modal = Assert.IsType<JournalPhotoPage>(Assert.Single(Shell.Current.Navigation.Modals));
        Assert.Equal(2, modal.index);
        Assert.Equal(scope, modal.scope);
        await Shell.Current.Navigation.PopModalAsync();
        await _vm.LoadAsync();
        Assert.Same(day, _vm.Days[1]);
        await _vm.OpenEntryCommand.ExecuteAsync(linked);
        Assert.Equal(activity, Assert.IsType<JournalReadingPage>(Assert.Single(Shell.Current.Navigation.Modals)).item);
    }

    [Fact]
    public async Task Add_note_and_photo_target_the_chosen_day_and_stale_day_actions_are_ignored()
    {
        await _sessions.SaveAsync(_account);
        await _vm.LoadAsync();
        var row = _vm.Days[1];
        await _vm.AddMemoryCommand.ExecuteAsync(row);
        var editor = Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals));
        Assert.Equal(row.Date, editor.memory.Date);
        Assert.False(editor.startWithPhotos);
        await Shell.Current.Navigation.PopModalAsync();
        _vm.SelectDate(_date.AddDays(-1));
        await _vm.AddMemoryCommand.ExecuteAsync(row);
        Assert.Empty(Shell.Current.Navigation.Modals);
        await _vm.AddPhotoCommand.ExecuteAsync(null);
        editor = Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals));
        Assert.Equal(_date.AddDays(-1), editor.memory.Date);
        Assert.True(editor.startWithPhotos);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelled_or_denied_photo_read_preserves_the_local_draft_without_a_phantom_entry(bool denied)
    {
        await _sessions.SaveAsync(_account);
        var scope = _store.Scope();
        var memory = JournalMemory.NewFree(scope.TripId, _date);
        await _store.SaveDraftAsync(scope, memory, "Still here");
        Exception error = denied ? new UnauthorizedAccessException() : new OperationCanceledException();
        await Assert.ThrowsAsync(error.GetType(), () => _store.AddDraftPhotosAsync(scope, memory, "Still here",
            [new FileResult { Read = () => throw error }]));
        await _vm.LoadAsync();
        Assert.Empty(_vm.Entries);
        Assert.Equal("Still here", Assert.Single(_vm.Drafts).Text);
        await _vm.ContinueDraftCommand.ExecuteAsync(null);
        var reopened = Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals));
        Assert.Equal(memory.Id, reopened.memory.Id);
        Assert.Empty(reopened.memory.Images);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Switching_account_or_trip_invalidates_visible_dates_and_ignores_a_late_cache_read(bool account)
    {
        await _sessions.SaveAsync(_account);
        var scope = _store.Scope();
        await _store.SaveAsync(scope, JournalMemory.NewFree(scope.TripId, _date), "Private");
        await _vm.LoadAsync();
        _vm.SelectDate(_date);
        var entry = Assert.Single(Assert.Single(_vm.Days).Entries);
        var read = new TaskCompletionSource<OfflineCacheResult<MobileBootstrapDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _bootstrap.ReadCached = _ => read.Task;
        _vm.SelectSection(true);
        var first = _vm.LoadExpenseDatesAsync(default);
        await _sessions.SaveAsync(account ? _account with { UserId = Guid.NewGuid() } : _account with { TripId = Guid.NewGuid() });
        _vm.SelectSection(false);
        read.SetResult(new(_bootstrap.Value!, DateTimeOffset.UtcNow));
        await first;
        await _vm.OpenEntryCommand.ExecuteAsync(entry);
        Assert.Empty(Shell.Current.Navigation.Modals);
        Assert.Empty(_vm.Entries);
        Assert.Empty(_vm.Days);
        Assert.Empty(_vm.Dates);
        Assert.Null(_vm.SelectedDate);
    }
}
