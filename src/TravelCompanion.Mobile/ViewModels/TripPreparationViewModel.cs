using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class TripPreparationViewModel(
    AuthSessionService sessions,
    TravelCompanionApiClient api,
    MobileBootstrapStore bootstrap,
    OfflineCacheService cache,
    OfflineTripPreparationService offline,
    MobileSyncStateStore syncState,
    TripDocumentStore documents,
    TripPreparationOrganizerStore organizer,
    TripDocumentAttachmentService attachments,
    ProductAnalyticsTracker analytics) : ViewModelBase
{
    private readonly Guid? user = sessions.CurrentUserId;
    private readonly Guid? trip = sessions.CurrentTripId;
    private readonly long contextVersion = sessions.ContextVersion;
    public ObservableCollection<PreparationRow> Items { get; } = [];
    private string summary = "";
    public string Summary { get => summary; private set => SetProperty(ref summary, value); }
    private string offlineStatus = "";
    public string OfflineStatus { get => offlineStatus; private set => SetProperty(ref offlineStatus, value); }
    private bool canSave;
    public bool CanSave { get => canSave; private set => SetProperty(ref canSave, value); }
    private string importNotice = "";
    public string ImportNotice { get => importNotice; private set { SetProperty(ref importNotice, value); OnPropertyChanged(nameof(HasImportNotice)); } }
    public bool HasImportNotice => !string.IsNullOrWhiteSpace(ImportNotice);
    private bool legacyImported;
    private Task? legacyImport;
    internal Task LegacyImportCompletion => legacyImport ?? Task.CompletedTask;
    private CancellationTokenSource? legacyImportCancellation;
    public string Title => Text("PreparationTitle");
    public string FolderTitle => Text("KyotoFolderTitle");
    public string FolderDocumentsAction => Text("KyotoFolderAllDocuments");
    private TripScheduleDto? schedule;
    public string FolderSubtitle => schedule is null ? "" : FormatTripSubtitle(schedule, Destination);

    internal static string FormatTripSubtitle(TripScheduleDto schedule, string destination)
    {
        var cities = schedule.Items.OrderBy(item => item.Date).ThenBy(item => item.StartsAt)
            .SelectMany(item => new[] { item.City, item.TransferDestinationCity })
            .Where(city => !string.IsNullOrWhiteSpace(city)).Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        var place = cities.Count switch
        {
            1 => cities[0],
            2 => string.Format(Text("KyotoFolderCities"), cities[0], cities[1]),
            _ => destination
        };
        var culture = LocalizationResourceManager.Instance.CurrentCulture;
        var start = schedule.StartsOn;
        var end = schedule.EndsOn;
        var format = start == end ? "KyotoFolderDate"
            : start.Year == end.Year && start.Month == end.Month ? "KyotoFolderDateRange" : "KyotoFolderFullDates";
        var dates = string.Format(culture, Text(format), start, end);
        return string.IsNullOrWhiteSpace(place) ? dates : $"{place}   ·   {dates}";
    }
    private string destination = "";
    public string Destination { get => destination; private set => SetProperty(ref destination, value); }
    public string Introduction => Text("PreparationIntro");
    public string OfflineScope => Text("KyotoFolderScope");
    private string offlineHeading = "";
    public string OfflineHeading { get => offlineHeading; private set => SetProperty(ref offlineHeading, value); }
    public bool CanPrepareOffline => IsCurrent && sessions.HasKnownValidAccess && !sessions.IsFreeMapPreview;
    private bool hadCuratedDocuments = sessions.HasCuratedDocs;
    private bool couldPrepareOffline = sessions.HasKnownValidAccess && !sessions.IsFreeMapPreview;
    public string LocalNotice => Text("LocalDocumentsNotice");
    public string BackDescription => Text("PaywallBack");
    public string ReviewAction => Text("ReviewTrip");
    public string DocumentsAction => Text("PreparationDocuments");
    public string OfflineAction => Text("PreparationDownload");
    private string CacheKey => $"preparation-{user:N}-{trip:N}";
    private bool IsCurrent => sessions.HasSession && sessions.CurrentUserId == user && sessions.CurrentTripId == trip
        && sessions.ContextVersion == contextVersion;
    public static string Text(string key) => LocalizationResourceManager.Instance[key];

    [RelayCommand]
    private async Task LoadPreparationAsync()
    {
        await LoadAsync(ct => RefreshAsync(ct));
        if (IsCurrent && CanSave) _ = TrackPreparationAsync("trip_preparation_viewed", "preparation");
        // Legacy migration is optional network work; local actions are ready before it begins.
        if (!IsCurrent || !CanSave || legacyImported || legacyImport is { IsCompleted: false }
            || Connectivity.Current.NetworkAccess != NetworkAccess.Internet) return;
        legacyImportCancellation = new();
        legacyImport = ImportLegacyAsync(legacyImportCancellation.Token);
    }

    public void CancelLegacyImport() => legacyImportCancellation?.Cancel();

    internal void CheckOfflineAccess()
    {
        if (!IsCurrent) return;
        if (couldPrepareOffline != CanPrepareOffline)
        {
            couldPrepareOffline = CanPrepareOffline;
            OnPropertyChanged(nameof(CanPrepareOffline));
        }
        if (hadCuratedDocuments == sessions.HasCuratedDocs) return;
        // A pending download can contain a document title. Hide it immediately, even during a picker.
        OfflineStatus = "";
        OfflineHeading = Text("KyotoFolderOffline");
        if (IsBusy) return;
        hadCuratedDocuments = sessions.HasCuratedDocs;
        _ = LoadPreparationCommand.ExecuteAsync(null);
    }

    private async Task TrackPreparationAsync(string name, string source)
    {
        if (!IsCurrent) return;
        try { await analytics.TrackAsync(name, source, tripId: trip); }
        catch (Exception exception) { ClientDiagnostics.Record("preparation_analytics_failed", exception: exception); }
    }

    private async Task RefreshAsync(CancellationToken ct, bool downloadFailed = false)
    {
        CanSave = false;
        if (!IsCurrent || trip is null)
        {
            Items.Clear();
            schedule = null;
            Destination = "";
            OnPropertyChanged(nameof(FolderSubtitle));
            Summary = Text("PreparationNoSchedule");
            OfflineStatus = "";
            OfflineHeading = "";
            return;
        }
        var cachedLegacy = await cache.GetAsync<List<TripPreparationItemDto>>(CacheKey, cancellationToken: ct);
        if (!IsCurrent) return;
        var state = await organizer.GetAsync(ct);
        if (!IsCurrent) return;
        if (!state.LegacyImported && cachedLegacy is not null)
            state = await organizer.ImportLegacyOnceAsync(cachedLegacy.Value, ct);
        if (!IsCurrent) return;
        legacyImported = state.LegacyImported;
        var localDocuments = (await documents.ListAsync(ct)).Where(item => item.SourceUrl is null).ToList();
        if (!IsCurrent) return;
        var saved = await bootstrap.GetCachedAsync(cancellationToken: ct);
        if (!IsCurrent) return;
        schedule = saved?.Value.Schedule is { } current && current.TripId == trip ? current : null;
        Destination = schedule?.DestinationName ?? "";
        OnPropertyChanged(nameof(FolderSubtitle));
        Apply(state, localDocuments);
        var versions = await syncState.GetCachedStateAsync(ct);
        if (!IsCurrent) return;
        var manifest = await offline.GetAsync(ct);
        if (!IsCurrent) return;
        hadCuratedDocuments = sessions.HasCuratedDocs;
        var progress = TripPreparationProgress.Create(trip.Value, schedule, manifest, versions?.CatalogVersion,
            sessions.HasCuratedDocs ? versions?.DocumentsVersion : null);
        Summary = string.Format(Text("PreparationOrganizerSummary"), Items.Count(item => item.IsOrganized), Items.Count);
        var status = downloadFailed && progress.OfflineStatusKey != "OfflineIncomplete"
            ? Text("OfflineIncomplete")
            : TripPreparationProgress.DescribeOffline(trip.Value, schedule, manifest,
                versions?.CatalogVersion, sessions.HasCuratedDocs ? versions?.DocumentsVersion : null);
        OfflineHeading = Text(!downloadFailed && progress.OfflineStatusKey == "OfflineReady"
            ? "KyotoFolderAvailable" : "KyotoFolderOffline");
        OfflineStatus = progress.DownloadableResources == 0 ? status
            : status + "\n" + string.Format(Text("PreparationResources"), progress.DownloadedResources, progress.DownloadableResources);
        CanSave = IsCurrent;
        couldPrepareOffline = CanPrepareOffline;
        OnPropertyChanged(nameof(CanPrepareOffline));
    }

    private async Task ImportLegacyAsync(CancellationToken ct)
    {
        try
        {
            var token = await sessions.GetTokenAsync();
            if (token is null || !IsCurrent || trip is null) return;
            var latest = await api.GetPreparationAsync(token, trip.Value, ct);
            ct.ThrowIfCancellationRequested();
            if (!IsCurrent) return;
            if (latest is null) { ImportNotice = Text("PreparationLegacyUnavailable"); return; }
            var state = await organizer.ImportLegacyOnceAsync(latest, ct);
            if (!IsCurrent) return;
            legacyImported = state.LegacyImported;
            await cache.SaveAsync(CacheKey, latest, ct);
            if (!IsCurrent) return;
            // Read again: an attachment or manual decision may have finished during the request.
            var localDocuments = (await documents.ListAsync(ct)).Where(item => item.SourceUrl is null).ToList();
            state = await organizer.GetAsync(ct);
            if (!IsCurrent) return;
            Apply(state, localDocuments);
            Summary = string.Format(Text("PreparationOrganizerSummary"), Items.Count(item => item.IsOrganized), Items.Count);
            ImportNotice = "";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested || !IsCurrent) { }
        catch (Exception exception)
        {
            ClientDiagnostics.Record("preparation_legacy_import_failed", exception: exception);
            if (IsCurrent) ImportNotice = Text("PreparationLegacyUnavailable");
        }
        finally
        {
            legacyImportCancellation?.Dispose();
            legacyImportCancellation = null;
        }
    }

    private void Apply(PreparationOrganizerState state, IReadOnlyList<LocalTripDocument> localDocuments)
    {
        Items.Clear();
        foreach (var definition in TripPreparationCategoryCatalog.All)
        {
            var manual = state.Categories.Single(item => item.Key == definition.Key);
            var count = TripPreparationOrganizationPolicy.DocumentCount(definition.Category, localDocuments);
            var preview = count == 1
                ? localDocuments.First(doc => doc.Category == definition.Category).Title
                : count == 0 && manual.ManualState == PreparationManualState.Pending
                    ? AgendaPreview(definition.Category) : null;
            Items.Add(new PreparationRow(definition, manual, count, AttachItemCommand, ViewDocumentsCommand, MoreItemCommand)
                { Preview = preview });
        }
    }

    private string? AgendaPreview(LocalDocumentCategory category) => schedule?.Items
        .Where(item => category switch
        {
            LocalDocumentCategory.Transport => item.Type == ReservationType.Flight || !string.IsNullOrWhiteSpace(item.TransferDestinationCity),
            LocalDocumentCategory.Accommodation => item.Type == ReservationType.Lodging,
            LocalDocumentCategory.Reservations => item.Type == ReservationType.Event && item.IsConfirmedReservation
                && string.IsNullOrWhiteSpace(item.TransferDestinationCity),
            _ => false
        })
        .OrderBy(item => item.Date).ThenBy(item => item.StartsAt).FirstOrDefault()?.Title;

    [RelayCommand]
    private Task AttachItemAsync(PreparationRow? row) => LoadAsync(ct => AttachAsync(row, ct));

    private async Task AttachAsync(PreparationRow? row, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (row is null || !CanSave || !IsCurrent) return;
        LocalTripDocument? saved;
        try
        {
            saved = await attachments.PickAndAttachAsync(row.Category, row.Key,
                string.Format(Text("AttachDocumentToCategory"), row.Label), ct);
        }
        catch (IOException)
        {
            ErrorMessage = Text("DocumentError") + " " + Text("DocumentLimit");
            return;
        }
        if (saved is null || !IsCurrent) return;
        StatusMessage = string.Format(Text("DocumentSavedInCategory"), row.Label);
        SemanticScreenReader.Default.Announce(StatusMessage);
        await RefreshAsync(ct);
        _ = TrackPreparationAsync("trip_preparation_updated", "document_added");
    }

    [RelayCommand]
    private Task ViewDocumentsAsync(PreparationRow? row) => IsCurrent && row is not null
        ? Shell.Current.GoToAsync(nameof(DocsPage), new ShellNavigationQueryParameters { ["DocumentCategory"] = row!.Category }) : Task.CompletedTask;

    [RelayCommand]
    private Task MoreItemAsync(PreparationRow? row) => LoadAsync(async ct =>
    {
        if (row is null || !CanSave || !IsCurrent) return;
        var outside = Text("PreparationOutsideApp");
        var notNeeded = Text("PreparationNotNeeded");
        var pending = Text("PreparationPending");
        var selected = await Shell.Current.DisplayActionSheetAsync(row.Label, Text("CommonCancel"), null,
            outside, notNeeded, pending, row.AddAction, row.ViewDocumentsAction);
        if (!IsCurrent) return;
        ct.ThrowIfCancellationRequested();
        if (selected == row.AddAction) { await AttachAsync(row, ct); return; }
        if (selected == row.ViewDocumentsAction) { await ViewDocumentsAsync(row); return; }
        var state = selected == outside ? PreparationManualState.OutsideApp
            : selected == notNeeded ? PreparationManualState.NotNeeded
            : selected == pending ? PreparationManualState.Pending : (PreparationManualState?)null;
        if (!state.HasValue) return;
        await organizer.SetManualStateAsync(row.Key, state.Value, ct);
        await RefreshAsync(ct);
        _ = TrackPreparationAsync("trip_preparation_updated", "manual_state");
    });

    [RelayCommand] private Task ReviewAsync() => IsCurrent ? Shell.Current.GoToAsync(nameof(TripReviewPage)) : Task.CompletedTask;
    [RelayCommand] private Task DocumentsAsync() => IsCurrent ? Shell.Current.GoToAsync(nameof(DocsPage)) : Task.CompletedTask;
    [RelayCommand]
    private Task PrepareOfflineAsync() => LoadAsync(async ct =>
    {
        if (!IsCurrent) return;
        if (sessions.IsFreeMapPreview) { await PaywallNavigation.OpenAsync(PaywallEntryPoint.Offline); return; }
        if (!CanPrepareOffline) return;
        var failed = false;
        try { await offline.PrepareAsync(ct); }
        catch (Exception error) when (!ct.IsCancellationRequested && IsConnectionError(error)) { failed = true; }
        finally
        {
            if (IsCurrent && !ct.IsCancellationRequested) await RefreshAsync(ct, failed);
        }
    });
}

