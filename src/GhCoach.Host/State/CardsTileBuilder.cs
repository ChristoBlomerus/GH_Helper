using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// The Cards tile: every card each character holds, both halves priced (docs/phase-3-plan.md, P3-M2). The stamina cost uses the
/// same hand and discard counts as the Pace tile, so the two never disagree about what losing a card costs.
/// </summary>
internal static class CardsTileBuilder
{
    private const int ValueDigits = 3;

    /// <param name="players">The live players with their row ID and display name, in the tiles' member order.</param>
    public static CardsTile Build(LiveState? live, RulesDatabase? rules, RulesState rulesState, IEnumerable<(string Id, string Name, LivePlayer Player)> players)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (live is null)
            return new CardsTile("no-live", []);
        if (rules is null)
            return new CardsTile(rulesState.ToUnavailableWire(), []);
        return new CardsTile("ok", [.. players.Select(entry => Character(rules, entry.Id, entry.Name, entry.Player))]);
    }

    private static CharacterCards Character(RulesDatabase rules, string id, string name, LivePlayer player)
    {
        if (player.ModifierDeck is not { } modifierDeck)
            return new CharacterCards(id, name, Hidden: true, DeckKnown: false, UnknownCards: 0, [], player.IsMine);

        var deck = DeckSummarizer.DrawGroups(modifierDeck, rules.Modifiers);
        var hand = Math.Max(0, player.HandCount);
        var discard = Math.Max(0, player.DiscardCount) + Math.Max(0, player.RoundCount); // this round's cards are discarded when the round ends
        // Every card the character has, by where it is (§4d D6): the cards that can still be played this round, then those that cannot.
        var held = Pile(player.RoundCards, RoundPile)
            .Concat(Pile(player.HandCards, HandPile))
            .Concat(Pile(player.DiscardCards, DiscardPile))
            .Concat(Pile(player.ActiveCards, BoardPile))
            .Concat(Pile(player.LostCards, LostPile));

        var rows = new List<CardRow>();
        var unknown = 0;
        foreach (var (cardId, pile) in held)
        {
            if (!rules.AbilityCards.TryGetValue(cardId, out var card))
            {
                unknown++;
                continue;
            }
            var value = CardValues.Of(card, deck, hand, discard);
            rows.Add(new CardRow(card.Id, CardName(rules, card), card.Initiative, pile == RoundPile, Half(value.Top, card.TopPile), Half(value.Bottom, card.BottomPile), pile));
        }
        return new CharacterCards(id, name, Hidden: false, DeckKnown: !deck.IsDefaultOrEmpty, unknown, [.. rows], player.IsMine);
    }

    private const string RoundPile = "round";
    private const string HandPile = "hand";
    private const string DiscardPile = "discard";
    private const string BoardPile = "board";
    private const string LostPile = "lost";

    private static IEnumerable<(int CardId, string Pile)> Pile(IEnumerable<int> ids, string pile) => ids.Order().Select(cardId => (cardId, pile));

    internal static string CardName(RulesDatabase rules, AbilityCard card) => CardNames.Of(rules, card);

    private static HalfRow Half(HalfValue value, CardPile pile) =>
        new(
            Math.Round(value.Damage, ValueDigits),
            Math.Round(value.Heal, ValueDigits),
            Math.Round(value.Shield, ValueDigits),
            Math.Round(value.Retaliate, ValueDigits),
            value.Move,
            value.LostTurns,
            PileName(pile),
            value.Unpriced);

    /// <summary>The word the protocol uses for where a half's card goes.</summary>
    internal static string PileName(CardPile pile) => pile switch
    {
        CardPile.Lost => "lost",
        CardPile.PermanentlyLost => "permanently-lost",
        _ => "discard",
    };
}
