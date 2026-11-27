using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Metrics;

/// <summary>What the Deck tile shows: card counts and exact attack odds from a character's remaining modifier deck (docs/phase-1-plan.md §4.1).</summary>
public sealed class DeckSummarizerTests
{
    private static AttackModifierCard Card(string name, ModifierOperation operation, int value, bool shuffle = false, bool bless = false, bool curse = false, bool rolling = false) =>
        new(name, new ModifierMath(operation, value), shuffle, rolling, bless, curse, AddTarget: false, YMapping.Empty);

    private static readonly ImmutableDictionary<string, AttackModifierCard> Cards = new[]
    {
        Card("P0", ModifierOperation.Add, 0),
        Card("P2", ModifierOperation.Add, 2),
        Card("M1", ModifierOperation.Add, -1),
        Card("X2", ModifierOperation.Multiply, 2, shuffle: true),
        Card("X0", ModifierOperation.Multiply, 0, shuffle: true),
        Card("Bless", ModifierOperation.Multiply, 2, bless: true),
        Card("Curse", ModifierOperation.Multiply, 0, curse: true),
    }.ToImmutableDictionary(card => card.Name);

    private static LiveModifierDeck Deck(object[] available, object[]? discarded = null) =>
        new(ToCounts(available), ToCounts(discarded ?? []));

    private static ImmutableDictionary<string, int> ToCounts(object[] pairs) =>
        Enumerable.Range(0, pairs.Length / 2).ToImmutableDictionary(i => (string)pairs[i * 2], i => (int)pairs[i * 2 + 1]);

    private static DeckSummary Summarize(LiveModifierDeck deck, params int[] bases) => DeckSummarizer.Summarize(deck, Cards, bases);

    [Fact]
    public void Counts_the_cards_left_the_doubles_the_nulls_and_blessings_and_curses()
    {
        var summary = Summarize(Deck(["P0", 4, "P2", 2, "X2", 1, "X0", 1, "Bless", 2, "Curse", 1]), 3);

        Assert.Equal(11, summary.CardsLeft);
        Assert.Equal(3, summary.DoubleLeft); // the x2 card and two blessings (a blessing is a x2)
        Assert.Equal(2, summary.NullLeft); // the x0 card and the curse
        Assert.Equal((2, 1), (summary.Bless, summary.Curse));
        Assert.Equal(0, summary.UnknownCards);
        Assert.False(summary.AfterReshuffle);
    }

    [Fact]
    public void Says_a_shuffle_is_pending_when_a_shuffle_card_is_in_the_discard()
    {
        Assert.True(Summarize(Deck(["P0", 3], ["X2", 1]), 3).ShufflePending);
        Assert.False(Summarize(Deck(["P0", 3], ["P2", 1]), 3).ShufflePending);
        Assert.False(Summarize(Deck(["P0", 3]), 3).ShufflePending);
    }

    [Fact]
    public void Computes_exact_average_and_chance_of_zero_for_each_way_of_drawing()
    {
        // Deck {+0, +2}, base 3: a normal attack is 3 or 5 (average 4); advantage draws both and takes 5; disadvantage takes 3.
        var row = Summarize(Deck(["P0", 1, "P2", 1]), 3).Odds.Single();

        Assert.Equal(3, row.BaseAttack);
        Assert.Equal(4.0, row.Normal.Average, 12);
        Assert.Equal(5.0, row.Advantage.Average, 12);
        Assert.Equal(3.0, row.Disadvantage.Average, 12);
        Assert.Equal(0.0, row.Normal.ChanceOfZero, 12);
    }

    [Fact]
    public void Reports_the_chance_of_a_miss_when_a_null_card_is_in_the_deck()
    {
        var row = Summarize(Deck(["X0", 1, "P0", 1]), 3).Odds.Single();

        Assert.Equal(0.5, row.Normal.ChanceOfZero, 12);
        Assert.Equal(1.5, row.Normal.Average, 12);
        Assert.Equal(0.0, row.Advantage.ChanceOfZero, 12); // both drawn, the better one counts
        Assert.Equal(1.0, row.Disadvantage.ChanceOfZero, 12);
    }

    [Fact]
    public void Gives_one_row_per_base_attack_in_the_order_asked()
    {
        var odds = Summarize(Deck(["P0", 5, "P2", 5, "M1", 5]), 1, 2, 3, 4, 5, 6).Odds;

        Assert.Equal([1, 2, 3, 4, 5, 6], odds.Select(row => row.BaseAttack));
        Assert.All(odds, row => Assert.True(row.Advantage.Average >= row.Normal.Average && row.Normal.Average >= row.Disadvantage.Average));
    }

    [Fact]
    public void Leaves_unknown_cards_out_of_the_odds_and_counts_them()
    {
        var summary = Summarize(Deck(["P0", 1, "P2", 1, "NewCard", 3]), 3);

        Assert.Equal(3, summary.UnknownCards);
        Assert.Equal(5, summary.CardsLeft); // every card in the deck, known or not
        Assert.Equal(4.0, summary.Odds.Single().Normal.Average, 12);
    }

    [Fact]
    public void Shows_the_deck_after_the_reshuffle_when_the_draw_pile_is_empty_without_blessings_and_curses()
    {
        var summary = Summarize(Deck([], ["P0", 3, "P2", 2, "Bless", 1, "Curse", 1]), 3);

        Assert.True(summary.AfterReshuffle);
        Assert.Equal(5, summary.CardsLeft);
        Assert.Equal((0, 0), (summary.Bless, summary.Curse));
    }

    [Fact]
    public void Has_no_odds_when_no_known_card_is_left()
    {
        var summary = Summarize(Deck(["Mystery", 2]), 3);

        Assert.Empty(summary.Odds);
        Assert.Equal(2, summary.UnknownCards);
    }

    [Fact]
    public void Has_no_odds_for_a_completely_empty_deck()
    {
        var summary = Summarize(Deck([], []), 3);

        Assert.Empty(summary.Odds);
        Assert.Equal(0, summary.CardsLeft);
    }

    [Fact]
    public void Rejects_missing_arguments()
    {
        Assert.Throws<ArgumentNullException>(() => DeckSummarizer.Summarize(null!, Cards, [3]));
        Assert.Throws<ArgumentNullException>(() => DeckSummarizer.Summarize(Deck(["P0", 1]), null!, [3]));
        Assert.Throws<ArgumentNullException>(() => DeckSummarizer.Summarize(Deck(["P0", 1]), Cards, null!));
    }
}
