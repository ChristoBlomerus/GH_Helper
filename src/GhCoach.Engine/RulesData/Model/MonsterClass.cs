using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>A monster variant (<c>Parser: Enemy</c>). Normal and elite are separate entries that share an ability deck.</summary>
/// <param name="NonEliteVariantId">For an elite, the ID of its normal variant; null otherwise.</param>
/// <param name="StatsByLevel">Stats by scenario level (0–7).</param>
public sealed record MonsterClass(
    string Id,
    string LocKey,
    MonsterKind Kind,
    int StandeeLimit,
    string? NonEliteVariantId,
    ImmutableArray<int> AbilityCardIds,
    ImmutableSortedDictionary<int, MonsterStats> StatsByLevel)
{
    public bool IsElite => NonEliteVariantId is not null;

    /// <exception cref="ArgumentOutOfRangeException">The monster has no stats for <paramref name="level"/>.</exception>
    public MonsterStats StatsAt(int level) =>
        StatsByLevel.TryGetValue(level, out var stats)
            ? stats
            : throw new ArgumentOutOfRangeException(nameof(level), level, $"{Id} has no stats for scenario level {level}.");
}
