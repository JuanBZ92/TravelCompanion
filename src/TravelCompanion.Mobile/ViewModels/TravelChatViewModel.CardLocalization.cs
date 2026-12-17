namespace TravelCompanion.Mobile.ViewModels;

public sealed partial class TravelChatViewModel
{
    private HashSet<TravelChatCardViewModel> ActiveCards()
    {
        // A suggestion can also be the open detail and occur in several messages or rows.
        var cards = new HashSet<TravelChatCardViewModel>(_proposalCards, ReferenceEqualityComparer.Instance);
        foreach (var message in Messages) cards.UnionWith(message.Cards);
        foreach (var row in ProposalRows)
            if (row.Suggestion is { } suggestion) cards.Add(suggestion);
        if (SelectedDetailCard is { } detail) cards.Add(detail);
        return cards;
    }

    internal void RefreshCardLabels()
    {
        foreach (var card in ActiveCards()) card.RefreshLocalizedLabels();
    }
}
