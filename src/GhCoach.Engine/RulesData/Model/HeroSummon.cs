using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>A summon a class can create (<c>Parser: HeroSummon</c>).</summary>
/// <param name="HealthByLevel">Max HP by the summoner's level (1–9), when the file has a <c>HealthTable</c>.</param>
/// <param name="Health">Fixed max HP, when the file has <c>Health</c> instead.</param>
/// <param name="Raw">The whole file, which keeps auras, on-death effects and other special abilities.</param>
public sealed record HeroSummon(
    string Id,
    string LocKey,
    ImmutableArray<int> HealthByLevel,
    int? Health,
    int Move,
    int Attack,
    int Range,
    YMapping Raw)
{
    /// <summary>Max HP at the summoner's level; null when the HP comes from a formula.</summary>
    public int? HealthAt(int characterLevel) =>
        characterLevel >= 1 && characterLevel <= HealthByLevel.Length ? HealthByLevel[characterLevel - 1] : Health;
}
