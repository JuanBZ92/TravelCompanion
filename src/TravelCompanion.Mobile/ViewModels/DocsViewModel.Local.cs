using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Services;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class DocsViewModel
{
    public LocalDocumentCategory? SelectedCategory { get; private set; }
    private DateOnly? _initialDate;
    public void SetCategory(LocalDocumentCategory? category, DateOnly? initialDate = null)
    {
        _initialDate = initialDate;
        SelectedCategory = category;
        OnPropertyChanged(nameof(AddActionText));
        Title = category.HasValue ? CategoryName(category.Value) : Text("BookingTitle");
        StatusMessage = null;
        LocalDocumentGroups.Clear();
        NotifySectionsChanged();
    }
    public ObservableCollection<LocalDocumentGroupViewModel> LocalDocumentGroups { get; } = [];
    public string CopyCodeText => Text("CopyConfirmationCode");
    public bool ShowLocalNotice => sessionService.CurrentTripId.HasValue;
    public bool CanAttachDocument => documentStore.CanAttach;
    public string LocalDocumentsNotice => Text("LocalDocumentsNotice");
    public string AddDocumentText => Text("AddDocument");
    private bool CanCreateBooking => SelectedCategory is null && CanReadBookings && sessionService.CanEditItinerary
        && !sessionService.MustChangePassword && !sessionService.RequiresTripSetup && sessionService.CurrentTripId.HasValue;
    public string AddActionText => CanCreateBooking ? Text("BookingAddAction") : AddDocumentText;
    public string DocumentLimitText => Text("DocumentLimit");

    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    private static string CategoryName(LocalDocumentCategory category) => Text("DocumentCategory_" + category);

    private async Task RefreshLocalDocumentsAsync(CancellationToken ct)
    {
        var user = sessionService.CurrentUserId;
        var trip = sessionService.CurrentTripId;
        var contextVersion = sessionService.ContextVersion;
        var selectedCategory = SelectedCategory;
        if (!sessionService.HasSession || !user.HasValue || !trip.HasValue)
        {
            LocalDocumentGroups.Clear();
            RebuildDocumentGroups();
            return;
        }
        var documents = await documentStore.ListAsync(ct);
        if (!IsCurrentDocumentContext(contextVersion, user, trip) || selectedCategory != SelectedCategory) return;
        LocalDocumentGroups.Clear();
        var personal = LocalDocumentPolicy.PersonalDocuments(documents, SelectedCategory).ToList();
        StatusMessage = null;
        foreach (var category in Enum.GetValues<LocalDocumentCategory>())
        {
            if (SelectedCategory.HasValue && SelectedCategory.Value != category) continue;
            var rows = personal.Where(item => (item.Category ?? LocalDocumentCategory.Other) == category)
                .Select(item => new LocalDocumentItemViewModel(item, documentStore,
                    async () =>
                    {
                        if (!IsCurrentDocumentContext(contextVersion, user, trip)) return;
                        await RefreshLocalDocumentsAsync(default);
                        await RefreshBookingsAsync(default);
                    }, SelectCategoryAsync)).ToList();
            if (rows.Count > 0) LocalDocumentGroups.Add(new(category, rows));
        }
        RebuildDocumentGroups();
    }

    private async Task<LocalDocumentCategory?> SelectCategoryAsync(LocalDocumentCategory? current = null)
    {
        var categories = Enum.GetValues<LocalDocumentCategory>();
        var labels = categories.Select(CategoryName).ToArray();
        var selected = await Shell.Current.DisplayActionSheetAsync(
            Text("ChooseDocumentCategory"), Text("CommonCancel"), null, labels);
        var index = Array.IndexOf(labels, selected);
        return index < 0 ? null : categories[index];
    }

    private async Task AttachToCategoryAsync(LocalDocumentCategory category, CancellationToken ct)
    {
        var version = sessionService.ContextVersion;
        var user = sessionService.CurrentUserId;
        var trip = sessionService.CurrentTripId;
        var key = TripPreparationCategoryCatalog.PreparationKey(category);
        var saved = await attachmentService.PickAndAttachAsync(category, key,
            string.Format(Text("AttachDocumentToCategory"), CategoryName(category)), ct);
        if (saved is null || !IsCurrentDocumentContext(version, user, trip)) return;
        await RefreshLocalDocumentsAsync(ct);
        if (!IsCurrentDocumentContext(version, user, trip)) return;
        StatusMessage = string.Format(Text("DocumentSavedInCategory"), CategoryName(category));
        SemanticScreenReader.Default.Announce(StatusMessage);
    }

    private async Task RefreshDocumentAvailabilityAsync(CancellationToken ct)
    {
        foreach (var document in HotelDocuments.Concat(OtherDocuments).ToList()) await document.RefreshAsync(ct);
    }

    [RelayCommand]
    private async Task AddToBookingsAsync()
    {
        if (!CanAttachDocument || IsBusy) return;
        if (!CanCreateBooking)
        {
            await AttachDocumentCommand.ExecuteAsync(null);
            return;
        }
        var version = sessionService.ContextVersion;
        var user = sessionService.CurrentUserId;
        var trip = sessionService.CurrentTripId;
        var create = Text("BookingCreate");
        var attach = AddDocumentText;
        var choice = await Shell.Current.DisplayActionSheetAsync(Title, Text("CommonCancel"), null, create, attach);
        if (!IsCurrentDocumentContext(version, user, trip) || SelectedCategory.HasValue) return;
        if (choice == attach) await AttachDocumentCommand.ExecuteAsync(null);
        else if (choice == create && CanCreateBooking)
        {
            if (IsOffline)
            {
                ErrorMessage = Text("RequiresConnection");
                return;
            }
            var query = new ShellNavigationQueryParameters { ["NewReservation"] = true };
            if (_initialDate is { } date) query["Date"] = date;
            await Shell.Current.GoToAsync(nameof(Pages.ItineraryItemEditorPage), query);
        }
    }

    [RelayCommand]
    private Task AttachDocumentAsync() => base.LoadAsync(async ct =>
    {
        if (!CanAttachDocument) return;
        var version = sessionService.ContextVersion;
        var user = sessionService.CurrentUserId;
        var trip = sessionService.CurrentTripId;
        var category = SelectedCategory ?? await SelectCategoryAsync();
        ct.ThrowIfCancellationRequested();
        if (!category.HasValue || !IsCurrentDocumentContext(version, user, trip)) return;
        try { await AttachToCategoryAsync(category.Value, ct); }
        catch (IOException) { ErrorMessage = Text("DocumentError") + " " + Text("DocumentLimit"); }
    });
}

