using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Odds;

/// <summary>
/// Exact attack-value distributions from an attack modifier deck, drawn without replacement (docs/architecture.md, engine "Math").
/// The rules are the game's own, found by running its rules code (docs/game-internals.md §7.3): the attack is
/// <c>(base + additions) × multipliers</c> and never below 0; with advantage both cards are used if either is rolling, otherwise the
/// better one; with disadvantage rolling cards are discarded and only a non-rolling card counts, otherwise the worse one.
/// </summary>
public sealed class ModifierDeckOddsTests
{
    private static ModifierCardKind Plus(int value, bool rolling = false) => new(new ModifierMath(ModifierOperation.Add, value), rolling);

    private static ModifierCardKind Times(int value) => new(new ModifierMath(ModifierOperation.Multiply, value), Rolling: false);

    private static DeckGroup Of(ModifierCardKind kind, int count = 1) => new(kind, count);

    private static AttackDistribution Attack(int baseAttack, AttackAdvantage advantage, params DeckGroup[] deck) =>
        ModifierDeckOdds.Attack(deck, baseAttack, advantage);

    [Fact]
    public void A_one_card_deck_is_certain()
    {
        var odds = Attack(3, AttackAdvantage.None, Of(Plus(1)));

        Assert.Equal(1.0, odds.ProbabilityOf(4), 12);
    }

    [Fact]
    public void Draws_each_card_with_its_share_of_the_deck()
    {
        var odds = Attack(4, AttackAdvantage.None, Of(Plus(0), 2), Of(Times(2)), Of(Times(0)));

        Assert.Equal(0.5, odds.ProbabilityOf(4), 12);
        Assert.Equal(0.25, odds.ProbabilityOf(8), 12);
        Assert.Equal(0.25, odds.ProbabilityOf(0), 12);
        Assert.Equal(4.0, odds.Expected, 12);
    }

    [Fact]
    public void Adds_rolling_cards_until_a_plain_card_ends_the_draw()
    {
        var odds = Attack(2, AttackAdvantage.None, Of(Plus(1, rolling: true)), Of(Plus(0)));

        Assert.Equal(0.5, odds.ProbabilityOf(3), 12);
        Assert.Equal(0.5, odds.ProbabilityOf(2), 12);
    }

    [Fact]
    public void A_null_card_zeroes_the_attack_even_after_rolling_cards()
    {
        var odds = Attack(5, AttackAdvantage.None, Of(Plus(2, rolling: true)), Of(Times(0)));

        Assert.Equal(1.0, odds.ProbabilityOf(0), 12);
    }

    [Fact]
    public void Never_goes_below_zero()
    {
        var odds = Attack(1, AttackAdvantage.None, Of(Plus(-2)));

        Assert.Equal(1.0, odds.ProbabilityOf(0), 12);
    }

    [Fact]
    public void Advantage_takes_the_better_of_two_cards_without_replacement()
    {
        var odds = Attack(3, AttackAdvantage.Advantage, Of(Plus(2)), Of(Plus(-2)));

        Assert.Equal(1.0, odds.ProbabilityOf(5), 12);
    }

    [Fact]
    public void Disadvantage_takes_the_worse_of_two_cards()
    {
        var odds = Attack(3, AttackAdvantage.Disadvantage, Of(Plus(2)), Of(Plus(-2)));

        Assert.Equal(1.0, odds.ProbabilityOf(1), 12);
    }

    [Fact]
    public void Advantage_with_a_single_card_left_uses_that_card()
    {
        var odds = Attack(3, AttackAdvantage.Advantage, Of(Plus(1)));

        Assert.Equal(1.0, odds.ProbabilityOf(4), 12);
    }

    [Fact]
    public void Advantage_on_a_mixed_deck_matches_hand_calculation()
    {
        // Deck {+0, +0, ×2, ×0}, base 4: 6 equally likely pairs.
        // (+0,+0)→4, 2×(+0,×2)→8, 2×(+0,×0)→4, (×2,×0)→8.
        var odds = Attack(4, AttackAdvantage.Advantage, Of(Plus(0), 2), Of(Times(2)), Of(Times(0)));

        Assert.Equal(3.0 / 6, odds.ProbabilityOf(4), 12);
        Assert.Equal(3.0 / 6, odds.ProbabilityOf(8), 12);
    }

