using System.Reflection;
using System.Runtime.CompilerServices;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class TravelChatCardLocalizationTests
{
    [Fact]
    public void Replacing_messages_and_closing_details_releases_cards_without_growing_the_culture_event()
    {
        var owner = new TravelChatViewModel(new(), new());
        var before = CultureSubscriberCount();
        var discarded = ReplaceAndCloseCards(owner);
        var afterReplacement = CultureSubscriberCount();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var afterCollection = CultureSubscriberCount();
        var alive = discarded.Count(reference => reference.TryGetTarget(out _));
        GC.KeepAlive(owner);
        Assert.True(before == afterReplacement && before == afterCollection && alive == 0,
            $"CultureChanged subscribers before/replaced/collected: {before}/{afterReplacement}/{afterCollection}. " +
            $"Discarded cards still alive: {alive}/{discarded.Length}.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<TravelChatCardViewModel>[] ReplaceAndCloseCards(TravelChatViewModel owner)
    {
        var references = new WeakReference<TravelChatCardViewModel>[64];
        var message = new TravelChatMessageViewModel("Initial", false);
        owner.Messages.Add(message);
        for (var index = 0; index < references.Length; index++)
        {
            var card = new TravelChatCardViewModel(Suggestion());
            references[index] = new(card);
            if (message.HasCards) Assert.True(message.ReplaceCard(message.Cards[0], card));
            else message.Cards.Add(card);
            owner.SetCardsForTest(card, card);
            owner.ProposalRows.Clear();
            owner.ProposalRows.Add(new(null, card, false, TimeOnly.MinValue));
        }
        owner.Messages[0] = new("Replacement", false);
        owner.ProposalRows.Clear();
        owner.SetCardsForTest(null);
        return references;
    }

    private static int CultureSubscriberCount()
    {
        var field = typeof(LocalizationResourceManager).GetField(nameof(LocalizationResourceManager.CultureChanged),
            BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        return (field.GetValue(LocalizationResourceManager.Instance) as Delegate)?.GetInvocationList().Length ?? 0;
    }

    [Fact]
    public async Task Language_changes_notify_each_current_card_once_and_preserve_period_and_selection()
    {
        var sessions = new AuthSessionService();
        var owner = new TravelChatViewModel(sessions, new());
        var resources = LocalizationResourceManager.Instance;
        var original = resources.CurrentCulture.Name;
        try
        {
            resources.SetCulture("en-US");
            await sessions.SaveAsync(new(Guid.NewGuid(), "a@example.invalid", "A", false, "token-a", Guid.NewGuid()));
            var previous = new TravelChatCardViewModel(Suggestion() with { Title = "Previous account" });
            owner.Messages.Add(new("A", false, [previous]));
            owner.SetCardsForTest(previous, previous);
            owner.ProposalRows.Add(new(null, previous, false, TimeOnly.MinValue));
            var previousChanges = 0;
            previous.PropertyChanged += (_, _) => previousChanges++;

            // Simulate the owner's cleared collections at the session boundary.
            owner.Messages.Clear();
            owner.ProposalRows.Clear();
            owner.SetCardsForTest(null);
            await sessions.SaveAsync(new(Guid.NewGuid(), "b@example.invalid", "B", false, "token-b", Guid.NewGuid()));

            // Several views can share one object, and distinct cards can represent the same recommendation.
            var dto = Suggestion();
            var shared = new TravelChatCardViewModel(dto);
            var message = new TravelChatCardViewModel(dto);
            var proposal = new TravelChatCardViewModel(dto);
            var row = new TravelChatCardViewModel(dto);
            var detail = new TravelChatCardViewModel(dto);
            owner.Messages.Add(new("B", false, [shared]));
            owner.Messages.Add(new("B", false, [message, shared]));
            owner.SetCardsForTest(detail, shared, proposal);
            owner.ProposalRows.Add(new(null, shared, false, TimeOnly.MinValue));
            owner.ProposalRows.Add(new(null, row, false, TimeOnly.MinValue));
            var cards = new[] { shared, message, proposal, row, detail };
            var notifications = new List<(TravelChatCardViewModel Card, string? Property, int Thread)>();
            foreach (var card in cards)
            {
                card.SelectedPeriodIndex = 2;
                card.PropertyChanged += (_, args) =>
                    notifications.Add((card, args.PropertyName, Environment.CurrentManagedThreadId));
            }

            foreach (var culture in new[] { "es", "en-US" })
            {
                var spanish = culture == "es";
                notifications.Clear();
                var caller = Environment.CurrentManagedThreadId;
                resources.SetCulture(culture);
                owner.RefreshCardLabels();

                Assert.Equal(0, previousChanges);
                Assert.Same(detail, owner.SelectedDetailCard);
                Assert.All(notifications, change => Assert.Equal(caller, change.Thread));
                foreach (var card in cards)
                {
                    var changes = notifications.Where(change => ReferenceEquals(change.Card, card)).ToList();
                    Assert.Single(changes, change => change.Property == nameof(card.PeriodLabel));
                    Assert.Single(changes, change => change.Property == nameof(card.PeriodOptions));
                    Assert.Single(changes, change => change.Property == nameof(card.SaveButtonText));
                    Assert.Single(changes, change => change.Property == nameof(card.DetailButtonText));
                    Assert.Equal(spanish ? "Momento del día" : "Time of day", card.PeriodLabel);
                    Assert.Equal(2, card.SelectedPeriodIndex);
                    Assert.Equal("afternoon", card.PeriodKey);
                    Assert.Equal(spanish ? "Tarde" : "Afternoon", card.PeriodOptions[card.SelectedPeriodIndex]);
                    Assert.Equal(spanish ? "Ver detalle" : "Details", card.DetailButtonText);
                }
            }
        }
        finally
        {
            sessions.Clear();
            resources.SetCulture(original);
        }
    }

    private static TravelCardDto Suggestion() => new("day_stop", "Museum", "Tokyo", null, "09:00", null,
        "medium", null, null, [], [], Guid.NewGuid().ToString(), null)
        { IsPeriodOnly = true, IsDayPlan = true, PeriodKey = "morning" };
}
