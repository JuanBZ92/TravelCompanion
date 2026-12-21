using System.Net;
using System.Text;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class TripPreparationViewModelTests
{
    [Theory]
    [InlineData("es-ES", "Kioto y Osaka", "7 al 13 de abril")]
    [InlineData("en-US", "Kioto and Osaka", "April 7–13")]
    public async Task Folder_uses_this_trips_agenda_and_distinguishes_personal_files_from_plans(
        string culture, string cities, string dates)
    {
        await using var f = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var strings = LocalizationResourceManager.Instance;
        var previous = strings.CurrentCulture.Name;
        try
        {
            strings.SetCulture(culture);
            var start = new DateOnly(2027, 4, 7);
            ScheduleItemDto Plan(ReservationType type, string title) => new(Guid.NewGuid(), null, type, start,
                new(12, 30), null, null, title, "Kioto", "", "", "", "", null, null, null, null, null, null,
                ScheduleItemKind.ConfirmedReservation);
            var schedule = new TripScheduleDto(f.Session.TripId!.Value, "Test", "Japan", start, start.AddDays(6),
                [Plan(ReservationType.Event, "Train") with { TransferDestinationCity = "Osaka" },
                 Plan(ReservationType.Lodging, "Hotel"), Plan(ReservationType.Event, "Lunch")]);
            f.Bootstrap.Value = Snapshot(f.Session, schedule);
            await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);

            Assert.Contains(cities, f.ViewModel.FolderSubtitle);
            Assert.Contains(dates, f.ViewModel.FolderSubtitle);
            Assert.Equal(["Train", "Hotel", "Lunch", strings["KyotoFolderAddFile"]], f.ViewModel.Items.Select(i => i.FolderDetail));
            Assert.All(f.ViewModel.Items, i => Assert.False(i.IsOrganized));
            var transport = f.ViewModel.Items[0];
            Shell.Current.SelectAction = (_, options) => Task.FromResult(options.Single(x => x == transport.AddAction));
            await transport.IconCommand.ExecuteAsync(transport);
            Assert.Equal("review", f.ViewModel.Items[0].FolderDetail);
            var papers = f.ViewModel.Items[3];
            Assert.True(papers.ShowAdd);
            await papers.IconCommand.ExecuteAsync(papers);
            Assert.False(f.ViewModel.Items[3].ShowAdd);
            Assert.Equal(2, (await f.Documents.ListAsync()).Count);

            f.Bootstrap.Value = Snapshot(f.Session, schedule with { TripId = Guid.NewGuid() });
            await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
            Assert.Empty(f.ViewModel.Destination);
            Assert.Empty(f.ViewModel.FolderSubtitle);
            Assert.DoesNotContain(f.ViewModel.Items, i => i.FolderDetail is "Hotel" or "Lunch");
        }
        finally { strings.SetCulture(previous); }
    }

    [Fact]
    public async Task Offline_missing_pass_file_cannot_claim_ready_and_loses_its_title_with_access()
    {
        await using var f = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var strings = LocalizationResourceManager.Instance;
        var trip = f.Session.TripId!.Value;
        var start = new DateOnly(2027, 4, 7);
        f.Bootstrap.Value = Snapshot(f.Session, new(trip, "Test", "Japan", start, start, [], 3));
        await f.Sessions.SaveAsync(f.Session with { AccessMode = SessionAccessMode.Trip, ExperienceMode = ExperienceMode.CuratedPremium,
            Capabilities = new(true, false, false, true, false) });
        var key = $"offline-preparation-{f.Session.UserId:N}-{trip:N}";
        var manifest = new OfflineTripManifest(trip, 3, DateTimeOffset.UtcNow,
            [new("itinerary", "Itinerary", "available"), new("pdf", "Pass ticket", "available", "/test.pdf")]);
        await f.Cache.SaveAsync(key, manifest);
        await f.ReopenAsync();
        Assert.StartsWith(strings["OfflineIncomplete"], f.ViewModel.OfflineStatus);
        Assert.Equal(strings["KyotoFolderOffline"], f.ViewModel.OfflineHeading);
        Assert.Contains("Pass ticket", f.ViewModel.OfflineStatus);
        Assert.All(f.ViewModel.Items, i => Assert.Equal(0, i.DocumentCount));
        f.Sessions.ApplyCapabilities(new(true, false, false, false, false));
        f.ViewModel.CheckOfflineAccess();
        if (f.ViewModel.LoadPreparationCommand.ExecutionTask is { } reload) await reload;
        Assert.DoesNotContain("Pass ticket", f.ViewModel.OfflineStatus);
        Assert.DoesNotContain((await f.Offline.GetAsync())!.Resources, item => item.SourceUrl is not null);
        await f.Cache.SaveAsync(key, manifest with { TripId = Guid.NewGuid() });
        Assert.Null(await f.Offline.GetAsync());
    }

    [Fact]
    public async Task Repeated_unavailable_pass_file_stays_pending_once_and_retry_keeps_personal_copy()
    {
        await using var f = await Fixture.CreateAsync();
        var trip = f.Session.TripId!.Value;
        var start = new DateOnly(2027, 4, 7);
        f.Bootstrap.Value = Snapshot(f.Session, new(trip, "Test", "Japan", start, start, [], 3));
        await f.Sessions.SaveAsync(f.Session with { AccessMode = SessionAccessMode.Trip, ExperienceMode = ExperienceMode.CuratedPremium,
            Capabilities = new(true, false, false, true, false) });
        await using var pdf = new MemoryStream("%PDF-1.7 synthetic"u8.ToArray());
        var personal = await f.Documents.AttachAsync(pdf, "personal.pdf", LocalDocumentCategory.Transport);
        // Unsupported scheme is rejected locally by the real store before any HTTP request.
        var file = new TravelDocumentDto(Guid.NewGuid(), TravelDocumentCategory.Other, "Ticket", "", "invalid://local/ticket.pdf", 0);
        var docs = new TravelDocsDto(trip, "Test", "Japan", start, start, null, [], [file, file], []);
        f.Api.FetchDocuments = _ => Task.FromResult(ApiCallResult<TravelDocsDto>.Success(docs));
        var incomplete = await f.Offline.PrepareAsync();
        Assert.False(incomplete.IsComplete);
        Assert.Equal("pending", Assert.Single(incomplete.Resources, r => r.SourceUrl == file.FileUrl).State);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await f.ReopenAsync();
        Assert.Contains(file.Title, f.ViewModel.OfflineStatus);
        Assert.True(await f.Documents.ExistsAsync(personal.Id));
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        await f.ViewModel.PrepareOfflineCommand.ExecuteAsync(null);
        var retry = await f.Offline.GetAsync();
        Assert.Equal("pending", Assert.Single(retry!.Resources, r => r.SourceUrl == file.FileUrl).State);
        Assert.Equal(personal.Id, Assert.Single(await f.Documents.ListAsync()).Id);
        f.Api.FetchDocuments = _ => Task.FromResult(ApiCallResult<TravelDocsDto>.Success(docs with { OtherDocuments = [] }));
        await f.ViewModel.PrepareOfflineCommand.ExecuteAsync(null);
        Assert.True((await f.Offline.GetAsync())!.IsComplete);
        Assert.Equal(personal.Id, Assert.Single(await f.Documents.ListAsync()).Id);
    }

    private static MobileBootstrapDto Snapshot(AuthSessionDto session, TripScheduleDto schedule) =>
        new(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "City", "city", "XX", "", ""),
            new(session.UserId, session.Email, "Test", [], [], [], []), [], [], schedule);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_schedule_response_cannot_update_or_clear_an_expired_profile(bool unauthorized)
    {
        await using var f = await Fixture.CreateAsync();
        var date = new DateOnly(2027, 7, 18);
        var schedule = new TripScheduleDto(f.Session.TripId!.Value, "Test", "Japan", date, date.AddDays(3), []);
        var response = new TaskCompletionSource<ApiCallResult<TodayDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = f.Today.RefreshAfterEditAsync(schedule, _ =>
        {
            started.SetResult();
            return response.Task;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        f.Sessions.ExpireIfCurrent(f.Sessions.ContextVersion);
        response.SetResult(unauthorized ? ApiCallResult<TodayDto>.FromStatusCode(HttpStatusCode.Unauthorized)
            : ApiCallResult<TodayDto>.Success(new TodayDto(DateTimeOffset.UtcNow, date, null, [])));
        await refresh;
        Assert.Null(f.Today.AppliedToday);
        Assert.Equal(f.Session.UserId, f.Sessions.CurrentUserId);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Post_edit_day_refresh_cannot_update_or_log_out_another_session(bool unauthorized, bool changed)
    {
        await using var f = await Fixture.CreateAsync();
        var date = new DateOnly(2027, 7, 18);
        var schedule = new TripScheduleDto(f.Session.TripId!.Value, "Test", "Japan", date, date.AddDays(3), []);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response = new TaskCompletionSource<ApiCallResult<TodayDto>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = f.Today.RefreshAfterEditAsync(schedule, d =>
        {
            started.SetResult();
            return response.Task;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var user = changed ? Guid.NewGuid() : f.Session.UserId;
        if (changed) await f.Sessions.SaveAsync(f.Session with { UserId = user, TripId = Guid.NewGuid() });
        var today = new TodayDto(DateTimeOffset.UtcNow, date, null, []) { City = "Tokyo" };
        response.SetResult(unauthorized ? ApiCallResult<TodayDto>.FromStatusCode(HttpStatusCode.Unauthorized)
            : ApiCallResult<TodayDto>.Success(today));
        await refresh;
        if (!changed && unauthorized)
        {
            Assert.False(f.Sessions.HasSession);
            Assert.Equal("//login", Assert.Single(Shell.Current.Navigations).Route);
        }
        else
        {
            Assert.Equal(user, f.Sessions.CurrentUserId);
            Assert.Empty(Shell.Current.Navigations);
        }
        Assert.Same(!changed && !unauthorized ? today : null, f.Today.AppliedToday);
    }

    [Theory]
    [InlineData("es-ES", "Lugares", false)]
    [InlineData("en-US", "Places", false)]
    [InlineData("es-ES", "Lugares", true)]
    [InlineData("en-US", "Places", true)]
    public async Task Folder_reports_pending_catalog_date_and_recovery_without_an_extra_download(string culture, string places, bool recoverFromToday)
    {
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        await using var f = await Fixture.CreateAsync();
        try
        {
            resources.SetCulture(culture);
            var trip = f.Session.TripId!.Value;
            var day = new DateOnly(2026, 1, 1);
            var destination = new DestinationSummaryDto(Guid.NewGuid(), "City", "city", "XX", "", "");
            var snapshot = new MobileBootstrapDto(DateTimeOffset.UtcNow, destination,
                new(f.Session.UserId, f.Session.Email, "Test", [], [], [], []), [], [],
                new(trip, "Test", "City", day, day, [], 3));
            f.Bootstrap.Value = snapshot with { CatalogAvailable = false };
            var events = new List<string>();
            f.Analytics.Tracked = name => { if (name.StartsWith("offline_download_", StringComparison.Ordinal)) events.Add(name); };
            await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
            Assert.StartsWith(resources["OfflineNotPrepared"], f.ViewModel.OfflineStatus);
            await f.ViewModel.PrepareOfflineCommand.ExecuteAsync(null);
            Assert.Equal("offline_download_failed", Assert.Single(events));
            Assert.StartsWith(resources["OfflineIncomplete"], f.ViewModel.OfflineStatus);
            Assert.Contains(places, f.ViewModel.OfflineStatus);
            var manifest = await f.Offline.GetAsync();
            Assert.Contains(manifest!.DownloadedAt!.Value.ToLocalTime().ToString("g"), f.ViewModel.OfflineStatus);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await f.ReopenAsync();
            await f.Today.UpdateOfflineStatusAsync();
            Assert.True(f.Today.ShowOfflineStatus);
            Assert.StartsWith(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
            Assert.Contains(places, f.Today.OfflineStatus);
            Assert.Equal(1, f.Bootstrap.RefreshRequests);
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            f.Bootstrap.Value = snapshot with
            {
                Destination = destination with { Id = Guid.NewGuid(), Name = "Next city", Slug = "next" },
                Schedule = snapshot.Schedule! with { DestinationName = "Next city" }
            };
            if (recoverFromToday)
            {
                await f.Today.DownloadOfflineCommand.ExecuteAsync(null);
                await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
            }
            else
            {
                await f.ViewModel.PrepareOfflineCommand.ExecuteAsync(null);
                await f.Today.UpdateOfflineStatusAsync();
            }
            Assert.Equal(["offline_download_failed", "offline_download_completed"], events);
            Assert.Equal("Next city", f.ViewModel.Destination);
            Assert.StartsWith(resources["OfflineReady"], f.ViewModel.OfflineStatus);
            Assert.StartsWith(resources["OfflineReady"], f.Today.OfflineStatus);
            Assert.StartsWith(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
            Assert.DoesNotContain(places, f.ViewModel.OfflineStatus);
            Assert.True((await f.Offline.GetAsync())!.IsComplete);
            f.Bootstrap.Value = f.Bootstrap.Value with { Schedule = f.Bootstrap.Value.Schedule! with { Revision = 4 } };
            await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
            await f.Today.UpdateOfflineStatusAsync();
            Assert.StartsWith(resources["OfflineUpdate"], f.ViewModel.OfflineStatus);
            Assert.StartsWith(resources["OfflineUpdate"], f.Today.OfflineStatus);
            Assert.Equal(2, f.Bootstrap.RefreshRequests);
            await f.Sessions.SaveAsync(Session());
            await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
            await f.Today.UpdateOfflineStatusAsync();
            Assert.Empty(f.ViewModel.OfflineStatus);
            Assert.False(f.Today.ShowOfflineStatus);
            Assert.Empty(f.Today.OfflineStatus);
        }
        finally { resources.SetCulture(previous); }
    }

    [Fact]
    public async Task Preparation_prompt_stays_in_folder_until_offline_when_there_is_no_download()
    {
        await using var f = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
        await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        await f.Today.UpdateOfflineStatusAsync();
        Assert.False(f.Today.ShowOfflineStatus);
        Assert.StartsWith(LocalizationResourceManager.Instance["OfflineNotPrepared"], f.ViewModel.OfflineStatus);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await f.Today.UpdateOfflineStatusAsync();
        Assert.True(f.Today.ShowOfflineStatus);
        Assert.Equal(LocalizationResourceManager.Instance["OfflineNotPrepared"], f.Today.OfflineStatus);
    }

    [Fact]
    public async Task Foreign_manifest_cannot_contribute_a_date_resource_or_download_count_to_either_panel()
    {
        await using var f = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var foreign = new OfflineTripManifest(Guid.NewGuid(), 3, DateTimeOffset.UtcNow,
            [new("itinerary", "Itinerary", "available"), new("pdf", "Foreign file", "pending")]);
        await f.Cache.SaveAsync($"offline-preparation-{f.Session.UserId:N}-{f.Session.TripId:N}", foreign);
        await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        await f.Today.UpdateOfflineStatusAsync();
        var resources = LocalizationResourceManager.Instance;
        Assert.Equal(resources["OfflineNotPrepared"], f.Today.OfflineStatus);
        Assert.Equal(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
        Assert.Equal(0, f.Bootstrap.RefreshRequests);
    }

    [Fact]
    public async Task Both_panels_retain_full_pending_document_title_offline()
    {
        await using var f = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var title = string.Concat(Enumerable.Repeat("Long document title ", 24)) + "end.pdf";
        var manifest = new OfflineTripManifest(f.Session.TripId!.Value, 3, DateTimeOffset.UtcNow,
            [new("itinerary", "Itinerary", "available"), new("pdf", title, "pending")]);
        await f.Cache.SaveAsync($"offline-preparation-{f.Session.UserId:N}-{f.Session.TripId:N}", manifest);
        await f.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        await f.Today.UpdateOfflineStatusAsync();
        Assert.Contains(title, f.Today.OfflineStatus);
        Assert.StartsWith(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
        Assert.EndsWith(string.Format(LocalizationResourceManager.Instance["PreparationResources"], 1, 2), f.ViewModel.OfflineStatus);
        Assert.Equal(0, f.Bootstrap.RefreshRequests);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Interrupted_download_has_one_incomplete_notice_and_stays_incomplete_on_reopen(bool cancel, bool fromFolder)
    {
        await using var f = await Fixture.CreateAsync();
        var events = new List<string>();
        f.Analytics.Tracked = name => { if (name.StartsWith("offline_download_", StringComparison.Ordinal)) events.Add(name); };
        f.Bootstrap.Refresh = (_, ct) =>
        {
            if (!cancel) throw new IOException("Synthetic interruption");
            if (fromFolder) f.ViewModel.CancelLoading();
            else f.Today.CancelLoading();
            return Task.FromCanceled<MobileBootstrapDto?>(ct);
        };
        if (fromFolder)
        {
            await f.ViewModel.PrepareOfflineCommand.ExecuteAsync(null);
            await f.Today.UpdateOfflineStatusAsync();
            Assert.False(f.ViewModel.HasError);
            if (!cancel) Assert.StartsWith(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
        }
        else await f.Today.DownloadOfflineCommand.ExecuteAsync(null);
        Assert.True((await f.Offline.GetAsync())!.Interrupted);
        Assert.True(f.Today.ShowOfflineStatus);
        Assert.False(f.Today.HasError);
        Assert.Equal(LocalizationResourceManager.Instance["OfflineIncomplete"], f.Today.OfflineStatus);
        Assert.Equal("offline_download_failed", Assert.Single(events));

        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await f.ReopenAsync();
        await f.Today.UpdateOfflineStatusAsync();
        Assert.Equal(LocalizationResourceManager.Instance["OfflineIncomplete"], f.Today.OfflineStatus);
        Assert.StartsWith(f.Today.OfflineStatus, f.ViewModel.OfflineStatus);
        Assert.Equal(1, f.Bootstrap.RefreshRequests);
    }

    [Fact]
    public async Task Delayed_today_read_cannot_publish_after_switching_accounts()
    {
        await using var f = await Fixture.CreateAsync();
        var blocked = new TaskCompletionSource<OfflineCacheResult<MobileBootstrapDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Bootstrap.ReadCached = _ => blocked.Task;
        var loading = f.Today.UpdateOfflineStatusAsync();
        Assert.False(loading.IsCompleted);
        await f.Sessions.SaveAsync(Session());
        blocked.SetResult(null);
        await loading;
        Assert.Empty(f.Today.OfflineStatus);
        Assert.False(f.Today.ShowOfflineStatus);
    }

    [Fact]
    public async Task Pending_optional_analytics_does_not_hold_loading_or_local_mutations()
    {
        await using var fixture = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var analytics = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Analytics.Track = () => analytics.Task;
        try
        {
            await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(5));
            await fixture.ViewModel.AttachItemCommand.ExecuteAsync(fixture.ViewModel.Items[0]).WaitAsync(TimeSpan.FromSeconds(5));
            Shell.Current.SelectAction = (_, choices) => Task.FromResult(choices[1]);
            await fixture.ViewModel.MoreItemCommand.ExecuteAsync(fixture.ViewModel.Items[1]).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(fixture.ViewModel.IsBusy);
            Assert.True(fixture.ViewModel.CanSave);
            Assert.Equal(1, fixture.ViewModel.Items[0].DocumentCount);
            Assert.Equal(PreparationManualState.NotNeeded, fixture.ViewModel.Items[1].State.ManualState);
            Assert.False(analytics.Task.IsCompleted);
        }
        finally { analytics.TrySetResult(); }
    }

    [Fact]
    public async Task Slow_legacy_request_does_not_block_local_attachments_or_manual_decisions_or_repeat_after_them()
    {
        await using var fixture = await Fixture.CreateAsync();
        var remote = new TaskCompletionSource<List<TripPreparationItemDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Api.FetchPreparation = ct => remote.Task.WaitAsync(ct);
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);

        Assert.False(fixture.ViewModel.IsBusy);
        Assert.True(fixture.ViewModel.CanSave);
        Assert.Equal(4, fixture.ViewModel.Items.Count);
        Assert.Equal(1, fixture.Api.PreparationRequests);
        await fixture.ViewModel.AttachItemCommand.ExecuteAsync(fixture.ViewModel.Items.Single(row => row.Key == "accommodation"));
        Assert.Equal(1, fixture.ViewModel.Items.Single(row => row.Key == "accommodation").DocumentCount);
        Shell.Current.SelectAction = (_, choices) => Task.FromResult(choices[1]);
        await fixture.ViewModel.MoreItemCommand.ExecuteAsync(fixture.ViewModel.Items.Single(row => row.Key == "transport"));
        Assert.Equal(PreparationManualState.NotNeeded, (await fixture.Organizer.GetAsync()).Categories.Single(row => row.Key == "transport").ManualState);
        Assert.Equal(1, fixture.Api.PreparationRequests);

        remote.SetResult([new("transport", true, 1), new("accommodation", true, 1)]);
        await fixture.ViewModel.LegacyImportCompletion;

        Assert.Equal(PreparationManualState.NotNeeded, fixture.ViewModel.Items.Single(row => row.Key == "transport").State.ManualState);
        Assert.Equal(PreparationManualState.Pending, fixture.ViewModel.Items.Single(row => row.Key == "accommodation").State.ManualState);
        Assert.Equal(1, fixture.ViewModel.Items.Single(row => row.Key == "accommodation").DocumentCount);
        Assert.True((await fixture.Organizer.GetAsync()).LegacyImported);
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        Assert.Equal(1, fixture.Api.PreparationRequests);
    }

    [Fact]
    public async Task Completed_import_and_offline_use_never_need_the_legacy_endpoint()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.Organizer.ImportLegacyOnceAsync([new("transport", true, 1)]);
        fixture.Api.FetchPreparation = _ => throw new InvalidOperationException("Must not fetch again");
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        Assert.True(fixture.ViewModel.Items.Single(row => row.Key == "transport").IsOrganized);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        Assert.True(fixture.ViewModel.CanSave);
        Assert.Equal(0, fixture.Api.PreparationRequests);
    }

    [Fact]
    public async Task Legacy_transport_failure_preserves_local_actions_and_has_separate_recoverable_notice()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Api.FetchPreparation = _ => throw new WebException("Connection dropped", new IOException("EOF"));
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        await fixture.ViewModel.LegacyImportCompletion;

        Assert.True(fixture.ViewModel.CanSave);
        Assert.False(fixture.ViewModel.HasError);
        Assert.True(fixture.ViewModel.HasImportNotice);
        await fixture.ViewModel.AttachItemCommand.ExecuteAsync(fixture.ViewModel.Items[0]);
        Assert.Single(await fixture.Documents.ListAsync());
        Assert.Equal(1, fixture.Api.PreparationRequests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Account_or_trip_change_during_import_cannot_write_legacy_state_into_the_new_context(bool changeAccount)
    {
        await using var fixture = await Fixture.CreateAsync();
        var remote = new TaskCompletionSource<List<TripPreparationItemDto>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Api.FetchPreparation = ct => remote.Task.WaitAsync(ct);
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        await fixture.Sessions.SaveAsync(changeAccount ? Session() : fixture.Session with { TripId = Guid.NewGuid() });
        remote.SetResult([new("transport", true, 1)]);
        await fixture.ViewModel.LegacyImportCompletion;

        var next = await fixture.Organizer.GetAsync();
        Assert.False(next.LegacyImported);
        Assert.All(next.Categories, row => Assert.Equal(PreparationManualState.Pending, row.ManualState));
    }

    [Fact]
    public async Task Account_change_in_manual_action_sheet_discards_the_selected_decision()
    {
        await using var fixture = await Fixture.CreateAsync();
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await fixture.ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        Shell.Current.SelectAction = async (_, choices) => { await fixture.Sessions.SaveAsync(Session()); return choices[0]; };
        await fixture.ViewModel.MoreItemCommand.ExecuteAsync(fixture.ViewModel.Items[0]);
        Assert.All((await fixture.Organizer.GetAsync()).Categories, row => Assert.Equal(PreparationManualState.Pending, row.ManualState));
    }

    private static AuthSessionDto Session() => new(Guid.NewGuid(), "review@example.invalid", "Review", false, "token", Guid.NewGuid(),
        AccessMode: SessionAccessMode.BuilderReadOnly, ExperienceMode: ExperienceMode.SelfServiceBuilder,
        Capabilities: new(true, false, false, false, false));

    private sealed class Fixture : IAsyncDisposable
    {
        public AuthSessionService Sessions { get; } = new();
        public AuthSessionDto Session { get; } = TripPreparationViewModelTests.Session();
        public TravelCompanionApiClient Api { get; } = new();
        public ProductAnalyticsTracker Analytics { get; } = new();
        public MobileBootstrapStore Bootstrap { get; } = new();
        public OfflineCacheService Cache { get; } = new();
        public OfflineTripPreparationService Offline { get; private set; } = null!;
        public ScheduleViewModel Today { get; private set; } = null!;
        public TripDocumentStore Documents { get; private set; } = null!;
        public TripPreparationOrganizerStore Organizer { get; private set; } = null!;
        public TripPreparationViewModel ViewModel { get; private set; } = null!;
        public static async Task<Fixture> CreateAsync()
        {
            var fixture = new Fixture();
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            Shell.Current = new();
            await fixture.Sessions.SaveAsync(fixture.Session);
            fixture.BuildStores();
            return fixture;
        }
        public async Task ReopenAsync()
        {
            ViewModel.CancelLegacyImport();
            await ViewModel.LegacyImportCompletion;
            BuildStores();
            await ViewModel.LoadPreparationCommand.ExecuteAsync(null);
        }
        private void BuildStores()
        {
            Organizer = new(Cache, Sessions);
            Documents = new(Cache, Sessions, Api, new ReservationDocumentLinkStore(Cache, Sessions));
            var attachments = new TripDocumentAttachmentService(Documents, Organizer, Sessions, new Picker());
            var sync = new MobileSyncStateStore();
            Offline = new(Sessions, Bootstrap, Api, Cache, Documents, Analytics, sync);
            Today = new(Sessions, Offline, Bootstrap, sync);
            ViewModel = new(Sessions, Api, Bootstrap, Cache, Offline, sync, Documents, Organizer, attachments, Analytics);
        }
        public async ValueTask DisposeAsync()
        {
            ViewModel.CancelLegacyImport();
            await ViewModel.LegacyImportCompletion;
            Sessions.Clear();
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            Shell.Current = new();
        }
    }
    private sealed class Picker : ITripDocumentPicker
    {
        public Task<PickedTripDocument?> PickAsync(string title) => Task.FromResult<PickedTripDocument?>(new("review.pdf",
            () => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes("%PDF-1.7 synthetic review")))));
    }
}
