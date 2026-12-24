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
    [Theory]
    [InlineData("es", "Crear reserva", "Añadir documento")]
    [InlineData("en-US", "Create booking", "Add document")]
    public async Task Bookings_plus_opens_the_same_editor_and_returns_to_the_list(string culture, string create, string attach)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var resources = LocalizationResourceManager.Instance;
        var previous = resources.CurrentCulture.Name;
        var network = Connectivity.Current.NetworkAccess;
        try
        {
            resources.SetCulture(culture);
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            var cache = new OfflineCacheService();
            var links = new ReservationDocumentLinkStore(cache, fixture.Session);
            var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
            var list = CreateList(fixture, cache, documents);
            var day = fixture.Setup.ArrivalDate!.Value.AddDays(1);
            list.SetCategory(null, day);
            Shell.Current.SelectAction = (_, buttons) =>
            {
                Assert.Equal([create, attach], buttons);
                return Task.FromResult(create);
            };
            await list.AddToBookingsCommand.ExecuteAsync(null);
            var open = Assert.Single(Shell.Current.Navigations);
            Assert.Equal(nameof(ItineraryItemEditorPage), open.Route);
            Assert.Equal(true, open.Parameters["NewReservation"]);
            Assert.Equal(day, open.Parameters["Date"]);
            var editor = fixture.Editor;
            await editor.InitializeReservationAsync(day);
            Assert.False(editor.CanToggleReservation);
            Assert.True(editor.IsPersonalReservation && editor.UseExactTime);
            Assert.Equal(day, DateOnly.FromDateTime(editor.Date));
            editor.TitleText = "Dinner";
            editor.Time = new(20, 15, 0);
            editor.ConfirmationCode = " TEST-1 ";
            await editor.SaveCommand.ExecuteAsync(null);
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.False(editor.HasError, editor.ErrorMessage);
            var write = Assert.Single(fixture.Writes);
            Assert.True(write.Request.IsPersonalReservation);
            Assert.Equal("TEST-1", write.Request.ConfirmationCode);
            Assert.Equal("night", write.Request.PeriodKey);
            Assert.Equal("..", Shell.Current.Navigations.Last().Route);
            SetSchedule(fixture, fixture.Saved!);
            Connectivity.Current.NetworkAccess = NetworkAccess.None;
            await list.LoadCommand.ExecuteAsync(null);
            var row = Assert.Single(list.DocumentGroups.SelectMany(group => group).OfType<BookingRow>());
            Assert.Equal(fixture.Saved!.Id, row.Item.Id);
            Assert.Equal("TEST-1", row.Item.ConfirmationCode);
            await list.AddToBookingsCommand.ExecuteAsync(null);
            Assert.Equal(resources["RequiresConnection"], list.ErrorMessage);
            Assert.Equal(2, Shell.Current.Navigations.Count);
        }
        finally { resources.SetCulture(previous); Connectivity.Current.NetworkAccess = network; }
    }

    [Fact]
    public async Task Reopening_after_losing_the_create_response_reuses_the_booking_key()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var date = fixture.Setup.ArrivalDate!.Value;
        var attempts = new List<string>();
        var confirmed = MobileSyncFixture.Item("Dinner", 20) with { Date = date, Owner = ItineraryItemOwner.Traveler,
            PlanningKind = ScheduleItemKind.TravelerReservation, ConfirmationCode = "R-1" };
        fixture.Api.SaveItinerary = (_, request) =>
        {
            attempts.Add(request.IdempotencyKey);
            if (attempts.Count == 1)
            {
                fixture.Setup = fixture.Setup with { Revision = 2 };
                throw new HttpRequestException("Acknowledgement lost.");
            }
            return Task.FromResult<ItineraryItemMutationResponse?>(new(true, "", 2, confirmed) { CreationRevision = 2 });
        };
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var editor = fixture.NewEditor();
            await editor.InitializeReservationAsync(date);
            editor.TitleText = confirmed.Title;
            editor.ConfirmationCode = confirmed.ConfirmationCode;
            editor.Time = new(20, 0, 0);
            await editor.SaveCommand.ExecuteAsync(null);
            Assert.Equal(attempt == 0, editor.HasError);
        }
        Assert.Equal(2, attempts.Count);
        Assert.NotEmpty(attempts[0]);
        Assert.Equal(attempts[0], attempts[1]);
        Assert.Equal("..", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task An_exact_time_is_independent_from_marking_and_unmarking_the_event()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var editor = fixture.Editor;
        await editor.InitializeManualAsync(fixture.Setup.ArrivalDate!.Value, "morning");
        editor.TitleText = "Visit";
        editor.UseExactTime = true;
        editor.Time = new(10, 0, 0);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Null(Assert.Single(fixture.Writes).Request.IsPersonalReservation);
        var original = fixture.Saved!;
        Assert.False(ReservationPresentation.IsBooking(original));
        var edit = fixture.NewEditor();
        await edit.InitializeExistingAsync(original);
        Assert.True(edit.CanToggleReservation);
        edit.IsPersonalReservation = true;
        edit.ConfirmationCode = "AI-PLAN";
        await edit.SaveCommand.ExecuteAsync(null);
        Assert.True(edit.HasError);
        Assert.Single(fixture.Writes);
        edit.ConfirmationCode = "";
        await edit.SaveCommand.ExecuteAsync(null);
        Assert.True(ReservationPresentation.IsBooking(fixture.Saved!));
        var unmark = fixture.NewEditor();
        await unmark.InitializeExistingAsync(fixture.Saved!);
        Assert.True(unmark.IsPersonalReservation);
        unmark.ConfirmationCode = "REMOVED";
        unmark.IsPersonalReservation = false;
        await unmark.SaveCommand.ExecuteAsync(null);
        Assert.Equal(3, fixture.Writes.Count);
        Assert.All(fixture.Writes.Skip(1), write => Assert.Equal(original.Id, write.Id));
        Assert.False(fixture.Writes.Last().Request.IsPersonalReservation);
        Assert.Null(fixture.Writes.Last().Request.ConfirmationCode);
        Assert.False(ReservationPresentation.IsBooking(fixture.Saved!));
    }

    [Theory]
    [InlineData("success")]
    [InlineData("cancel")]
    [InlineData("failure")]
    [InlineData("switch-trip")]
    public async Task Receipt_is_local_optional_and_never_resubmits_or_crosses_trips(string mode)
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var cache = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(cache, fixture.Session);
        var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
        var picker = new ReceiptPicker(async () =>
        {
            if (mode == "switch-trip")
                await fixture.Session.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Test", false, "local",
                    Guid.NewGuid(), AccessMode: SessionAccessMode.Builder));
            if (mode == "failure") throw new IOException();
            return mode == "cancel" ? null : new PickedTripDocument("receipt.pdf",
                () => Task.FromResult<Stream>(new MemoryStream("%PDF-1.7 synthetic"u8.ToArray())));
        });
        var editor = fixture.NewEditor(attachments: new(documents, new(cache, fixture.Session), fixture.Session, picker), links: links);
        await editor.InitializeReservationAsync(null);
        editor.TitleText = "Dinner";
        editor.AttachReceipt = true;
        await editor.SaveCommand.ExecuteAsync(null);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Single(fixture.Writes);
        Assert.Equal(1, picker.Count);
        Assert.True(fixture.Saved!.IsConfirmedReservation);
        var link = await links.GetAsync(fixture.Saved.Id);
        if (mode == "success")
            Assert.Equal(Assert.Single(await documents.ListAsync()).Id, link!.LocalDocumentId);
        else
        {
            Assert.Null(link);
            Assert.Empty(await documents.ListAsync());
        }
        if (mode == "switch-trip") Assert.Empty(Shell.Current.Navigations);
    }

    private sealed class ReceiptPicker(Func<Task<PickedTripDocument?>> pick) : ITripDocumentPicker
    {
        public int Count { get; private set; }
        public Task<PickedTripDocument?> PickAsync(string title) { Count++; return pick(); }
    }

    [Fact]
    public async Task Free_booking_requires_a_catalog_selection_and_uses_only_the_editable_dates()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        await fixture.Session.SaveAsync(new(fixture.Session.CurrentUserId!.Value, "free@example.test", "Test", false, "local",
            fixture.Setup.TripId, AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.FreePreview,
            Capabilities: new(false, false, true, false, false)));
        var editor = fixture.Editor;
        await editor.InitializeReservationAsync(fixture.Setup.DepartureDate);
        Assert.False(editor.ShowTitleInput);
        Assert.Equal(fixture.Setup.ArrivalDate!.Value, DateOnly.FromDateTime(editor.Date));
        Assert.Equal(fixture.Setup.ArrivalDate.Value.AddDays(2), DateOnly.FromDateTime(editor.MaximumDate));
        editor.TitleText = "Manual";
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.True(editor.HasError);
        Assert.Empty(fixture.Writes);
        var suggestion = new PlaceSuggestionDto("local", "Test", "Tokyo", "YUKU", Guid.NewGuid());
        editor.PlaceSuggestions.Add(suggestion);
        await editor.SelectPlaceAsync(suggestion);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.False(editor.HasError, editor.ErrorMessage);
        Assert.Equal(suggestion.RecommendationId, Assert.Single(fixture.Writes).Request.RecommendationId);
    }

    [Fact]
    public async Task Protected_booking_or_changed_trip_cannot_be_edited_by_the_traveler()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var item = MobileSyncFixture.Item("Protected", 9) with { Date = fixture.Setup.ArrivalDate!.Value,
            Owner = ItineraryItemOwner.Traveler, PlanningKind = ScheduleItemKind.ConfirmedReservation };
        await fixture.Editor.InitializeExistingAsync(item);
        Assert.False(fixture.Editor.CanToggleReservation);
        await fixture.Editor.SaveCommand.ExecuteAsync(null);
        var editor = fixture.NewEditor();
        await editor.InitializeReservationAsync(null);
        editor.TitleText = "My visit";
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Test", false, "token",
            Guid.NewGuid(), AccessMode: SessionAccessMode.Builder));
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Empty(fixture.Writes);
    }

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
        EnableJournal(fixture);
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

    private static void EnableJournal(ItineraryEditorFixture fixture) =>
        fixture.Session.ApplySyncState(new(new(true, true, true, false, false), DateTimeOffset.UtcNow.AddMinutes(20),
            fixture.Setup.TripId, null, null, 1, 1, 1, 1, 1, Features: new(Journal: true)));

    [Fact]
    public async Task Stay_without_check_in_time_keeps_both_dates_and_expenses_when_journal_is_hidden()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        var item = MobileSyncFixture.Item("Hotel", 15) with
        {
            Type = ReservationType.Lodging, Date = new(2027, 5, 14), EndsOn = new(2027, 5, 17), EndsAt = null,
            PlanningKind = ScheduleItemKind.TravelerReservation, TimePrecision = ItineraryTimePrecision.PeriodOnly
        };
        var cache = new OfflineCacheService();
        var links = new ReservationDocumentLinkStore(cache, fixture.Session);
        var documents = new TripDocumentStore(cache, fixture.Session, fixture.Api, links);
        var detail = new ScheduleItemDetailViewModel(fixture.Api, fixture.Session, fixture.Bootstrap, cache, documents, links);
        detail.ApplyQueryAttributes(new Dictionary<string, object> { ["ScheduleItem"] = item });
        Assert.True(detail.IsStay);
        Assert.False(detail.ShowDayAndTime);
        Assert.Contains("14", detail.ReservationTimeLabel);
        Assert.Contains("17", detail.ReservationTimeLabel);
        Assert.DoesNotContain("15:00", detail.ReservationTimeLabel);
        Assert.False(detail.CanAddMemory);
        await detail.OpenJournalCommand.ExecuteAsync(null);
        Assert.Empty(Shell.Current.Navigation.Modals);
        Assert.True(detail.CanAddExpense);
        Assert.Equal(item.Id, detail.ExpenseActivity!.Id);
        Assert.Equal(ExpenseCategory.Accommodation, detail.ExpenseActivity.Category);
    }

    [Fact]
    public async Task Reused_booking_list_and_open_detail_relabel_in_place_with_the_same_offline_document_and_note()
    {
        using var fixture = await ItineraryEditorFixture.CreateAsync();
        EnableJournal(fixture);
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
