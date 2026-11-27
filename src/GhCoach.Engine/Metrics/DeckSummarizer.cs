using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Metrics;

/// <summary>The average attack and the chance of dealing 0 for one base attack, from the cards left in the deck.</summary>
public readonly record struct OddsPoint(double Average, double ChanceOfZero);

public sealed record OddsRow(int BaseAttack, OddsPoint Normal, OddsPoint Advantage, OddsPoint Disadvantage);

/// <param name="CardsLeft">Every card in the draw pile, known or not.</param>
/// <param name="DoubleLeft">Cards that double the attack (the ×2 card and blessings).</param>
/// <param name="NullLeft">Cards that null the attack (the ×0 card and curses).</param>
/// <param name="ShufflePending">A card that reshuffles the deck at the end of the round is in the discard pile.</param>
/// <param name="UnknownCards">Cards whose name isn't in the rules data (left out of the odds).</param>
/// <param name="AfterReshuffle">The draw pile is empty, so everything here describes the deck as it will be after the reshuffle.</param>
/// <param name="Odds">One row per requested base attack; empty when no card in the deck is known.</param>
public sealed record DeckSummary(
    int CardsLeft,
    int DoubleLeft,
    int NullLeft,
    int Bless,
    int Curse,
    bool ShufflePending,
    int UnknownCards,
    bool AfterReshuffle,
    ImmutableArray<OddsRow> Odds);

/// <summary>Turns a character's modifier deck (card names with counts) into what the Deck tile shows, using exact odds.</summary>
public static class DeckSummarizer
{
    public static DeckSummary Summarize(LiveModifierDeck deck, IReadOnlyDictionary<string, AttackModifierCard> cards, IEnumerable<int> baseAttacks)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(baseAttacks);

        var (pile, afterReshuffle) = DrawPile(deck, cards);

        var groups = new List<DeckGroup>();
        int doubles = 0, nulls = 0, bless = 0, curse = 0, unknown = 0;
        foreach (var (name, count) in pile.Where(pair => pair.Value > 0))
        {
            if (!cards.TryGetValue(name, out var card))
            {
                unknown += count;
                continue;
            }
            groups.Add(new DeckGroup(ModifierCardKind.From(card), count));
            doubles += card.MathModifier == new ModifierMath(ModifierOperation.Multiply, 2) ? count : 0;
            nulls += card.IsNull ? count : 0;
            bless += card.IsBless ? count : 0;
            curse += card.IsCurse ? count : 0;
        }

        var shufflePending = deck.Discarded.Any(pair => pair.Value > 0 && cards.TryGetValue(pair.Key, out var card) && card.Shuffle);
        var odds = groups.Count == 0 ? [] : baseAttacks.Select(baseAttack => Row(groups, baseAttack)).ToImmutableArray();
        return new DeckSummary(pile.Values.Sum(), doubles, nulls, bless, curse, shufflePending, unknown, afterReshuffle, odds);
    }

    /// <summary>
    /// The cards the next draw comes from, as exact odds groups; cards whose name isn't in the rules data are left out.
    /// Empty when no card is known.
    /// </summary>
    public static ImmutableArray<DeckGroup> DrawGroups(LiveModifierDeck deck, IReadOnlyDictionary<string, AttackModifierCard> cards)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(cards);
        var (pile, _) = DrawPile(deck, cards);
        return [.. pile.Where(pair => pair.Value > 0 && cards.ContainsKey(pair.Key)).Select(pair => new DeckGroup(ModifierCardKind.From(cards[pair.Key]), pair.Value))];
    }

    /// <summary>With nothing left to draw the game reshuffles the discard pile, dropping blessings and curses that were drawn.</summary>
    private static (ImmutableDictionary<string, int> Pile, bool AfterReshuffle) DrawPile(LiveModifierDeck deck, IReadOnlyDictionary<string, AttackModifierCard> cards)
    {
        var afterReshuffle = deck.Available.Values.Sum() == 0 && deck.Discarded.Values.Sum() > 0;
        var pile = afterReshuffle
            ? deck.Discarded.Where(pair => !IsBlessingOrCurse(cards, pair.Key)).ToImmutableDictionary()
            : deck.Available;
        return (pile, afterReshuffle);
    }

    private static bool IsBlessingOrCurse(IReadOnlyDictionary<string, AttackModifierCard> cards, string name) =>
        cards.TryGetValue(name, out var card) && (card.IsBless || card.IsCurse);

    private static OddsRow Row(List<DeckGroup> groups, int baseAttack) =>
        new(
            baseAttack,
            Point(groups, baseAttack, AttackAdvantage.None),
            Point(groups, baseAttack, AttackAdvantage.Advantage),
            Point(groups, baseAttack, AttackAdvantage.Disadvantage));

    private static OddsPoint Point(List<DeckGroup> groups, int baseAttack, AttackAdvantage advantage)
    {
        var distribution = ModifierDeckOdds.Attack(groups, baseAttack, advantage);
        return new OddsPoint(distribution.Expected, distribution.ProbabilityOf(0));
    }
}