public sealed record LocalDocumentGroupViewModel(LocalDocumentCategory Category, IReadOnlyList<LocalDocumentItemViewModel> Documents)
{
    public string Name => LocalizationResourceManager.Instance["DocumentCategory_" + Category];
}

public sealed class LocalDocumentItemViewModel : ObservableObject
{
    private readonly LocalTripDocument _document;
    public LocalDocumentItemViewModel(LocalTripDocument document, TripDocumentStore store, Func<Task> refresh,
        Func<LocalDocumentCategory?, Task<LocalDocumentCategory?>> chooseCategory)
    {
        Title = document.Title;
        _document = document;
        OpenCommand = new AsyncRelayCommand(() => ExecuteAsync(() => store.OpenAsync(document.Id)));
        RenameCommand = new AsyncRelayCommand(() => ExecuteAsync(async () =>
        {
            var name = await Shell.Current.DisplayPromptAsync(Text("RenameDocument"), Text("DocumentRenamePrompt"),
                "OK", Text("CommonCancel"), initialValue: document.Title, maxLength: 120);
            if (string.IsNullOrWhiteSpace(name)) return;
            await store.RenameAsync(document.Id, name); await refresh();
        }));
        MoveCommand = new AsyncRelayCommand(() => ExecuteAsync(async () =>
        {
            var category = await chooseCategory(document.Category ?? LocalDocumentCategory.Other);
            if (!category.HasValue || category == document.Category) return;
            await store.SetCategoryAsync(document.Id, category.Value); await refresh();
        }));
        DeleteCommand = new AsyncRelayCommand(() => ExecuteAsync(async () =>
        {
            if (!await Shell.Current.DisplayAlertAsync(Text("DeleteLocalCopy"), document.Title,
                Text("DeleteLocalCopy"), Text("CommonCancel"))) return;
            await store.DeleteAsync(document.Id); await refresh();
        }));
        MoreCommand = new AsyncRelayCommand(() => ExecuteAsync(async () =>
        {
            var choice = await Shell.Current.DisplayActionSheetAsync(document.Title, Text("CommonCancel"), null,
                RenameText, MoveText, DeleteText);
            if (choice == RenameText) await RenameCommand.ExecuteAsync(null);
            else if (choice == MoveText) await MoveCommand.ExecuteAsync(null);
            else if (choice == DeleteText) await DeleteCommand.ExecuteAsync(null);
        }));
    }
    public string Title { get; }
    public string Details => string.Create(LocalizationResourceManager.Instance.CurrentCulture,
        $"{CategoryName(_document.Category ?? LocalDocumentCategory.Other)} · {_document.Extension.TrimStart('.').ToUpperInvariant()} · {_document.Size / 1024d:N0} KB");
    internal void RefreshLabels()
    {
        OnPropertyChanged(nameof(Details));
        OnPropertyChanged(nameof(OpenDescription));
        OnPropertyChanged(nameof(MoreDescription));
    }
    public string OpenDescription => string.Format(Text("OpenDocumentNamed"), Title);
    public string MoreDescription => string.Format(Text("DocumentActionsNamed"), Title);
    public IAsyncRelayCommand MoreCommand { get; }
    public string RenameText => Text("RenameDocument");
    public string MoveText => Text("MoveDocumentCategory");
    public string DeleteText => Text("DeleteLocalCopy");
    public IAsyncRelayCommand OpenCommand { get; }
    public IAsyncRelayCommand RenameCommand { get; }
    public IAsyncRelayCommand MoveCommand { get; }
    public IAsyncRelayCommand DeleteCommand { get; }
    private static string Text(string key) => LocalizationResourceManager.Instance[key];
    private static string CategoryName(LocalDocumentCategory category) => Text("DocumentCategory_" + category);
    private static async Task ExecuteAsync(Func<Task> action)
    {
        try { await action(); }
        catch { await Shell.Current.DisplayAlertAsync(Text("LocalDocuments"), Text("DocumentUnavailable"), "OK"); }
    }
}
