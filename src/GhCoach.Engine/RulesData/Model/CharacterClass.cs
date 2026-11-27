using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>A playable class (<c>Parser: Character</c>).</summary>
/// <param name="Id">Class ID, e.g. <c>BruteID</c>.</param>
/// <param name="LocKey">Text key of the class name, e.g. <c>$Brute$</c>.</param>
/// <param name="HandSize">Cards taken into a scenario (<c>NumberAbilityCardsInBattle</c>).</param>
/// <param name="HealthByLevel">Max HP at character levels 1–9.</param>
/// <param name="RoleKey">Text key of the game's role description (e.g. "Melee Damage/Tank"), if any.</param>
/// <param name="CompanionSummonId">The summon this class always brings (<c>CompanionSummonData</c>, e.g. the Beast Tyrant's Bear); null for the others.</param>
public sealed record CharacterClass(string Id, string LocKey, int HandSize, ImmutableArray<int> HealthByLevel, string? RoleKey, string? CompanionSummonId = null)
{
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 1–9.</exception>
    public int MaxHealthAt(int level) =>
        level >= 1 && level <= HealthByLevel.Length
            ? HealthByLevel[level - 1]
            : throw new ArgumentOutOfRangeException(nameof(level), level, $"Character level must be 1–{HealthByLevel.Length}.");
}
