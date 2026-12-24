using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class JournalThumbnail(JournalMemory memory, int index) : ObservableObject
{
    public JournalMemory Memory { get; } = memory;
    public int Index { get; } = index;
    public Guid PhotoId => Memory.Images[Index].Id;
    [ObservableProperty] private ImageSource source = ImageSource.FromFile("journal_photo.svg");
    public string Description => JournalText.Format("JournalPhotoNumber", Index + 1, Memory.Images.Length);
    internal void RefreshLabels() => OnPropertyChanged(nameof(Description));
}
public sealed class JournalRow(JournalMemory memory, IReadOnlyList<JournalThumbnail> photos, bool hasActivity,
    bool localOnly = false) : ObservableObject
{
    public JournalMemory Memory { get; } = memory;
    public IReadOnlyList<JournalThumbnail> Photos { get; } = photos;
    public bool HasActivity { get; } = hasActivity;
    public bool LocalOnly { get; } = localOnly;
    public string Title => JournalText.DisplayTitle(Memory);
    public string Day => Memory.Date.ToString("dd", JournalText.Culture);
    public string Month => Memory.Date.ToString("MMM", JournalText.Culture).ToUpper(JournalText.Culture);
    public string Year => Memory.Date.ToString("yyyy", JournalText.Culture);
    public string Notes => Memory.Text;
    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);
    public string Place => Memory.City;
    public bool HasPlace => !string.IsNullOrWhiteSpace(Memory.Title)
        && !string.IsNullOrWhiteSpace(Place)
        && !string.Equals(Memory.Title.Trim(), Place.Trim(), StringComparison.CurrentCultureIgnoreCase);
    public string Status => LocalOnly ? JournalText.SynchronizationStatus(Memory, JournalSynchronizationState.LocalOnly) : Memory.Status;
    public bool HasStatus => Status.Length > 0;
    public bool HasPhotos => Photos.Count > 0;
    public bool HasNoPhotos => !HasPhotos;
    public JournalThumbnail? Cover => Photos.FirstOrDefault();
    public JournalThumbnail? SecondPhoto => Photos.ElementAtOrDefault(1);
    public JournalThumbnail? ThirdPhoto => Photos.ElementAtOrDefault(2);
    public bool HasSecondPhoto => SecondPhoto is not null;
    public bool HasThirdPhoto => ThirdPhoto is not null;
    public string PhotoCount => JournalText.Photos(Memory.Images.Length);
    public string OpenPhotosDescription => $"{JournalText.Get("JournalOpenPhotos")} · {PhotoCount} · {Title}";
    public string OpenDescription => JournalText.Format("JournalRead", Title);

    internal void RefreshLabels()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Month));
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(PhotoCount));
        OnPropertyChanged(nameof(OpenPhotosDescription));
        OnPropertyChanged(nameof(OpenDescription));
        foreach (var photo in Photos) photo.RefreshLabels();
    }
}
public sealed partial class JournalViewModel(MobileBootstrapStore bootstrapStore, AuthSessionService sessions,
    JournalStore store) : ViewModelBase, ISessionStateResettable
{
    private JournalScope? renderedScope;
    private int renderVersion;
    private bool opening;
    private int firstVisible = -1;
    private int lastVisible = -1;
    private CancellationTokenSource? thumbnailCancellation;
    private readonly JournalThumbnailCache<ImageSource> thumbnailCache = new();
    private TripScheduleDto? schedule;
    private IReadOnlyList<DateOnly> expenseDates = [];
    private JournalScope? activeScope;
    private string language = JournalText.Culture.Name;
    public ObservableCollection<JournalRow> Entries { get; } = [];
    public ObservableCollection<JournalDay> Days { get; } = [];
    public IReadOnlyList<DateOnly> Dates { get; private set; } = [];
    public DateOnly? SelectedDate { get; private set; }
    public bool ShowingExpenses { get; private set; }
    public bool ShowingNotes => !ShowingExpenses;
    public bool HasDates => HasTrip && Dates.Count != 0;
    public string SelectedDayTitle => SelectedDate?.ToString("ddd d MMM yyyy", JournalText.Culture) ?? JournalText.Get("RevDiaryAllDays");
    public bool CanShowCamera => HasTrip && ShowingNotes;
    public string TripTitle { get; private set; } = "";
    public bool JournalEnabled => TripExtras.For(sessions).Journal;
    public string Heading => JournalText.Get(JournalEnabled ? "RevJournal" : "RevExpenses");
    public string WriteAction => JournalText.Get("JournalWrite");
    public string MenuAction => JournalText.Get("JournalOptions");
    public string DraftAction => JournalText.Format("JournalContinueDraft", Drafts.Count);
    public bool HasDrafts => Drafts.Count > 0;
    public string EmptyTitle => JournalText.Get("JournalEmptyTitle");
    public string ChooseTripAction => JournalText.Get("JournalChooseTrip");
    public string Summary => Entries.Count == 0 ? JournalText.Get("JournalInvitation")
        : $"{JournalText.Memories(Entries.Count)} · {JournalText.Photos(Entries.Sum(x => x.Memory.Images.Length))}";
    public bool CanExport => TripExtras.JournalExport(sessions, DeviceInfo.Platform == DevicePlatform.Android,
        renderedScope is { } current && store.IsCurrent(current) && Entries.Count > 0);
    public bool HasMenu => ShowingNotes && HasTrip && (Activities.Count > 0 || CanExport);

    public void RefreshActions()
    {
        OnPropertyChanged(nameof(JournalEnabled));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(CanExport));
        OnPropertyChanged(nameof(HasMenu));
    }
    public bool HasTrip => sessions.HasSession && sessions.CurrentTripId.HasValue && !sessions.MustChangePassword;
    public bool CanAddMemory => CanShowCamera && activeScope is { } scope && store.IsCurrent(scope);
    public bool NeedsTrip => !HasTrip;
    public string EmptyMessage => JournalText.Get(HasTrip ? "JournalPrompt" : "JournalNeedsTrip");
    public IReadOnlyList<ScheduleItemDto> Activities { get; private set; } = [];
    public IReadOnlyList<JournalMemory> Memories { get; private set; } = [];
    public IReadOnlyList<JournalDraft> Drafts { get; private set; } = [];
    internal bool SectionIsCurrent => HasTrip ? activeScope is { } scope && store.IsCurrent(scope) : !activeScope.HasValue;

    internal void SelectSection(bool expenses, DateOnly? date = null)
    {
        if (!SectionIsCurrent)
        {
            // Re-authentication for the same trip can change the version and
            // capabilities. Only retain the date, never the previous content.
            if (activeScope is { } old && old.UserId == sessions.CurrentUserId && old.TripId == sessions.CurrentTripId)
                date ??= SelectedDate;
            ResetForNewSession();
        }
        activeScope = HasTrip ? store.Scope() : null;
        ShowingExpenses = expenses;
        if (date.HasValue && HasTrip) SelectedDate = date;
        OnPropertyChanged(nameof(ShowingExpenses));
        OnPropertyChanged(nameof(ShowingNotes));
        if (expenses) CancelLoading();
        NotifyContentChanged();
    }

    // The expense tab needs the trip dates, but must not start journal sync or photo reads.
    internal async Task LoadExpenseDatesAsync(CancellationToken ct)
    {
        if (!ShowingExpenses || activeScope is not { } scope || !store.IsCurrent(scope)) return;
        var cached = await bootstrapStore.GetCachedTripAsync(ct);
        if (ct.IsCancellationRequested || !ShowingExpenses || !store.IsCurrent(scope)) return;
        if (cached?.Schedule is { } current && current.TripId == scope.TripId) schedule = current;
        RefreshDates();
    }

    internal void SetExpenseDates(IReadOnlyList<DateOnly> dates)
    {
        if (!SectionIsCurrent) return;
        expenseDates = dates;
        RefreshDates();
    }

    internal void SelectDate(DateOnly? date)
    {
        if (date == SelectedDate || !SectionIsCurrent || date.HasValue && !Dates.Contains(date.Value)) return;
        SelectedDate = date;
        firstVisible = -1;
        if (ShowingNotes) RebuildDays();
        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(SelectedDayTitle));
    }

    private void RefreshDates()
    {
        var personal = Entries.Select(e => e.Memory.Date).Concat(Drafts.Select(d => d.Memory.Date)).Concat(expenseDates);
        if (SelectedDate is { } selected) personal = personal.Append(selected);
        Dates = JournalDay.Range(schedule, personal);
        OnPropertyChanged(nameof(Dates));
        OnPropertyChanged(nameof(HasDates));
        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(SelectedDayTitle));
    }

    public Task LoadAsync()
    {
        if (!SectionIsCurrent || activeScope is null) SelectSection(false);
        return LoadJournalAsync();
    }
    [RelayCommand] private Task RefreshAsync() => LoadJournalAsync(waitForSync: true);
    private async Task LoadJournalAsync(bool waitForSync = false)
    {
        if (ShowingExpenses) return;
        JournalScope? localScope = null;
        var cancellationToken = CancellationToken.None;
        var needsSchedule = false;
        await base.LoadAsync(async ct =>
        {
#if ANDROID || IOS
            using var measurement = MobileOperationMeasurement.Start("journal_local_open_measured");
#endif
            if (!HasTrip) { Clear(); return; }
            var scope = store.Scope();
            var cached = await bootstrapStore.GetCachedAsync(cancellationToken: ct);
            if (!store.IsCurrent(scope) || ct.IsCancellationRequested || ShowingExpenses) return;
            schedule = cached?.Value.Schedule is { } trip && trip.TripId == scope.TripId ? trip : null;
            Activities = schedule?.Items ?? [];
            TripTitle = schedule?.DestinationName ?? JournalText.Get("JournalMyTrip");
            var version = Interlocked.Increment(ref renderVersion);
            await ApplyAsync(scope, await store.LoadAsync(scope, Activities, false, ct), ct, version);
            localScope = scope;
            cancellationToken = ct;
            needsSchedule = schedule is null;
        });
        if (localScope is not { } loadedScope || cancellationToken.IsCancellationRequested
            || Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
        var refresh = SyncRemoteAsync(loadedScope, needsSchedule, waitForSync, cancellationToken);
        if (waitForSync) await refresh;
    }
    private async Task SyncRemoteAsync(JournalScope scope, bool needsSchedule, bool userRequested, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            if (needsSchedule)
            {
                var token = await sessions.GetTokenAsync();
                if (!store.IsCurrent(scope) || ct.IsCancellationRequested) return;
                if (!string.IsNullOrEmpty(token))
                {
                    var fresh = (await bootstrapStore.RefreshAsync(token, cancellationToken: timeout.Token))?.Schedule;
                    if (!store.IsCurrent(scope) || ct.IsCancellationRequested) return;
                    if (fresh?.TripId == scope.TripId) { schedule = fresh; Activities = fresh.Items; TripTitle = fresh.DestinationName; }
                }
            }
            // The store applies its own HTTP deadline. Keep its local writes and
            // rendering on the page token so a slow response cannot cancel them.
            var syncFailed = false;
            var version = Interlocked.Increment(ref renderVersion);
            var memories = await store.LoadAsync(scope, Activities, true, ct, () => syncFailed = true);
            await ApplyAsync(scope, memories, ct, version);
            if (store.IsCurrent(scope)) ErrorMessage = userRequested && syncFailed
                ? JournalText.Get("JournalSyncUnavailable") : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception) { if (userRequested && store.IsCurrent(scope)) ErrorMessage = JournalText.Get("JournalSyncUnavailable"); }
    }
    public async Task RefreshLocalSynchronizationAsync(JournalScope scope, CancellationToken ct)
    {
        if (ShowingExpenses || renderedScope != scope || !store.IsCurrent(scope)) return;
        var version = Interlocked.Increment(ref renderVersion);
        var memories = await store.LoadAsync(scope, [], false, ct);
        ct.ThrowIfCancellationRequested();
        if (renderedScope != scope || !store.IsCurrent(scope)) return;
        await ApplyAsync(scope, memories, ct, version);
    }
    private async Task ApplyAsync(JournalScope scope, IReadOnlyList<JournalMemory> memories, CancellationToken ct,
        int version)
    {
        var drafts = await store.DraftsAsync(scope, ct);
        ct.ThrowIfCancellationRequested();
        if (!store.IsCurrent(scope) || version != Volatile.Read(ref renderVersion)) return;
        var rows = new List<JournalRow>();
        var activityIds = Activities.Select(x => x.Id).ToHashSet();
        var sameScope = renderedScope == scope;
        var oldRows = sameScope ? Entries.ToDictionary(x => x.Memory.Key) : new Dictionary<string, JournalRow>();
        foreach (var memory in memories.Where(x => !x.IsDraft && !x.Deleted && x.HasContent))
        {
            var hasActivity = !memory.IsFree && activityIds.Contains(memory.Id);
            if (oldRows.TryGetValue(memory.Key, out var previous) && previous.HasActivity == hasActivity
                && JournalEntries.SameContent(previous.Memory, memory))
            {
                rows.Add(previous);
                continue;
            }
            var photos = new List<JournalThumbnail>();
            var indices = JournalEntries.PhotoPreviewIndices(memory);
            foreach (var i in indices)
            {
                ct.ThrowIfCancellationRequested();
                var photo = new JournalThumbnail(memory, i);
                photos.Add(photo);
            }
            rows.Add(new(memory, photos, hasActivity, sessions.IsFreeMapPreview));
        }
        ct.ThrowIfCancellationRequested();
        if (!store.IsCurrent(scope)) return;
        if (!sameScope)
        {
            StopThumbnails(); thumbnailCache.Clear(); Entries.Clear();
            firstVisible = -1; lastVisible = -1;
        }
        renderedScope = scope;
        Memories = memories; Drafts = drafts;
        JournalEntries.ReconcileRows(Entries, rows, x => x.Memory.Key);
        RebuildDays();
        NotifyContentChanged();
    }

    private void RebuildDays()
    {
        var days = JournalDay.Build(schedule, Entries, SelectedDate, Days);
        JournalEntries.ReconcileRows(Days, days, day => day.Date.DayNumber.ToString());
        if (firstVisible < 0 || firstVisible >= Days.Count) { firstVisible = 0; lastVisible = 4; }
        LoadVisibleThumbnails();
    }

    public void SetVisibleRange(int first, int last)
    {
        if (first < 0 || last < first || (first == firstVisible && last == lastVisible)) return;
        firstVisible = first; lastVisible = last;
        LoadVisibleThumbnails();
    }

    public new void CancelLoading()
    {
        base.CancelLoading();
        Interlocked.Increment(ref renderVersion);
        StopThumbnails();
        if (IsBusy) ResetLoadState();
    }

    private void StopThumbnails()
    {
        thumbnailCancellation?.Cancel(); thumbnailCancellation?.Dispose(); thumbnailCancellation = null;
    }

    private void LoadVisibleThumbnails()
    {
        StopThumbnails();
        if (ShowingExpenses || renderedScope is not { } scope || !store.IsCurrent(scope)) return;
        var thumbnails = JournalEntries.VisibleRows(Days.Count, firstVisible, lastVisible)
            .SelectMany(i => Days[i].Photos).ToArray();
        thumbnailCancellation = new CancellationTokenSource();
        _ = LoadThumbnailsAsync(scope, thumbnails, thumbnailCancellation.Token);
    }

    private async Task LoadThumbnailsAsync(JournalScope scope, IReadOnlyList<JournalThumbnail> thumbnails, CancellationToken ct)
    {
        try
        {
            var visible = thumbnails.Select(x => x.PhotoId).ToHashSet();
            foreach (var thumbnail in thumbnails)
            {
                ct.ThrowIfCancellationRequested();
                if (!store.IsCurrent(scope) || renderedScope != scope) return;
                if (thumbnailCache.TryGet(thumbnail.PhotoId, out var cached)) { thumbnail.Source = cached!; continue; }
                try
                {
                    var bytes = await store.PhotoAsync(scope, thumbnail.PhotoId, true, ct);
                    ct.ThrowIfCancellationRequested();
                    if (bytes is not { Length: > 0 } || !store.IsCurrent(scope) || renderedScope != scope) continue;
                    var source = ImageSource.FromStream(() => new MemoryStream(bytes));
                    thumbnailCache.Add(thumbnail.PhotoId, source); thumbnail.Source = source;
                    TrimThumbnails(visible);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { /* A missing/damaged photo must not stop later thumbnails. */ }
            }
            TrimThumbnails(visible);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { /* Missing or damaged local photos leave the placeholder visible. */ }
    }
    private void TrimThumbnails(IReadOnlySet<Guid> visible)
    {
        var evicted = thumbnailCache.Trim(visible).ToHashSet();
        if (evicted.Count == 0) return;
        foreach (var thumbnail in Entries.SelectMany(x => x.Photos).Where(x => evicted.Contains(x.PhotoId)))
            thumbnail.Source = ImageSource.FromFile("journal_photo.svg");
    }
    private void NotifyContentChanged()
    {
        // Reconciliation reuses day, note and photo objects even when the language changed on another tab.
        if (language != JournalText.Culture.Name)
        {
            language = JournalText.Culture.Name;
            if (schedule is null && TripTitle.Length != 0) TripTitle = JournalText.Get("JournalMyTrip");
            foreach (var day in Days) day.RefreshLabels();
        }
        RefreshDates();
        foreach (var name in new[] { nameof(TripTitle), nameof(Summary), nameof(CanExport), nameof(HasMenu), nameof(HasTrip), nameof(NeedsTrip),
            nameof(CanShowCamera), nameof(CanAddMemory), nameof(EmptyMessage), nameof(DraftAction), nameof(HasDrafts), nameof(JournalEnabled), nameof(Heading), nameof(WriteAction),
            nameof(MenuAction), nameof(EmptyTitle), nameof(ChooseTripAction) }) OnPropertyChanged(name);
        AddMemoryCommand.NotifyCanExecuteChanged();
        AddPhotoCommand.NotifyCanExecuteChanged();
    }
    internal void RefreshLabels()
    {
        if (SectionIsCurrent) NotifyContentChanged();
    }
    [RelayCommand] private Task OpenAccountAsync() => sessions.IsFreeMapPreview
        ? BuilderSetupNavigation.OpenAsync() : Shell.Current.GoToAsync("//main/account");
    [RelayCommand] private async Task OpenPhotoAsync(JournalThumbnail? photo)
    {
        if (opening || ShowingExpenses || photo is null || renderedScope is not { } scope || !store.IsCurrent(scope)
            || !Days.Any(day => day.Photos.Any(thumbnail => ReferenceEquals(thumbnail, photo)))) return;
        opening = true;
        try
        {
            CancelLoading();
            await Shell.Current.Navigation.PushModalAsync(new JournalPhotoPage(scope, photo.Memory, photo.Index));
        }
        finally { opening = false; }
    }
    [RelayCommand] private async Task OpenEntryAsync(JournalRow? row)
    {
        if (opening || ShowingExpenses || row is null || renderedScope is not { } scope || !store.IsCurrent(scope)
            || !Days.Any(day => day.Entries.Any(entry => ReferenceEquals(entry, row)))) return;
        opening = true;
        try
        {
            CancelLoading();
            await Shell.Current.Navigation.PushModalAsync(new JournalReadingPage(scope, row.Memory,
                row.Memory.IsFree ? null : Activities.FirstOrDefault(x => x.Id == row.Memory.Id)));
        }
        finally { opening = false; }
    }
    [RelayCommand(CanExecute = nameof(CanAddMemory))] private Task AddMemoryAsync(JournalDay? day) =>
        OpenNewAsync(day, withPhotos: false);
    [RelayCommand(CanExecute = nameof(CanAddMemory))] private Task AddPhotoAsync() =>
        OpenNewAsync(null, withPhotos: true);

    private async Task OpenNewAsync(JournalDay? day, bool withPhotos)
    {
        if (opening || !CanAddMemory || activeScope is not { } scope || day is not null && !Days.Contains(day)) return;
        var date = day?.Date ?? SelectedDate ?? DateOnly.FromDateTime(schedule is null ? DateTime.Today
            : UpcomingActivitySelector.GetTripNow(schedule.TimeZoneId, DateTimeOffset.UtcNow));
        if (day is null && SelectedDate is null && schedule is not null)
            date = date < schedule.StartsOn ? schedule.StartsOn : date > schedule.EndsOn ? schedule.EndsOn : date;
        opening = true;
        try
        {
            CancelLoading();
            await Shell.Current.Navigation.PushModalAsync(new JournalMemoryPage(scope,
                JournalMemory.NewFree(scope.TripId, date), null, startWithPhotos: withPhotos));
        }
        finally { opening = false; }
    }
    [RelayCommand] private async Task ContinueDraftAsync()
    {
        if (Drafts.Count == 0 || !CanAddMemory) return;
        var scope = store.Scope();
        var draft = Drafts[0];
        if (Drafts.Count > 1)
        {
            var labels = Drafts.Select((x, i) => $"{i + 1}. {JournalText.Title(x.Memory)}").ToArray();
            var choice = await Shell.Current.DisplayActionSheetAsync(JournalText.Get("JournalDrafts"), JournalText.Get("JournalCancel"), null, labels);
            var index = Array.IndexOf(labels, choice); if (index < 0) return; draft = Drafts[index];
        }
        if (!store.IsCurrent(scope)) return;
        CancelLoading();
        await Shell.Current.Navigation.PushModalAsync(new JournalMemoryPage(scope, draft.Memory, null, draft: draft));
    }
    [RelayCommand] private async Task MenuAsync()
    {
        if (!HasMenu || !SectionIsCurrent) return;
        var scope = store.Scope();
        var activity = JournalText.Get("JournalChooseActivity"); var export = JournalText.Get("JournalExport");
        var options = new List<string>(); if (Activities.Count > 0) options.Add(activity); if (CanExport) options.Add(export);
        if (options.Count == 0) return;
        var choice = await Shell.Current.DisplayActionSheetAsync(MenuAction, JournalText.Get("JournalCancel"), null, options.ToArray());
        if (!store.IsCurrent(scope)) return;
        if (choice == activity) await Shell.Current.Navigation.PushModalAsync(new JournalActivityPickerPage(Activities, Memories));
        if (choice == export && CanExport) await Shell.Current.Navigation.PushModalAsync(new JournalExportPage(scope, TripTitle, Memories.Where(x => !x.IsDraft && !x.Deleted && x.HasContent).ToArray()));
    }
    private void Clear()
    {
        Interlocked.Increment(ref renderVersion);
        StopThumbnails(); thumbnailCache.Clear(); firstVisible = -1; lastVisible = -1;
        renderedScope = activeScope = null;
        Days.Clear(); Entries.Clear(); Activities = []; Memories = []; Drafts = []; TripTitle = "";
        schedule = null; expenseDates = []; SelectedDate = null; ShowingExpenses = false;
        OnPropertyChanged(nameof(ShowingExpenses)); OnPropertyChanged(nameof(ShowingNotes));
        NotifyContentChanged();
    }
    public void ResetForNewSession() { ResetLoadState(); Clear(); }
}
