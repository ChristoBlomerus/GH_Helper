using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>
/// A monster ability card (<c>Parser: EnemyCard</c>). Ability amounts are deltas on the monster's base stats,
/// unless the ability sets <c>RangeIsBase</c>, <c>TargetIsBase</c> or <c>StrengthIsBase</c>.
/// </summary>
/// <param name="Shuffle">True when drawing this card reshuffles the deck at round end.</param>
public sealed record MonsterAbilityCard(int Id, int Initiative, bool Shuffle, ImmutableArray<Ability> Abilities)
{
    /// <summary>What elements the card uses up when they are there: a monster takes every one it can (docs/phase-3-completion-plan.md §3o).</summary>
    public ImmutableArray<ElementConsume> Consumes { get; init; } = [];

    /// <summary>Elements the card infuses.</summary>
    public ImmutableArray<string> Infusions { get; init; } = [];
}