    [Fact]
    public void Computes_the_chance_to_reach_a_target_value()
    {
        var odds = Attack(4, AttackAdvantage.None, Of(Plus(0), 2), Of(Times(2)), Of(Times(0)));

        Assert.Equal(1.0, odds.ProbabilityAtLeast(0), 12);
        Assert.Equal(0.75, odds.ProbabilityAtLeast(4), 12);
        Assert.Equal(0.25, odds.ProbabilityAtLeast(5), 12);
        Assert.Equal(0.0, odds.ProbabilityAtLeast(9), 12);
    }

    [Fact]
    public void Probabilities_sum_to_one_for_a_deck_with_rolling_cards_and_advantage()
    {
        var deck = new[]
        {
            Of(Plus(0), 6), Of(Plus(1), 5), Of(Plus(-1), 5), Of(Plus(2)), Of(Plus(-2)), Of(Times(2)), Of(Times(0)),
            Of(Plus(1, rolling: true), 3), Of(Plus(2, rolling: true), 2),
        };

        foreach (var advantage in Enum.GetValues<AttackAdvantage>())
            Assert.Equal(1.0, ModifierDeckOdds.Attack(deck, 3, advantage).Probabilities.Values.Sum(), 9);
    }

    [Fact]
    public void Merges_draw_orders_that_reach_the_same_state()
    {
        // Deck {+1 rolling, +2 rolling, +0}, base 2, hand-computed over the 6 orders.
        var odds = Attack(2, AttackAdvantage.None, Of(Plus(1, rolling: true)), Of(Plus(2, rolling: true)), Of(Plus(0)));

        Assert.Equal(1.0 / 3, odds.ProbabilityOf(2), 12);
        Assert.Equal(1.0 / 6, odds.ProbabilityOf(3), 12);
        Assert.Equal(1.0 / 6, odds.ProbabilityOf(4), 12);
        Assert.Equal(1.0 / 3, odds.ProbabilityOf(5), 12);
    }

    [Fact]
    public void Ends_the_draw_when_only_rolling_cards_remain()
    {
        var odds = Attack(2, AttackAdvantage.Advantage, Of(Plus(1, rolling: true), 2));

        Assert.Equal(1.0, odds.ProbabilityOf(4), 12);
    }

    [Fact]
    public void Multiplies_the_base_and_the_rolling_additions_drawn_with_it()
    {
        // The game builds "(3+1)*2". Drawn the other way round the x2 ends the draw: "(3)*2".
        var odds = Attack(3, AttackAdvantage.None, Of(Plus(1, rolling: true)), Of(Times(2)));

        Assert.Equal(0.5, odds.ProbabilityOf(8), 12);
        Assert.Equal(0.5, odds.ProbabilityOf(6), 12);
    }

    // The cases below were run through the game's own draw code and expression parser (attack 5).

    [Fact]
    public void Advantage_uses_both_cards_when_one_is_rolling()
    {
        var odds = Attack(5, AttackAdvantage.Advantage, Of(Plus(1, rolling: true)), Of(Plus(2)));

        Assert.Equal(1.0, odds.ProbabilityOf(8), 12);
    }

    [Fact]
    public void Advantage_keeps_drawing_while_both_drawn_cards_are_rolling_and_uses_them_all()
    {
        // {+1r, +1r, +2}: the first two are both rolling with probability 1/3 -> 5+1+1+2 = 9, otherwise one is rolling -> 5+1+2 = 8.
        var odds = Attack(5, AttackAdvantage.Advantage, Of(Plus(1, rolling: true), 2), Of(Plus(2)));

        Assert.Equal(1.0 / 3, odds.ProbabilityOf(9), 12);
        Assert.Equal(2.0 / 3, odds.ProbabilityOf(8), 12);
    }

