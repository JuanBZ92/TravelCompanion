using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;
using System.Net;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class ReservationPresentationTests
{
    [Fact]
    public void The_Japan_day_groups_real_bookings_once_and_keeps_stays_through_checkout()
    {
        var day = new DateOnly(2027, 5, 12);
        var now = new DateTimeOffset(2027, 5, 11, 15, 5, 0, TimeSpan.Zero);
        var booking = MobileSyncFixture.Item("Tea", 11) with { Date = day, ConfirmationCode = "Q2" };
        var hotel = MobileSyncFixture.Item("Stay", 17) with { Type = ReservationType.Lodging, Date = day.AddDays(-2), EndsOn = day };
        var flight = MobileSyncFixture.Item("Flight", 7) with { Type = ReservationType.Flight, Date = day.AddDays(1) };
        var eventItem = MobileSyncFixture.Item("Lunch", 13) with { Date = day.AddDays(1), PlanningKind = ScheduleItemKind.ConfirmedReservation };
        var past = MobileSyncFixture.Item("Lunch", 13) with { Date = day.AddDays(-1), Flexibility = ItineraryFlexibility.ConfirmedReservation };
        var older = past with { Id = Guid.NewGuid(), Date = day.AddDays(-2) };
        var idea = MobileSyncFixture.Item("Visit", 18) with { Date = day, ConfirmationCode = "AI-PLAN" };
        var schedule = new TripScheduleDto(Guid.NewGuid(), "Review", "Japan", day.AddDays(-3), day.AddDays(3),
            [older, booking, flight, past, hotel, eventItem, booking, idea, MobileSyncFixture.Item("Walk", 16)]);

        var groups = ReservationPresentation.Groups(schedule, now).ToArray();
        Assert.Equal(["BookingToday", "BookingNext", "BookingPast"], groups.Select(group => group.Heading));
        Assert.Equal([hotel, booking], groups[0].Items);
        Assert.Equal([flight, eventItem], groups[1].Items);
        Assert.Equal([past, older], groups[2].Items);
        Assert.False(ReservationPresentation.HasCode(idea));
    }

    [Theory]
    [InlineData("es", "Reservas", "Reserva confirmada", "Listo sin conexión")]
    [InlineData("en-US", "Bookings", "Confirmed booking", "Ready offline")]
    public async Task Reopen_offline_with_a_link_then_open_the_pdf_and_save_a_note_and_expense_on_the_booking_date(
        string culture, string title, string heading, string ready)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var item = MobileSyncFixture.Item("東京 · Evening", 19) with
        {
            Type = ReservationType.Lodging, Date = new DateOnly(2027, 5, 14), City = "Tokyo", Notes = "Entrance B",
            PlanningKind = ScheduleItemKind.ConfirmedReservation, ConfirmationCode = "T-204"
        };
        SetSchedule(fixture, item);
        var resources = LocalizationResourceManager.Instance;
        var previousCulture = resources.CurrentCulture.Name;
        var previousServices = MauiProgram.Services;
        var previousNetwork = Connectivity.Current.NetworkAccess;
        var cache = new OfflineCacheService();
        var journal = new JournalStore(cache, fixture.Session, fixture.Api);
        using var services = new ServiceCollection().AddSingleton(journal).BuildServiceProvider();
        try
        {
            MauiProgram.Services = services;
            resources.SetCulture(culture);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            var links = new ReservationDocumentLinkStore(cache, fixture.Session);
            var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
            using var pdf = new MemoryStream("%PDF-1.7 synthetic"u8.ToArray());
            var file = await documents.AttachAsync(pdf, "Check-in.pdf");
            await links.SetAsync(new(item.Id, file.Id, null, file.Title));

            var reopenedLinks = new ReservationDocumentLinkStore(cache, fixture.Session);
            var reopenedDocuments = new TripDocumentStore(cache, fixture.Session, fixture.Api, reopenedLinks);
            var list = CreateList(fixture, cache, reopenedDocuments);
            await list.LoadCommand.ExecuteAsync(null);
            Assert.False(list.HasError, list.ErrorMessage);
            Assert.Equal(title, list.Title);
            Assert.Equal(0, fixture.Bootstrap.RefreshRequests);
            Assert.Equal(0, fixture.Api.DocumentRequests);
            var row = Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First()));
            Assert.IsType<LocalDocumentItemViewModel>(Assert.Single(list.DocumentGroups.Last()));
            Assert.True(row.IsReady);
            Assert.Equal(ready, row.Status);
            await row.OpenCommand.ExecuteAsync(null);
            var navigation = Assert.Single(Shell.Current.Navigations);
            Assert.Equal(nameof(ScheduleItemDetailPage), navigation.Route);
            var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, cache,
                reopenedDocuments, reopenedLinks);
            detail.ApplyQueryAttributes(navigation.Parameters);
            await detail.RefreshLinkedDocumentAsync();
            Assert.Equal(heading, detail.BookingHeading);
            Assert.Equal("T-204", detail.ConfirmationCode);
            Assert.Equal("19:00", detail.TimeLabel);
            Assert.Equal("Entrance B", detail.CuratedNotes);
            Assert.Equal(ready, detail.DocumentStatus);
            var opens = Launcher.OpenFileCalls;
            await detail.DocumentCommand.ExecuteAsync(null);
            Assert.Equal(opens + 1, Launcher.OpenFileCalls);
            var preview = Path.Combine(FileSystem.CacheDirectory, "document-preview", file.Id.ToString("N") + ".pdf");
            Assert.Equal(pdf.ToArray(), await File.ReadAllBytesAsync(preview));

            await detail.OpenJournalCommand.ExecuteAsync(null);
            var editor = Assert.IsType<JournalMemoryPage>(Assert.Single(Shell.Current.Navigation.Modals));
            Assert.Equal(item.Date, editor.memory.Date);
            Assert.Equal(item.Id, editor.memory.Id);
            await journal.SaveAsync(editor.scope, editor.memory, "Night in Tokyo");
            await detail.RefreshJournalAsync();
            Assert.Equal("Night in Tokyo", detail.NotesText);
            var saved = Assert.Single(await journal.ReadConfirmedLocalAsync(editor.scope));
            Assert.Equal(item.Date, saved.Date);
            var activity = Assert.IsType<ExpenseActivityDto>(detail.ExpenseActivity);
            Assert.Equal(ExpenseCategory.Accommodation, activity.Category);
            var expenses = new ExpenseStore(cache, fixture.Session, fixture.Api);
            var scope = expenses.Scope();
            await expenses.SaveAsync(scope, new(Guid.NewGuid(), scope.TripId, 1200, "JPY", activity.Date,
                activity.Category, activity.Title, activity.Id, activity.Title, null, null, null, "EUR", 0, false, Guid.NewGuid()), null, 0);
            var expense = Assert.Single((await expenses.ReadAsync(scope)).Items);
            Assert.Equal(item.Id, expense.Value.ActivityId);
            Assert.Equal(item.Date, expense.Value.Date);

            await fixture.Session.SaveAsync(new(fixture.Session.CurrentUserId!.Value, "editor@example.test", "Other",
                false, "new", Guid.NewGuid(), AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder));
            list.CheckBookingAccess();
            Assert.Empty(list.DocumentGroups);
            Assert.False(detail.HasLinkedDocument);
            Assert.Null(detail.ExpenseActivity);
            await row.OpenCommand.ExecuteAsync(null);
            await detail.OpenJournalCommand.ExecuteAsync(null);
            await detail.DocumentCommand.ExecuteAsync(null);
            Assert.Single(Shell.Current.Navigations);
            Assert.Single(Shell.Current.Navigation.Modals);
            Assert.Equal(opens + 1, Launcher.OpenFileCalls);
            Assert.Empty(await reopenedDocuments.ListAsync());
            Assert.Empty((await expenses.ReadAsync(expenses.Scope())).Items);
            Assert.Empty(await journal.ReadConfirmedLocalAsync(journal.Scope()));
        }
        finally
        {
            await TripDocumentStore.ClearPreviewsAsync();
            MauiProgram.Services = previousServices;
            resources.SetCulture(previousCulture);
            Connectivity.Current.NetworkAccess = previousNetwork;
        }
    }

    [Fact]
    public async Task Missing_schedule_keeps_personal_files_and_retry_reloads_only_the_active_trip()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var item = MobileSyncFixture.Item("Train", 11) with { ConfirmationCode = "Q2" };
        var cache = new OfflineCacheService();
        var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, new(cache, fixture.Session));
        using var pdf = new MemoryStream("%PDF-1.7 personal"u8.ToArray());
        await documents.AttachAsync(pdf, "My ticket.pdf");
        var list = CreateList(fixture, cache, documents);
        var previous = Connectivity.Current.NetworkAccess;
        try
        {
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await list.LoadCommand.ExecuteAsync(null);
            Assert.True(list.HasError);
            Assert.False(list.ShowEmptyState);
            Assert.IsType<LocalDocumentItemViewModel>(Assert.Single(list.DocumentGroups.First()));
            Assert.Equal(0, fixture.Bootstrap.RefreshRequests);
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            fixture.Bootstrap.Refresh = (_, _) =>
            {
                SetSchedule(fixture, item);
                return Task.FromResult(fixture.Bootstrap.Value);
            };
            await list.RefreshCommand.ExecuteAsync(null);
            Assert.False(list.HasError);
            Assert.Equal(1, fixture.Bootstrap.RefreshRequests);
            Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First()));
            var snapshot = fixture.Bootstrap.Value!;
            fixture.Bootstrap.Value = snapshot with { Schedule = snapshot.Schedule! with { TripId = Guid.NewGuid() } };
            await list.LoadCommand.ExecuteAsync(null);
            Assert.True(list.HasError);
            Assert.IsType<LocalDocumentItemViewModel>(Assert.Single(Assert.Single(list.DocumentGroups)));
        }
        finally { Connectivity.Current.NetworkAccess = previous; }
    }

    [Fact]
    public async Task Repeated_offline_preparation_reuses_files_but_replaces_or_removes_superseded_included_documents()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var user = fixture.Session.CurrentUserId!.Value;
        var trip = fixture.Session.CurrentTripId!.Value;
        var capabilities = new TravelerCapabilitiesDto(true, true, false, true, false);
        await fixture.Session.SaveAsync(new(user, "docs@example.test", "User", false, "token", trip,
            AccessMode: SessionAccessMode.Trip, Capabilities: capabilities));
        var item = MobileSyncFixture.Item("Overnight", 18) with { Type = ReservationType.Lodging };
        SetSchedule(fixture, item);
        var cache = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(cache, fixture.Session);
        var handler = new SyntheticDocumentHandler();
        using var client = new HttpClient(handler);
        var store = new TripDocumentStore(cache, fixture.Session, fixture.Api, links, client);
        var sync = new MobileSyncStateStore
        {
            CachedState = new(capabilities, DateTimeOffset.UtcNow.AddDays(1), trip, null, null, 2, 1, 7, 0, 0)
        };
        var service = new OfflineTripPreparationService(fixture.Session, fixture.Bootstrap, fixture.Api, cache, store, new(), sync);
        var file = new TravelDocumentDto(Guid.NewGuid(), TravelDocumentCategory.Other, "Check-in", "", "/first.pdf", 0);
        var docs = new TravelDocsDto(trip, "User", "Japan", item.Date, item.Date, null, [file], [file], []);
        fixture.Api.FetchDocuments = _ => Task.FromResult(ApiCallResult<TravelDocsDto>.Success(docs));
        using var personal = new MemoryStream("%PDF-1.7 personal"u8.ToArray());
        var own = await store.AttachAsync(personal, "My own.pdf");
        await links.SetAsync(new(item.Id, null, file.FileUrl, file.Title));
        Assert.True((await service.PrepareAsync()).IsComplete);
        var repeated = await service.PrepareAsync();
        Assert.True(repeated.IsComplete);
        Assert.Single(repeated.Resources, row => row.SourceUrl != null);
        Assert.Equal(["/first.pdf"], handler.Requests);
        Assert.True(await store.IsDownloadedAsync("/first.pdf"));

        var replacement = file with { FileUrl = "/replacement.pdf", Title = "New check-in" };
        docs = docs with { HotelDocuments = [], OtherDocuments = [replacement] };
        sync.CachedState = sync.CachedState with { DocumentsVersion = 8 };
        Assert.True((await service.PrepareAsync()).IsComplete);
        Assert.False(await store.IsDownloadedAsync("/first.pdf"));
        Assert.True(await store.IsDownloadedAsync("/replacement.pdf"));
        Assert.Equal("/replacement.pdf", (await links.GetAsync(item.Id))!.CuratedUrl);
        Assert.Equal(["/first.pdf", "/replacement.pdf"], handler.Requests);
        sync.CachedState = sync.CachedState with { DocumentsVersion = 9 };
        Assert.True((await service.PrepareAsync()).IsComplete);
        Assert.Equal(3, handler.Requests.Count);
        docs = docs with { OtherDocuments = [] };
        sync.CachedState = sync.CachedState with { DocumentsVersion = 10 };
        Assert.True((await service.PrepareAsync()).IsComplete);
        Assert.Null(await links.GetAsync(item.Id));
        Assert.False(await store.IsDownloadedAsync("/replacement.pdf"));
        Assert.Equal(own, Assert.Single(await store.ListAsync()));
        await Assert.ThrowsAsync<FileNotFoundException>(() => store.DownloadAsync("/first.pdf", "stale"));
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task A_list_denial_blocks_older_sync_and_cached_included_files_but_a_single_file_denial_does_not()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var user = fixture.Session.CurrentUserId!.Value;
        var trip = fixture.Session.CurrentTripId!.Value;
        var capabilities = new TravelerCapabilitiesDto(true, true, false, true, false, true);
        await fixture.Session.SaveAsync(new(user, "docs@example.test", "User", false, "token", trip,
            AccessMode: SessionAccessMode.Trip, Capabilities: capabilities));
        var item = MobileSyncFixture.Item("Train", 8) with { ConfirmationCode = "JK137" };
        SetSchedule(fixture, item);
        var cache = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(cache, fixture.Session);
        var handler = new SyntheticDocumentHandler();
        using var client = new HttpClient(handler);
        var store = new TripDocumentStore(cache, fixture.Session, fixture.Api, links, client);
        var file = new TravelDocumentDto(Guid.NewGuid(), TravelDocumentCategory.Other, "Train", "", "/train.pdf", 0);
        await store.UpdateIncludedAsync(new(trip, "User", "Japan", item.Date, item.Date, null, [], [file], []), new("5"), default);
        await store.DownloadAsync(file.FileUrl, file.Title);
        await links.SetAsync(new(item.Id, null, file.FileUrl, file.Title));
        handler.Status = HttpStatusCode.Forbidden;
        await Assert.ThrowsAsync<HttpRequestException>(() => store.DownloadAsync(file.FileUrl, file.Title));
        Assert.True(fixture.Session.HasCuratedDocs);
        var observed = fixture.Session.AccessDenials;
        var version = fixture.Session.ContextVersion;
        fixture.Api.FetchDocuments = _ => Task.FromResult(ApiCallResult<TravelDocsDto>.FromStatusCode(HttpStatusCode.Forbidden));
        var list = CreateList(fixture, cache, store);
        await list.LoadCommand.ExecuteAsync(null);
        Assert.False(fixture.Session.HasCuratedDocs);
        Assert.True(fixture.Session.CanCalculateRoutes);
        Assert.True(fixture.Session.HasKnownValidAccess);
        Assert.False(await store.IsDownloadedAsync(file.FileUrl));
        Assert.Empty(list.OtherDocuments);
        Assert.False(Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First())).HasDocument);
        Assert.Null(fixture.Session.TryApplySyncState(
            new(capabilities, DateTimeOffset.UtcNow.AddDays(1), trip, null, null, 2, 1, 5, 0, 0), version, observed));
        Assert.False(fixture.Session.HasCuratedDocs);
        await fixture.Session.SaveAsync(new(user, "docs@example.test", "User", false, "token2", Guid.NewGuid(),
            AccessMode: SessionAccessMode.Trip, Capabilities: capabilities));
        fixture.Session.DenyCuratedDocumentsIfCurrent(version);
        Assert.True(fixture.Session.HasCuratedDocs);
    }

    private sealed class SyntheticDocumentHandler : HttpMessageHandler
    {
        internal List<string> Requests { get; } = [];
        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new ByteArrayContent("%PDF-1.7 synthetic"u8.ToArray())
            });
        }
    }

    [Fact]
    public async Task Pending_failed_and_revoked_documents_are_never_announced_as_ready()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var user = fixture.Session.CurrentUserId!.Value;
        var trip = fixture.Session.CurrentTripId!.Value;
        await fixture.Session.SaveAsync(new(user, "docs@example.test", "User", false, "token", trip,
            AccessMode: SessionAccessMode.Trip, Capabilities: new(true, true, false, true, false)));
        var item = MobileSyncFixture.Item("Overnight", 18) with { Type = ReservationType.Lodging };
        SetSchedule(fixture, item);
        var cache = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(cache, fixture.Session);
        var store = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
        const string url = "/synthetic.pdf";
        await links.SetAsync(new(item.Id, null, url, "Check-in"));
        var doc = new TravelDocumentDto(Guid.NewGuid(), TravelDocumentCategory.Other, "Check-in", "", url, 0);
        await cache.SaveAsync($"mobile-docs-{trip}-{user}", new TravelDocsDto(trip, "User", "Japan", item.Date, item.Date, null, [], [doc], []));
        var previous = Connectivity.Current.NetworkAccess;
        try
        {
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            var list = CreateList(fixture, cache, store);
            await list.LoadCommand.ExecuteAsync(null);
            var row = Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First()));
            Assert.False(row.IsReady);
            Assert.Equal(LocalizationResourceManager.Instance["BookingPending"], row.Status);
            var included = Assert.Single(list.OtherDocuments);
            await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)included.DownloadCommand).ExecuteAsync(null);
            Assert.Equal(LocalizationResourceManager.Instance["BookingFailed"], included.Availability);
            var file = new LocalTripDocument(Guid.NewGuid(), "Check-in", ".pdf", 256, DateTimeOffset.UtcNow, url);
            await cache.SaveAsync($"personal-documents-{user:N}-{trip:N}", new List<LocalTripDocument> { file });
            await list.LoadCommand.ExecuteAsync(null);
            var broken = Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First()));
            Assert.False(broken.IsReady);
            Assert.Equal(LocalizationResourceManager.Instance["BookingFailed"], broken.Status);
            fixture.Session.ApplyCapabilities(new(true, true, false, false, false));
            list.CheckBookingAccess();
            Assert.Empty(list.OtherDocuments);
            Assert.Empty(await store.BookingDocumentsAsync(new HashSet<Guid> { item.Id }));
            Assert.False(await store.IsDownloadedAsync(url));
        }
        finally { Connectivity.Current.NetworkAccess = previous; }
    }

    [Fact]
    public async Task Reused_booking_list_and_open_detail_relabel_in_place_with_the_same_offline_document_and_note()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var previousNetwork = Connectivity.Current.NetworkAccess;
        var previousServices = MauiProgram.Services;
        var cache = new OfflineCacheService();
        var journal = new JournalStore(cache, fixture.Session, fixture.Api);
        using var services = new ServiceCollection().AddSingleton(journal).BuildServiceProvider();
        try
        {
            MauiProgram.Services = services;
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            resources.SetCulture("es");
            var item = MobileSyncFixture.Item("Cena · 錦", 19) with
            {
                Date = new(2025, 1, 10), Type = ReservationType.Event, City = "Kyoto",
                PlanningKind = ScheduleItemKind.ConfirmedReservation, ConfirmationCode = "R-10"
            };
            SetSchedule(fixture, item);
            var links = new ReservationDocumentLinkStore(cache, fixture.Session);
            var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
            using var pdf = new MemoryStream("%PDF-1.7 synthetic"u8.ToArray());
            var file = await documents.AttachAsync(pdf, "Mi reserva.pdf");
            await links.SetAsync(new(item.Id, file.Id, null, file.Title));
            var scope = journal.Scope();
            await journal.SaveAsync(scope, await journal.OpenActivityAsync(scope, item, default), "Entrada al lado del río");
            var list = CreateList(fixture, cache, documents);
            await list.LoadCommand.ExecuteAsync(null);
            var row = Assert.IsType<BookingRow>(Assert.Single(list.DocumentGroups.First()));
            var local = Assert.IsType<LocalDocumentItemViewModel>(Assert.Single(list.DocumentGroups.Last()));
            var originalDescription = local.Details;
            var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, cache, documents, links);
            detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = item });
            await detail.RefreshLinkedDocumentAsync();
            await detail.RefreshJournalAsync();
            Assert.Equal("Reserva confirmada", detail.BookingHeading);
            Assert.Equal("Anteriores", list.DocumentGroups.First().Name);
            Assert.Equal("Listo sin conexión", row.Status);
            Assert.Contains("enero", row.Subtitle);
            var changed = new List<string?>();
            detail.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            var listChanged = new List<string?>();
            list.PropertyChanged += (_, e) => listChanged.Add(e.PropertyName);
            var rowChanged = new List<string?>();
            row.PropertyChanged += (_, e) => rowChanged.Add(e.PropertyName);

            await Task.Run(() => resources.SetCulture("en-US"));
            list.RefreshLabels();
            detail.RefreshLabels();
            Assert.Contains(nameof(detail.BookingHeading), changed);
            Assert.Contains(nameof(detail.DocumentStatus), changed);
            Assert.Contains(nameof(detail.DateLabel), changed);
            Assert.Contains(nameof(list.OfflineNotice), listChanged);
            Assert.Contains(nameof(row.Subtitle), rowChanged);
            Assert.Contains(nameof(row.Status), rowChanged);
            Assert.Equal("Bookings", list.Title);
            Assert.Equal("Past", list.DocumentGroups.First().Name);
            Assert.Same(row, Assert.Single(list.DocumentGroups.First()));
            Assert.Contains("January 10", row.Subtitle);
            Assert.Equal("Ready offline", row.Status);
            Assert.Equal("Confirmed booking", detail.BookingHeading);
            Assert.Equal("Code: R-10", detail.ReservationReferenceLabel);
            Assert.Equal(row.Subtitle, detail.ReservationTimeLabel);
            Assert.Equal(row.Status, detail.DocumentStatus);
            Assert.Equal(file.Title, detail.LinkedDocumentTitle);
            Assert.NotEqual(originalDescription, local.Details);
            Assert.Equal("Cena · 錦", detail.ScheduleItem!.Title);
            Assert.Equal("Entrada al lado del río", detail.NotesText);
            Assert.True(journal.IsCurrent(scope));

            resources.SetCulture("es");
            list.RefreshLabels();
            detail.RefreshLabels();
            Assert.Equal("Reserva confirmada", detail.BookingHeading);
            Assert.Equal("Anteriores", list.DocumentGroups.First().Name);
            Assert.Equal("Entrada al lado del río", detail.NotesText);
            Assert.Equal(0, fixture.Api.DocumentRequests);
            Assert.Equal(0, fixture.Bootstrap.RefreshRequests);
        }
        finally
        {
            MauiProgram.Services = previousServices;
            Connectivity.Current.NetworkAccess = previousNetwork;
            resources.SetCulture(previous);
        }
    }

    [Fact]
    public async Task Booking_note_follows_the_app_language_without_overwriting_personal_text_or_reloading_offline()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var network = Connectivity.Current.NetworkAccess;
        try
        {
            resources.SetCulture("en-US");
            var item = MobileSyncFixture.Item("Cena", 19) with
            {
                Owner = ItineraryItemOwner.Traveler, PlanningKind = ScheduleItemKind.ConfirmedReservation,
                RecommendationId = null, Notes = "Mi mesa", CuratedNotes = "Show your booking"
            };
            SetSchedule(fixture, item);
            var cache = new OfflineCacheService();
            var links = new ReservationDocumentLinkStore(cache, fixture.Session);
            var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, cache,
                new(cache, fixture.Session, fixture.Api, links), links);
            detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = item });
            await detail.RefreshBookingNoteAsync(default);

            var count = 0;
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            fixture.Bootstrap.ReadCached = _ => Task.FromResult<OfflineCacheResult<MobileBootstrapDto>?>(null);
            var schedule = fixture.Bootstrap.Value!.Schedule!;
            var spanish = schedule with { Items = [item with { CuratedNotes = "Presentar la reserva" }] };
            var pending = new TaskCompletionSource<TripScheduleDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? requestedCulture = null;
            fixture.Api.ReadSchedule = _ =>
            {
                count++;
                requestedCulture = System.Globalization.CultureInfo.CurrentUICulture.Name;
                return pending.Task;
            };
            await Task.Run(() => resources.SetCulture("es"));
            var loading = detail.RefreshBookingNoteAsync(default);
            Assert.Equal("en-US", System.Globalization.CultureInfo.CurrentUICulture.Name);
            resources.SetCulture("en-US");
            pending.SetResult(spanish);
            await loading;
            Assert.Equal("Show your booking", detail.CuratedNotes);
            Assert.Equal("es", requestedCulture);

            await Task.Run(() => resources.SetCulture("es"));
            await detail.RefreshBookingNoteAsync(default);
            Assert.Equal("Presentar la reserva", detail.CuratedNotes);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            resources.SetCulture("en-US");
            await detail.RefreshBookingNoteAsync(default);
            Assert.Equal("Show your booking", detail.CuratedNotes);
            Assert.Equal(2, count);
            Assert.Same(item, detail.ScheduleItem);
            Assert.Equal("Mi mesa", detail.NotesText);
        }
        finally
        {
            resources.SetCulture(previous);
            Connectivity.Current.NetworkAccess = network;
        }
    }

    private static void SetSchedule(ItineraryEditorFixture fixture, ScheduleItemDto item) =>
        fixture.Bootstrap.Value = new(DateTimeOffset.UtcNow, new(Guid.NewGuid(), "Japan", "japon", "JP", "", ""),
            new(fixture.Session.CurrentUserId!.Value, "review@example.test", "Review", [], [], [], []), [], [],
            new(fixture.Session.CurrentTripId!.Value, "Review", "Japan", item.Date, item.Date, [item]));

    private static DocsViewModel CreateList(ItineraryEditorFixture fixture, OfflineCacheService cache, TripDocumentStore documents) =>
        new(fixture.Api, fixture.Session, cache, new(), new(), documents,
            new(documents, new(cache, fixture.Session), fixture.Session, new NoPicker()), fixture.Bootstrap);

    private sealed class NoPicker : ITripDocumentPicker
    {
        public Task<PickedTripDocument?> PickAsync(string title) => throw new InvalidOperationException();
    }
}
