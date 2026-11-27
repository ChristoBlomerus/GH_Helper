using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Odds;

public enum AttackAdvantage
{
    None,
    Advantage,
    Disadvantage,
}

/// <summary>What a card does to an attack: its math, and whether the draw continues after it (a rolling card).</summary>
public readonly record struct ModifierCardKind(ModifierMath Math, bool Rolling)
{
    public static ModifierCardKind From(AttackModifierCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new(card.MathModifier, card.Rolling);
    }
}

/// <summary>A number of identical cards in a deck.</summary>
public readonly record struct DeckGroup(ModifierCardKind Kind, int Count);

/// <summary>The exact distribution of a final attack value.</summary>
public sealed record AttackDistribution(ImmutableSortedDictionary<int, double> Probabilities)
{
    public double Expected => Probabilities.Sum(pair => pair.Key * pair.Value);

    public double ProbabilityOf(int value) => Probabilities.GetValueOrDefault(value);

    /// <summary>The chance of dealing at least <paramref name="value"/>: use it for P(kill) against a target's remaining health.</summary>
    public double ProbabilityAtLeast(int value) => Probabilities.Where(pair => pair.Key >= value).Sum(pair => pair.Value);
}

/// <summary>
/// Exact attack-value odds from the cards still in an attack modifier deck, drawn without replacement.
/// </summary>
/// <remarks>
/// The rules are the game's own, taken from its draw code and confirmed by running it (docs/game-internals.md §7.3), default rules:
/// <list type="bullet">
/// <item>The attack is <c>(base + every addition drawn) × every multiplier drawn</c>, and never below 0. A ×0 card makes it 0.</item>
/// <item>No advantage: draw cards until a non-rolling one; all of them count.</item>
/// <item>Advantage: draw two. If either is rolling, both count (and while both drawn are rolling, drawing continues until a non-rolling
/// card, all of them counting). If neither is rolling, the one giving the higher result counts.</item>
/// <item>Disadvantage: draw two. A rolling card is discarded: if one is rolling the other counts; if both are, drawing continues and only
/// the first non-rolling card counts. If neither is rolling, the one giving the lower result counts.</item>
/// </list>
/// Not modelled: a reshuffle when the deck runs out (the draw simply ends with what was counted so far; with disadvantage and only rolling cards left that is the base attack), "additional effect" tie-breaks (they never change the
/// number), the Frosthaven rolling house rule, and listeners on the target that adjust the draw.
/// </remarks>
public static class ModifierDeckOdds
{
    /// <exception cref="ArgumentException">The deck has no cards.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A count or the base attack is negative.</exception>
    public static AttackDistribution Attack(IEnumerable<DeckGroup> deck, int baseAttack, AttackAdvantage advantage)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentOutOfRangeException.ThrowIfNegative(baseAttack);
        var groups = deck.ToImmutableArray();
        foreach (var group in groups)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(group.Count, "Count");
            if (group.Kind.Math is { Operation: ModifierOperation.Multiply, Value: < 0 })
                throw new ArgumentOutOfRangeException(nameof(deck), "A multiplier can't be negative.");
        }
        var counts = groups.Select(group => group.Count).ToImmutableArray();
        var total = counts.Sum();
        if (total == 0)
            throw new ArgumentException("The deck has no cards.", nameof(deck));

        var result = new Dictionary<int, double>();
        if (advantage == AttackAdvantage.None || total < 2)
        {
            AddChain(result, 1.0, groups, counts, baseAttack, additions: 0, multiplier: 1, countRolling: true);
            return new AttackDistribution(result.ToImmutableSortedDictionary());
        }

        for (var i = 0; i < groups.Length; i++)
        {
            if (counts[i] == 0)
                continue;
            var afterFirst = counts.SetItem(i, counts[i] - 1);
            var firstChance = (double)counts[i] / total;
            for (var j = 0; j < groups.Length; j++)
            {
                if (afterFirst[j] == 0)
                    continue;
                var chance = firstChance * afterFirst[j] / (total - 1);
                var afterSecond = afterFirst.SetItem(j, afterFirst[j] - 1);
                ResolvePair(result, chance, groups, afterSecond, baseAttack, groups[i].Kind, groups[j].Kind, advantage);
            }
        }
        return new AttackDistribution(result.ToImmutableSortedDictionary());
    }

    /// <summary>What the game does once two cards have been drawn for an advantage or disadvantage attack.</summary>
    private static void ResolvePair(
        Dictionary<int, double> result,
        double chance,
        ImmutableArray<DeckGroup> groups,
        ImmutableArray<int> remaining,
        int baseAttack,
        ModifierCardKind first,
        ModifierCardKind second,
        AttackAdvantage advantage)
    {
        if (advantage == AttackAdvantage.Advantage)
        {
            if (first.Rolling && second.Rolling)
                AddChain(result, chance, groups, remaining, baseAttack, Additions(first) + Additions(second), Multiplier(first) * Multiplier(second), countRolling: true);
            else if (first.Rolling || second.Rolling)
                Add(result, Value(baseAttack, Additions(first) + Additions(second), Multiplier(first) * Multiplier(second)), chance);
            else
                Add(result, Math.Max(0, Math.Max(Alone(baseAttack, first), Alone(baseAttack, second))), chance);
            return;
        }

        if (first.Rolling && second.Rolling)
            AddChain(result, chance, groups, remaining, baseAttack, additions: 0, multiplier: 1, countRolling: false);
        else if (first.Rolling)
            Add(result, Value(baseAttack, Additions(second), Multiplier(second)), chance);
        else if (second.Rolling)
            Add(result, Value(baseAttack, Additions(first), Multiplier(first)), chance);
        else
            Add(result, Math.Max(0, Math.Min(Alone(baseAttack, first), Alone(baseAttack, second))), chance);
    }

    private static void Add(Dictionary<int, double> result, int value, double probability) =>
        result[value] = result.GetValueOrDefault(value) + probability;

    private static int Additions(ModifierCardKind card) => card.Math.Operation == ModifierOperation.Add ? card.Math.Value : 0;

    private static int Multiplier(ModifierCardKind card) => card.Math.Operation == ModifierOperation.Multiply ? card.Math.Value : 1;

    /// <summary>The game's expression: (base + additions) × multipliers, floored at 0.</summary>
    private static int Value(int baseAttack, int additions, int multiplier) => Math.Max(0, (baseAttack + additions) * multiplier);

    /// <summary>What one card gives on its own, before the floor: the game compares cards by this when neither is rolling.</summary>
    private static int Alone(int baseAttack, ModifierCardKind card) => card.Math.Operation switch
    {
        ModifierOperation.Add => baseAttack + card.Math.Value,
        ModifierOperation.Multiply => baseAttack * card.Math.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(card), card.Math.Operation, "Unknown modifier operation."),
    };

    /// <remarks>The key is a pure function of the remaining counts, so states with equal keys always have equal remaining decks.</remarks>
    private readonly record struct ChainState(string Key, int Additions, int Multiplier);

    /// <summary>
    /// Draws cards until a non-rolling one and adds every outcome, weighted by <paramref name="chance"/>. States that differ only in draw
    /// order are merged, so a deck with many rolling cards stays cheap. With <paramref name="countRolling"/> false (disadvantage) the rolling
    /// cards are discarded and only the final non-rolling card counts. If the deck runs out the draw ends with what was counted so far.
    /// </summary>
    private static void AddChain(
        Dictionary<int, double> result,
        double chance,
        ImmutableArray<DeckGroup> groups,
        ImmutableArray<int> start,
        int baseAttack,
        int additions,
        int multiplier,
        bool countRolling)
    {
        var pending = new Dictionary<ChainState, (double Probability, ImmutableArray<int> Remaining)>
        {
            [new ChainState(Key(start), additions, multiplier)] = (1.0, start),
        };
        while (pending.Count > 0)
        {
            var next = new Dictionary<ChainState, (double Probability, ImmutableArray<int> Remaining)>();
            foreach (var (state, (probability, remaining)) in pending)
            {
                var total = remaining.Sum();
                if (total == 0)
                {
                    Add(result, Value(baseAttack, state.Additions, state.Multiplier), chance * probability);
                    continue;
                }
                for (var i = 0; i < groups.Length; i++)
                {
                    if (remaining[i] == 0)
                        continue;
                    var card = groups[i].Kind;
                    var cardChance = probability * remaining[i] / total;
                    var left = remaining.SetItem(i, remaining[i] - 1);
                    var counts = !card.Rolling || countRolling;
                    var after = new ChainState(
                        Key(left),
                        counts ? state.Additions + Additions(card) : state.Additions,
                        counts ? state.Multiplier * Multiplier(card) : state.Multiplier);
                    if (card.Rolling)
                        Merge(next, after, cardChance, left);
                    else
                        Add(result, Value(baseAttack, after.Additions, after.Multiplier), chance * cardChance);
                }
            }
            pending = next;
        }
    }

    private static void Merge(Dictionary<ChainState, (double Probability, ImmutableArray<int> Remaining)> target, ChainState state, double probability, ImmutableArray<int> remaining) =>
        target[state] = (target.GetValueOrDefault(state).Probability + probability, remaining);

    private static string Key(ImmutableArray<int> counts) => string.Join(',', counts);
}
