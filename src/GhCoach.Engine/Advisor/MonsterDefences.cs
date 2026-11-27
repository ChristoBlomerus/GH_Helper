using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>One Retaliate a monster has: what it does to an attacker within its range.</summary>
public sealed record Retaliation(int Amount, int Range);

/// <summary>What a monster has against an attack on it: what its Shield takes off, and what its Retaliates give back to the attacker.</summary>
public sealed record MonsterDefence(int Shield, ImmutableArray<Retaliation> Retaliations)
{
    private const string ShieldType = "Shield";
    private const string RetaliateType = "Retaliate";
    private const string RangeKey = "RetaliateRange";

    /// <summary>A card's retaliate with no range reaches the figures next to the monster (<c>AbilityData.cs:814</c>).</summary>
    private const int DefaultCardRange = 1;

    public static MonsterDefence None { get; } = new(0, []);

    /// <summary>The damage a monster's retaliates deal an attacker <paramref name="distance"/> hexes away.</summary>
    public int RetaliateAt(int distance) => Retaliations.Where(retaliation => distance <= retaliation.Range).Sum(retaliation => retaliation.Amount);

    /// <summary>
    /// The stat card's Shield and Retaliate, and, when the monster's class has drawn this round, what the drawn card's own Shield and Retaliate
    /// add, on itself.
    /// </summary>
    public static MonsterDefence Of(MonsterStats stats, MonsterAbilityCard? drawn)
    {
        ArgumentNullException.ThrowIfNull(stats);
        IReadOnlyList<Ability> own = drawn is null ? [] : [.. drawn.Abilities.Where(IsOnItself)];
        var shield = stats.Shield + own.Where(ability => ability.Type == ShieldType).Sum(ability => ability.Amount ?? 0);
        var cards = own
            .Where(ability => ability.Type == RetaliateType)
            .Select(ability => new Retaliation(ability.Amount ?? 0, ability.Body.Int(RangeKey) ?? DefaultCardRange));
        return new MonsterDefence(
            shield,
            [.. cards.Prepend(new Retaliation(stats.Retaliate, stats.RetaliateRange)).Where(retaliation => retaliation.Amount > 0)]);
    }

    /// <summary>Whether a card's ability is on the monster itself: its filter names <c>Self</c>, or it has none.</summary>
    private static bool IsOnItself(Ability ability)
    {
        var filter = CardEffects.Words(ability.Body["Filter"]);
        return filter.IsEmpty || filter.Contains("Self", StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>What each monster has against an attack, as the rules and the monsters' cards so far say (docs/phase-3-plan.md §3i).</summary>
public sealed record MonsterDefences(Func<BoardFigure, MonsterDefence> Of)
{
    /// <summary>No rules at hand: no monster has a Shield or a Retaliate.</summary>
    public static MonsterDefences None { get; } = new(_ => MonsterDefence.None);

    /// <summary>
    /// From each monster's stat card at its level, and the card its class has drawn this round once one of its monsters has acted
    /// (<see cref="MonsterDeckState.DrawnThisRound"/>); a class that has not drawn has only its stat card's, since its card is not known.
    /// </summary>
    public static MonsterDefences From(RulesDatabase rules, MonsterDeckTracker decks)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(decks);
        return new MonsterDefences(figure =>
        {
            if (!rules.Monsters.TryGetValue(figure.ClassId, out var monster) || !monster.StatsByLevel.TryGetValue(figure.Level, out var stats))
                return MonsterDefence.None;
            var drawn = decks.StateOf(figure.ClassId)?.DrawnThisRound is { } card && rules.MonsterCards.TryGetValue(card, out var known) ? known : null;
            return MonsterDefence.Of(stats, drawn);
        });
    }
}