    [Fact]
    public void Advantage_picks_the_higher_result_when_neither_card_is_rolling()
    {
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Advantage, Of(Plus(2)), Of(Plus(-1))).ProbabilityOf(7), 12);
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Advantage, Of(Times(2)), Of(Plus(2))).ProbabilityOf(10), 12);
    }

    [Fact]
    public void Disadvantage_discards_a_rolling_card_and_uses_the_other()
    {
        var odds = Attack(5, AttackAdvantage.Disadvantage, Of(Plus(1, rolling: true)), Of(Plus(-1)));

        Assert.Equal(1.0, odds.ProbabilityOf(4), 12);
    }

    [Fact]
    public void Disadvantage_with_two_rolling_cards_discards_them_and_uses_the_next_plain_card()
    {
        // {+1r, +1r, +2}: whichever way the first two fall, the only card that counts is the +2.
        var odds = Attack(5, AttackAdvantage.Disadvantage, Of(Plus(1, rolling: true), 2), Of(Plus(2)));

        Assert.Equal(1.0, odds.ProbabilityOf(7), 12);
    }

    [Fact]
    public void Disadvantage_picks_the_lower_result_when_neither_card_is_rolling()
    {
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Disadvantage, Of(Plus(2)), Of(Plus(-1))).ProbabilityOf(4), 12);
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Disadvantage, Of(Times(0)), Of(Plus(2))).ProbabilityOf(0), 12);
    }

    [Fact]
    public void Disadvantage_with_rolling_cards_counts_only_the_plain_card_that_ends_the_draw()
    {
        // Deck {+1r, +1r, +1r, +2, -1}, base 5, hand-counted over the 20 ordered pairs:
        // rolling+plain (12 pairs): the plain card counts, +2 or -1 equally (6 each); plain+plain (2): the lower, -1;
        // rolling+rolling (6): drawing goes on and the first plain card counts, +2 or -1 equally (3 each).
        // So 7 with 9/20 and 4 with 11/20. Counting the discarded rolling cards would give other values.
        var odds = Attack(5, AttackAdvantage.Disadvantage, Of(Plus(1, rolling: true), 3), Of(Plus(2)), Of(Plus(-1)));

        Assert.Equal(9.0 / 20, odds.ProbabilityOf(7), 12);
        Assert.Equal(11.0 / 20, odds.ProbabilityOf(4), 12);
        Assert.Equal(2, odds.Probabilities.Count);
    }

    [Fact]
    public void Disadvantage_with_only_rolling_cards_left_uses_none_of_them()
    {
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Disadvantage, Of(Plus(1, rolling: true), 2)).ProbabilityOf(5), 12);
    }

    [Fact]
    public void Advantage_with_a_rolling_card_and_a_null_card_zeroes_the_attack()
    {
        Assert.Equal(1.0, Attack(5, AttackAdvantage.Advantage, Of(Plus(1, rolling: true)), Of(Times(0))).ProbabilityOf(0), 12);
    }

    [Fact]
    public void A_rolling_multiplier_applies_to_the_base_and_the_additions_drawn_after_it()
    {
        var rollingTimesTwo = new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 2), Rolling: true);

        var odds = Attack(5, AttackAdvantage.None, Of(rollingTimesTwo), Of(Plus(1)));

        Assert.Equal(0.5, odds.ProbabilityOf(12), 12);
        Assert.Equal(0.5, odds.ProbabilityOf(6), 12);
    }

    [Fact]
    public void A_null_card_zeroes_the_whole_attack_even_with_a_rolling_addition()
    {
        Assert.Equal(1.0, Attack(5, AttackAdvantage.None, Of(Plus(1, rolling: true)), Of(Times(0))).ProbabilityOf(0), 12);
    }

    [Theory]
    [InlineData(AttackAdvantage.None)]
    [InlineData(AttackAdvantage.Advantage)]
    [InlineData(AttackAdvantage.Disadvantage)]
    public void Matches_a_simulation_of_the_procedure(AttackAdvantage advantage)
    {
        const int Runs = 300_000;
        var deck = new[] { Of(Plus(0), 4), Of(Plus(1), 2), Of(Plus(-1), 2), Of(Times(2)), Of(Times(0)), Of(Plus(1, rolling: true), 2), Of(Plus(2, rolling: true)) };
        var exact = ModifierDeckOdds.Attack(deck, 3, advantage);
        var samples = Simulate(deck, baseAttack: 3, advantage, Runs, seed: 12345);

        foreach (var (value, probability) in exact.Probabilities)
            Assert.InRange(samples.GetValueOrDefault(value) / (double)Runs, probability - 0.005, probability + 0.005);
        Assert.All(samples.Keys, value => Assert.True(exact.Probabilities.ContainsKey(value), $"simulated value {value} has no exact probability"));
    }

    [Fact]
    public void Disadvantage_with_rolling_cards_sums_to_one_and_never_beats_no_advantage()
    {
        var deck = new[] { Of(Plus(0), 3), Of(Plus(2), 2), Of(Plus(1, rolling: true), 2), Of(Times(0)) };

        var plain = ModifierDeckOdds.Attack(deck, 3, AttackAdvantage.None);
        var worse = ModifierDeckOdds.Attack(deck, 3, AttackAdvantage.Disadvantage);

        Assert.Equal(1.0, worse.Probabilities.Values.Sum(), 9);
        Assert.True(worse.Expected < plain.Expected);
    }

    [Fact]
    public void Stays_fast_for_a_full_deck_with_many_rolling_cards()
    {
        var deck = new[] { Of(Plus(0), 5), Of(Plus(1), 3), Of(Plus(-1), 3), Of(Times(2)), Of(Times(0)), Of(Plus(1, rolling: true), 5), Of(Plus(2, rolling: true), 3) };
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var odds = ModifierDeckOdds.Attack(deck, 3, AttackAdvantage.Advantage);

        Assert.Equal(1.0, odds.Probabilities.Values.Sum(), 9);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Fact]
    public void Rejects_negative_multipliers() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Attack(3, AttackAdvantage.None, Of(Times(-1))));

    [Fact]
    public void Rejects_an_empty_deck() =>
        Assert.Throws<ArgumentException>(() => Attack(3, AttackAdvantage.None));

    [Fact]
    public void Rejects_negative_counts_and_negative_attacks()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Attack(3, AttackAdvantage.None, Of(Plus(0), -1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Attack(-1, AttackAdvantage.None, Of(Plus(0))));
    }

    /// <summary>
    /// The procedure played out on shuffled decks. It encodes the same reading of the rules as the code under test, so it checks the
    /// enumeration and the weighting, not the rules: those are pinned by the hand-counted cases above and by the check against the
    /// game's real draw code in tools/rules-oracle.
    /// </summary>
    private static Dictionary<int, int> Simulate(DeckGroup[] deck, int baseAttack, AttackAdvantage advantage, int runs, int seed)
    {
        var random = new Random(seed);
        var cards = deck.SelectMany(g => Enumerable.Repeat(g.Kind, g.Count)).ToList();
        var results = new Dictionary<int, int>();
        for (var run = 0; run < runs; run++)
        {
            var pile = cards.OrderBy(_ => random.Next()).ToList();
            var value = Play(pile, baseAttack, advantage);
            results[value] = results.GetValueOrDefault(value) + 1;
        }
        return results;
    }

    private static int Play(List<ModifierCardKind> pile, int baseAttack, AttackAdvantage advantage)
    {
        if (advantage == AttackAdvantage.None || pile.Count < 2)
            return Evaluate(baseAttack, DrawUntilPlain(pile));

        var first = Take(pile);
        var second = Take(pile);
        if (advantage == AttackAdvantage.Advantage)
        {
            if (first.Rolling && second.Rolling)
                return Evaluate(baseAttack, new List<ModifierCardKind> { first, second }.Concat(DrawUntilPlain(pile)).ToList());
            if (first.Rolling || second.Rolling)
                return Evaluate(baseAttack, [first, second]);
            return Math.Max(0, Math.Max(Alone(baseAttack, first), Alone(baseAttack, second)));
        }
        if (first.Rolling && second.Rolling)
            return Evaluate(baseAttack, DrawUntilPlain(pile).Where(card => !card.Rolling).ToList());
        if (first.Rolling)
            return Evaluate(baseAttack, [second]);
        if (second.Rolling)
            return Evaluate(baseAttack, [first]);
        return Math.Max(0, Math.Min(Alone(baseAttack, first), Alone(baseAttack, second)));
    }

    private static ModifierCardKind Take(List<ModifierCardKind> pile)
    {
        var card = pile[0];
        pile.RemoveAt(0);
        return card;
    }

    private static List<ModifierCardKind> DrawUntilPlain(List<ModifierCardKind> pile)
    {
        var drawn = new List<ModifierCardKind>();
        while (pile.Count > 0)
        {
            var card = Take(pile);
            drawn.Add(card);
            if (!card.Rolling)
                break;
        }
        return drawn;
    }

    /// <summary>The game's expression: (base + additions) x multipliers, never below 0.</summary>
    private static int Evaluate(int baseAttack, List<ModifierCardKind> used)
    {
        var add = used.Where(card => card.Math.Operation == ModifierOperation.Add).Sum(card => card.Math.Value);
        var multiplier = used.Where(card => card.Math.Operation == ModifierOperation.Multiply).Aggregate(1, (product, card) => product * card.Math.Value);
        return Math.Max(0, (baseAttack + add) * multiplier);
    }

    private static int Alone(int baseAttack, ModifierCardKind card) =>
        card.Math.Operation == ModifierOperation.Add ? baseAttack + card.Math.Value : baseAttack * card.Math.Value;
}