public sealed record PreparationRow(
    TripPreparationCategoryDefinition Definition,
    PreparationCategoryState State,
    int DocumentCount,
    IAsyncRelayCommand<PreparationRow> AttachCommand,
    IAsyncRelayCommand<PreparationRow> ViewCommand,
    IAsyncRelayCommand<PreparationRow> MoreCommand)
{
    public string Key => Definition.Key;
    public LocalDocumentCategory Category => Definition.Category;
    public string Label => TripPreparationViewModel.Text("Preparation_" + Key);
    public string FolderLabel => TripPreparationViewModel.Text(Category == LocalDocumentCategory.Reservations
        ? "KyotoFolderReservations" : "DocumentCategory_" + Category);
    public string FolderIcon => Category switch
    {
        LocalDocumentCategory.Transport => "kyoto_folder_transport.png",
        LocalDocumentCategory.Accommodation => "kyoto_folder_hotel.png",
        LocalDocumentCategory.Reservations => "kyoto_folder_reservations.png",
        _ => "kyoto_folder_docs.png"
    };
    public string? Preview { get; init; }
    public bool ShowAdd => Category == LocalDocumentCategory.TravelDocuments && !IsOrganized;
    public string FolderDetail => ShowAdd ? TripPreparationViewModel.Text("KyotoFolderAddFile")
        : string.IsNullOrWhiteSpace(Preview) ? StateText : Preview;
    public IAsyncRelayCommand<PreparationRow> RowCommand => ShowAdd ? MoreCommand : ViewCommand;
    public string RowDescription => ShowAdd ? MenuDescription : string.IsNullOrWhiteSpace(Preview)
        ? ViewDescription : $"{FolderLabel}. {FolderDetail}. {StateText}. {ViewDocumentsAction}";
    public IAsyncRelayCommand<PreparationRow> IconCommand => ShowAdd ? AttachCommand : MoreCommand;
    public string IconDescription => ShowAdd ? CardDescription : MenuDescription;
    public string IconSource => ShowAdd ? "kyoto_folder_add.png" : "kyoto_folder_options.png";
    public string Description => TripPreparationViewModel.Text("PreparationDescription_" + Definition.ResourceSuffix);
    public string AddAction => TripPreparationViewModel.Text("PreparationAdd_" + Definition.ResourceSuffix);
    public string CountText => DocumentCount == 1
        ? TripPreparationViewModel.Text("PreparationOneDocument")
        : string.Format(TripPreparationViewModel.Text("PreparationDocumentCount"), DocumentCount);
    public string StateText => DocumentCount > 0 ? CountText : State.ManualState switch
    {
        PreparationManualState.OutsideApp => TripPreparationViewModel.Text("PreparationOutsideAppStatus"),
        PreparationManualState.NotNeeded => TripPreparationViewModel.Text("PreparationNotNeededStatus"),
        _ => TripPreparationViewModel.Text("PreparationPendingStatus")
    };
    public bool HasDocuments => DocumentCount > 0;
    public bool IsOrganized => TripPreparationOrganizationPolicy.IsOrganized(State.ManualState, DocumentCount);
    public string CardDescription => $"{Label}. {StateText}. {AddAction}";
    public string ViewDescription => $"{Label}. {StateText}. {ViewDocumentsAction}";
    public string ViewDocumentsAction => TripPreparationViewModel.Text("PreparationViewDocuments");
    public string MenuDescription => string.Format(TripPreparationViewModel.Text("PreparationOptionsNamed"), Label);
}
