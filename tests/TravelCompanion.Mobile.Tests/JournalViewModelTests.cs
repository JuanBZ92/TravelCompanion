using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class JournalViewModelTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Paid_journal_uses_only_the_current_accounts_matching_trip_name(bool matchesOwner)
    {
        var sessions = new AuthSessionService();
        var api = new TravelCompanionApiClient();
        var store = new JournalStore(new(), sessions, api);
        var vm = new JournalViewModel(new(), sessions, store);
        var previous = Connectivity.Current.NetworkAccess;
        try
        {
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            var account = Session() with { AccessMode = SessionAccessMode.Trip, ExperienceMode = ExperienceMode.CuratedPremium };
            await sessions.SaveAsync(account);
            var scope = store.Scope();
            var requests = 0;
            api.FetchAccount = _ =>
            {
                requests++;
                return Task.FromResult<TravelerAccountDto?>(new(matchesOwner ? scope.UserId : Guid.NewGuid(), "", false,
                    [new(Guid.NewGuid(), "Other trip", default, default, default, null, false),
                     new(scope.TripId, "A week in Japan", default, default, default, null, false)]));
            };
            await vm.RefreshCommand.ExecuteAsync(null);
            var fallback = JournalText.Get("JournalMyTrip");
            Assert.Equal(matchesOwner ? "A week in Japan" : fallback, vm.TripTitle);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await vm.LoadAsync();
            Assert.Equal(matchesOwner ? "A week in Japan" : fallback, vm.TripTitle);
            await sessions.SaveAsync(Session());
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            await vm.RefreshCommand.ExecuteAsync(null);
            Assert.Equal(fallback, vm.TripTitle);
            Assert.Equal(1, requests);
        }
        finally { vm.CancelLoading(); sessions.Clear(); Connectivity.Current.NetworkAccess = previous; }
    }

    [Fact]
    public async Task City_in_day_heading_replaces_each_city_label_until_the_day_becomes_mixed()
    {
        var sessions = new AuthSessionService();
        var store = new JournalStore(new(), sessions, new());
        var vm = new JournalViewModel(new(), sessions, store);
        var network = Connectivity.Current.NetworkAccess;
        try
        {
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await sessions.SaveAsync(Session());
            var scope = store.Scope();
            var date = new DateOnly(2027, 4, 9);
            JournalMemory Linked(string name, string city) => new(new(Guid.NewGuid(), scope.TripId, name, city, date, "", 1, DateTimeOffset.UtcNow));
            await store.SaveAsync(scope, Linked("A", "Kyoto"), "Text A");
            await store.SaveAsync(scope, Linked("B", "Kyoto"), "Text B");
            await store.SaveDraftAsync(scope, Linked("D", "Tokyo"), "Draft");
            await vm.LoadAsync();
            Assert.Contains("Kyoto", vm.Entries[0].DateHeading);
            Assert.All(vm.Entries, row => Assert.False(row.HasPlace));
            Assert.Single(vm.Drafts);
            await store.SaveAsync(scope, Linked("C", "Osaka"), "Text C");
            await vm.LoadAsync();
            Assert.DoesNotContain("Kyoto", vm.Entries[0].DateHeading);
            Assert.All(vm.Entries, row => Assert.True(row.HasPlace));
            Assert.Equal(["Kyoto", "Kyoto", "Osaka"], vm.Entries.Select(row => row.Place));
            Assert.Single(vm.Drafts);
        }
        finally { vm.CancelLoading(); sessions.Clear(); Connectivity.Current.NetworkAccess = network; }
    }

    [Theory]
    [InlineData(DevicePlatform.Android)]
    [InlineData(DevicePlatform.iOS)]
    public async Task Journal_groups_confirmed_memories_and_keeps_drafts_out_of_search_and_album(DevicePlatform platform)
    {
        var sessions = new AuthSessionService();
        var store = new JournalStore(new(), sessions, new());
        var vm = new JournalViewModel(new(), sessions, store);
        var oldShell = Shell.Current;
        var oldPlatform = DeviceInfo.Platform;
        var network = Connectivity.Current.NetworkAccess;
        try
        {
            Shell.Current = new();
            DeviceInfo.Platform = platform;
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await sessions.SaveAsync(Session() with { AccessMode = SessionAccessMode.Trip, ExperienceMode = ExperienceMode.CuratedPremium });
            var scope = store.Scope();
            var date = new DateOnly(2027, 4, 9);
            await vm.LoadAsync();
            Assert.False(vm.HasEntries);
            Assert.False(vm.HasDrafts);
            Assert.False(vm.CanExport);
            await vm.AddMemoryCommand.ExecuteAsync(null);
            var empty = Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals));
            Assert.True(empty.memory.IsFree);
            Assert.Equal(scope.TripId, empty.memory.FreeEntry!.TripId);
            await Shell.Current.Navigation.PopModalAsync();

            var draft = JournalMemory.NewFree(scope.TripId, date);
            draft = draft with { FreeEntry = draft.FreeEntry! with { Title = "Borrador aparte" } };
            await store.SaveDraftAsync(scope, draft, "Sin publicar");
            await vm.LoadAsync();
            Assert.Equal(draft.Title, vm.DraftTitle);
            Assert.True(vm.HasDrafts);
            Assert.False(vm.HasEntries);
            Assert.False(vm.CanExport);
            await vm.ContinueDraftCommand.ExecuteAsync(null);
            Assert.Equal("Sin publicar", Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals)).draft!.Text);
            await Shell.Current.Navigation.PopModalAsync();

            // Both linked activities have disappeared from the current itinerary.
            JournalMemory Linked(string name) => new(new(Guid.NewGuid(), scope.TripId, name, "Kioto", date, "", 1, DateTimeOffset.UtcNow));
            var first = await store.SaveConfirmedAsync(scope, Linked("A"), "Solo texto");
            await store.SaveAsync(scope, Linked("B"), "Otra nota");
            await store.SaveDraftAsync(scope, first, "Edición sin confirmar");
            var photos = await store.AddDraftPhotosAsync(scope, JournalMemory.NewFree(scope.TripId, date.AddDays(1)), "", [new FileResult()]);
            await store.SaveAsync(scope, photos, "");
            await store.DiscardDraftAsync(scope, photos);
            await vm.LoadAsync();
            Assert.Equal(3, vm.Entries.Count);
            Assert.Equal(2, vm.Drafts.Count);
            Assert.Equal(new[] { true, false, true }, vm.Entries.Select(row => row.StartsDay));
            Assert.Contains("Kioto", vm.Entries[0].DateHeading);
            Assert.DoesNotContain("Kioto", vm.Entries[2].DateHeading);
            Assert.False(vm.Entries[0].HasActivity);
            Assert.False(vm.Entries[0].HasPhotos);
            Assert.Equal("Solo texto", vm.Entries[0].Notes);
            Assert.True(vm.Entries[2].HasPhotos);
            Assert.False(vm.Entries[2].HasNotes);
            await vm.OpenEntryCommand.ExecuteAsync(vm.Entries[0]);
            Assert.Null(Assert.IsType<JournalReadingPage>(Assert.Single(Shell.Current.Navigation.Modals)).item);
            await Shell.Current.Navigation.PopModalAsync();
            await vm.OpenPhotoCommand.ExecuteAsync(vm.Entries[2].Cover);
            Assert.Equal(photos.Id, Assert.IsType<JournalPhotoPage>(Assert.Single(Shell.Current.Navigation.Modals)).memory.Id);
            await Shell.Current.Navigation.PopModalAsync();

            var search = await store.ReadConfirmedLocalAsync(scope);
            Assert.Equal(new[] { "Solo texto", "Otra nota", "" }, search.Select(x => x.Text));
            Assert.Equal(platform == DevicePlatform.Android, vm.CanExport);
            await vm.ExportCommand.ExecuteAsync(null);
            if (platform == DevicePlatform.Android)
            {
                var album = Assert.IsType<JournalExportPage>(Assert.Single(Shell.Current.Navigation.Modals));
                Assert.Equal(search.Select(x => x.Key), album.memories.Select(x => x.Key));
                Assert.Equal(search.Select(x => x.Text), album.memories.Select(x => x.Text));
            }
            else Assert.Empty(Shell.Current.Navigation.Modals);
        }
        finally
        {
            vm.CancelLoading(); sessions.Clear(); Shell.Current = oldShell;
            DeviceInfo.Platform = oldPlatform; Connectivity.Current.NetworkAccess = network;
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Switching_context_blocks_stale_draft_and_export_commands(bool anotherUser)
    {
        var sessions = new AuthSessionService();
        var store = new JournalStore(new(), sessions, new());
        var vm = new JournalViewModel(new(), sessions, store);
        var oldShell = Shell.Current;
        var network = Connectivity.Current.NetworkAccess;
        try
        {
            Shell.Current = new();
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            var session = Session();
            await sessions.SaveAsync(session);
            var scope = store.Scope();
            var memory = JournalMemory.NewFree(scope.TripId, new(2027, 4, 9));
            await store.SaveAsync(scope, memory, "Confirmado");
            await store.SaveDraftAsync(scope, memory, "Borrador");
            await vm.LoadAsync();
            var oldRow = Assert.Single(vm.Entries);
            await sessions.SaveAsync(anotherUser ? session with { UserId = Guid.NewGuid() } : session with { TripId = Guid.NewGuid() });
            Assert.False(vm.CanExport);
            await vm.ExportCommand.ExecuteAsync(null);
            await vm.ContinueDraftCommand.ExecuteAsync(null);
            await vm.OpenEntryCommand.ExecuteAsync(oldRow);
            Assert.Empty(Shell.Current.Navigation.Modals);
            await vm.LoadAsync();
            Assert.Empty(vm.Entries);
            Assert.Empty(vm.Drafts);
            Assert.Empty(vm.DraftTitle);
            await sessions.SaveAsync(session);
            await vm.LoadAsync();
            Assert.Equal("Confirmado", Assert.Single(vm.Entries).Notes);
            Assert.Equal("Borrador", Assert.Single(vm.Drafts).Text);
        }
        finally { vm.CancelLoading(); sessions.Clear(); Shell.Current = oldShell; Connectivity.Current.NetworkAccess = network; }
    }

    [Theory]
    [InlineData("account")]
    [InlineData("trip")]
    [InlineData("page")]
    public async Task LateTokenCannotStartBootstrapRequestAfterContextChanges(string change)
    {
        var sessions = new AuthSessionService(); var account = Session(); var bootstrap = new MobileBootstrapStore();
        var store = new JournalStore(new(), sessions, new()); var viewModel = new JournalViewModel(bootstrap, sessions, store);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await sessions.SaveAsync(account); Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            SecureStorage.Default.BeforeGet = async key => { if (key.StartsWith("auth_token", StringComparison.Ordinal)) { entered.TrySetResult(); await release.Task; } };
            var refresh = viewModel.RefreshCommand.ExecuteAsync(null);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (change == "page") viewModel.CancelLoading();
            else await sessions.SaveAsync(change == "account" ? Session() : account with { TripId = Guid.NewGuid() });
            release.TrySetResult();
            await refresh.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(0, bootstrap.RefreshRequests);
        }
        finally
        {
            release.TrySetResult(); SecureStorage.Default.BeforeGet = null;
            viewModel.CancelLoading(); sessions.Clear(); Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        }
    }

    [Fact]
    public async Task LargeJournalLoadsVisibleThumbnailsAndRetainsRowsAndViewportAfterRefresh()
    {
        var sessions = new AuthSessionService(); var disk = new OfflineCacheService(); var bootstrap = new MobileBootstrapStore();
        var store = new JournalStore(disk, sessions, new()); var viewModel = new JournalViewModel(bootstrap, sessions, store);
        try
        {
            await sessions.SaveAsync(Session()); var scope = store.Scope(); Connectivity.Current.NetworkAccess = NetworkAccess.None;
            for (var i = 0; i < 250; i++)
            {
                var id = Guid.NewGuid();
                var memory = JournalMemory.NewFree(scope.TripId, new DateOnly(2026, 1, 1).AddDays(i)) with { Photos = [new(id)], CoverId = id };
                await store.SaveAsync(scope, memory, $"Memory {i}");
                await disk.SaveAsync($"personal-journal-{scope.UserId}-{scope.TripId}-thumbnail-{id}", new JournalPhotoPayload([1, 2, 3]));
            }
            await viewModel.LoadAsync();
            Assert.Equal(250, viewModel.Entries.Count);
            Assert.Equal(6, viewModel.Entries.SelectMany(row => row.Photos).Count(photo => photo.Source.OpenStream is not null));
            var rows = viewModel.Entries.ToArray();
            var reads = disk.Reads;
            viewModel.SetVisibleRange(100, 103);
            Assert.Equal(6, disk.Reads - reads);
            Assert.All(viewModel.Entries.Skip(99).Take(6), row => Assert.NotNull(Assert.Single(row.Photos).Source.OpenStream));
            reads = disk.Reads;
            var changes = new List<System.Collections.Specialized.NotifyCollectionChangedAction>();
            viewModel.Entries.CollectionChanged += (_, args) => changes.Add(args.Action);
            await viewModel.LoadAsync();
            Assert.Equal(rows.Length, viewModel.Entries.Count);
            for (var i = 0; i < rows.Length; i++) Assert.Same(rows[i], viewModel.Entries[i]);
            Assert.Empty(changes);
            // Refresh reads the index and drafts; the remembered viewport uses its cached thumbnails.
            Assert.Equal(2, disk.Reads - reads);
            Assert.All(viewModel.Entries.Skip(99).Take(6), row => Assert.NotNull(Assert.Single(row.Photos).Source.OpenStream));
        }
        finally { viewModel.CancelLoading(); sessions.Clear(); Connectivity.Current.NetworkAccess = NetworkAccess.Internet; }
    }

    [Fact]
    public async Task MissingThumbnailKeepsPlaceholderAndDoesNotStopLaterVisiblePhotos()
    {
        var sessions = new AuthSessionService(); var disk = new OfflineCacheService();
        var store = new JournalStore(disk, sessions, new()); var viewModel = new JournalViewModel(new(), sessions, store);
        try
        {
            await sessions.SaveAsync(Session()); var scope = store.Scope(); Connectivity.Current.NetworkAccess = NetworkAccess.None;
            var absentPhoto = Guid.NewGuid(); var availablePhoto = Guid.NewGuid();
            var missing = JournalMemory.NewFree(scope.TripId, new(2026, 10, 1)) with { Photos = [new(absentPhoto)], CoverId = absentPhoto };
            var available = JournalMemory.NewFree(scope.TripId, new(2026, 10, 2)) with { Photos = [new(availablePhoto)], CoverId = availablePhoto };
            await store.SaveAsync(scope, missing, "Original missing on this device");
            await store.SaveAsync(scope, available, "Available photo");
            await disk.SaveAsync($"personal-journal-{scope.UserId}-{scope.TripId}-thumbnail-{availablePhoto}", new JournalPhotoPayload([1, 2, 3]));

            await viewModel.LoadAsync();

            Assert.Equal(2, viewModel.Entries.Count);
            var placeholder = Assert.Single(viewModel.Entries[0].Photos).Source;
            Assert.Equal("journal_photo.svg", placeholder.File); Assert.Null(placeholder.OpenStream);
            var loaded = Assert.Single(viewModel.Entries[1].Photos).Source;
            using var stream = loaded.OpenStream!();
            Assert.Equal([1, 2, 3], ((MemoryStream)stream).ToArray());
            Assert.Equal(absentPhoto, viewModel.Entries[0].Memory.CoverId);
            Assert.Equal(availablePhoto, viewModel.Entries[1].Memory.CoverId);
            Assert.Null(viewModel.ErrorMessage);
        }
        finally { viewModel.CancelLoading(); sessions.Clear(); Connectivity.Current.NetworkAccess = NetworkAccess.Internet; }
    }

    private static AuthSessionDto Session() => new(Guid.NewGuid(), "journal-vm@example.test", "Test", false, "token", Guid.NewGuid(),
        AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.FreePreview, Capabilities: new(false, false, false, false, false));
}
