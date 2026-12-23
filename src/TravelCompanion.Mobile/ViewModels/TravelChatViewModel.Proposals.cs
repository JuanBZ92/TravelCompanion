using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class TravelChatViewModel
{
    private string _assistantSurface = "home";
    private int _assistantSurfaceVersion;
    private readonly Stack<string> _assistantHistory = new();
    private bool _proposalIsQuickSearch;
    private string _proposalMessage = string.Empty;
    private TravelChatCardViewModel? _selectedDetailCard;
    private readonly List<TravelChatCardViewModel> _proposalCards = [];
    private Guid? _proposalTripId;
    private int? _proposalRevision;
    private Guid? _pendingProposalSaveRecommendationId;

    public ObservableCollection<AssistantProposalRow> ProposalRows { get; } = [];
    public bool ShowAssistantHome => _assistantSurface == "home";
    public bool ShowAssistantSearch => _assistantSurface == "search";
    public bool ShowAssistantProposal => _assistantSurface == "proposal";
    public bool ShowAssistantConversation => _assistantSurface == "conversation";
    public bool HasProposalRows => ProposalRows.Count > 0;
    public string ProposalMessage => _proposalMessage;
    public TravelChatCardViewModel? SelectedDetailCard
    {
        get => _selectedDetailCard;
        private set
        {
            if (SetProperty(ref _selectedDetailCard, value)) OnPropertyChanged(nameof(HasSelectedDetailCard));
        }
    }
    public bool HasSelectedDetailCard => SelectedDetailCard is not null;

    private void SetAssistantSurface(string surface, bool remember = true)
    {
        if (surface == "conversation") LeaveFreeTime();
        else ReleaseNearbyDraft();
        if (_assistantSurface == surface) return;
        if (remember) _assistantHistory.Push(_assistantSurface);
        _assistantSurface = surface;
        _assistantSurfaceVersion++;
        OnPropertyChanged(nameof(ShowAssistantHome));
        OnPropertyChanged(nameof(ShowAssistantSearch));
        OnPropertyChanged(nameof(ShowAssistantProposal));
        OnPropertyChanged(nameof(ShowAssistantConversation));
    }

    private void RestoreAssistantSearch()
    {
        if (_assistantHistory.TryPeek(out var previous) && previous == "search") _assistantHistory.Pop();
        SetAssistantSurface("search", remember: false);
    }

    private void ClearAssistantProposal()
    {
        ProposalRows.Clear();
        _proposalCards.Clear();
        _proposalMessage = string.Empty;
        _proposalIsQuickSearch = false;
        _proposalTripId = null;
        _proposalRevision = null;
        _pendingProposalSaveRecommendationId = null;
        SelectedDetailCard = null;
        OnPropertyChanged(nameof(HasProposalRows));
        OnPropertyChanged(nameof(ProposalMessage));
    }

    private async Task ShowAssistantProposalAsync(IReadOnlyList<TravelChatCardViewModel> cards,
        string message, bool isQuickSearch = false, AssistantRequestScope? operation = null)
    {
        operation?.Verify();
        StatusMessage = null;
        ProposalRows.Clear();
        _proposalCards.Clear();
        _proposalCards.AddRange(cards);
        _proposalTripId = null;
        _proposalRevision = null;
        _pendingProposalSaveRecommendationId = null;
        _proposalIsQuickSearch = isQuickSearch;
        _proposalMessage = message;
        OnPropertyChanged(nameof(ProposalMessage));
        await RefreshAssistantProposalAsync(operation);
        operation?.Verify();
        if (IsFreeTimeSearch && !CanUseFreeTime) { LeaveFreeTime(); return; }
        SetAssistantSurface("proposal", remember: false);
        if (cards.Count > 0)
            await analytics.TrackAsync("proposal_previewed", "assistant", tripId: sessionService.CurrentTripId);
        operation?.Verify();
    }

    public async Task RefreshAssistantProposalAsync(AssistantRequestScope? operation = null)
    {
        RefreshFreeTimeAccess();
        if (string.IsNullOrWhiteSpace(_proposalMessage)
            || !ShowAssistantProposal && !ShowAssistantConversation
                && !(IsFreeTimeSearch && ShowAssistantSearch && operation is not null)) return;
        var contextVersion = sessionService.ContextVersion;
        var pageVersion = _assistantPageOperationVersion;
        var date = DateOnly.FromDateTime(PlanningDate);
        var cached = await bootstrapStore.GetCachedAsync();
        RefreshFreeTimeAccess();
        operation?.Verify();
        if (contextVersion != sessionService.ContextVersion || pageVersion != _assistantPageOperationVersion
            || date != DateOnly.FromDateTime(PlanningDate)) return;
        var schedule = cached?.Value.Schedule;
        if (schedule is null || schedule.TripId != sessionService.CurrentTripId)
        {
            ErrorMessage = Resource("AssistantProposalNeedsRefresh");
            return;
        }
        var savedThroughEditor = _pendingProposalSaveRecommendationId is { } pendingId
            && schedule.Items.Any(item => item.RecommendationId == pendingId
                && item.Date == DateOnly.FromDateTime(PlanningDate));
        if (!savedThroughEditor && _proposalTripId == schedule.TripId && _proposalRevision.HasValue
            && schedule.Revision != _proposalRevision.Value && _proposalCards.Any(card => !card.IsSaved))
        {
            ErrorMessage = Resource("AssistantProposalNeedsRefresh");
            return;
        }
        _proposalTripId = schedule.TripId;
        _proposalRevision = schedule.Revision;
        _pendingProposalSaveRecommendationId = null;
        ProposalRows.Clear();
        var rows = _proposalIsQuickSearch
            ? AssistantDayProposalBuilder.BuildQuickSearch(schedule.Items, _proposalCards, date,
                preserveOptionPositions: IsFreeTimeSearch)
            : AssistantDayProposalBuilder.Build(schedule.Items, _proposalCards, date);
        foreach (var row in rows) ProposalRows.Add(row);
        OnPropertyChanged(nameof(HasProposalRows));
    }

    public async Task OpenProposalRowAsync(AssistantProposalRow? row)
    {
        RefreshFreeTimeAccess();
        if (row is null || !ShowAssistantProposal || !ProposalRows.Contains(row)) return;
        if (row.Suggestion is { } card) { SelectedDetailCard = card; return; }
        if (row.SavedItem is { } item)
            await Shell.Current.GoToAsync(nameof(ScheduleItemDetailPage),
                new Dictionary<string, object> { ["ScheduleItem"] = item });
    }

    public void OpenAssistantCard(TravelChatCardViewModel? card)
    {
        RefreshFreeTimeAccess();
        if (card is null || Messages.Any(message => message.Cards.Contains(card))) SelectedDetailCard = card;
    }

    [RelayCommand]
    private void CloseAssistantCard()
    {
        SelectedDetailCard = null;
        // A period choice is local until Save; refresh its label without regenerating ideas.
        var rows = ProposalRows.ToArray();
        ProposalRows.Clear();
        foreach (var row in rows) ProposalRows.Add(row);
    }
}
