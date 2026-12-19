using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>
/// What a trap and hazardous terrain do at each scenario level: <c>TrapDamage</c> and <c>HazardousTerrainDamage</c> in the
/// <c>ScenarioLevelTable</c> of the played mode's <c>Headquarters.yml</c>. The game looks them up by scenario level
/// (<c>ScenarioManager.cs:120</c>).
/// </summary>
/// <param name="Trap">By level, from level 0.</param>
/// <param name="Hazard">By level, from level 0.</param>
public sealed record GroundDamageTable(ImmutableArray<int> Trap, ImmutableArray<int> Hazard)
{
    /// <summary>No table read: neither does any damage.</summary>
    public static GroundDamageTable None { get; } = new([], []);

    public int TrapAt(int level) => At(Trap, level);

    public int HazardAt(int level) => At(Hazard, level);

    /// <summary>A level outside the table takes its nearest entry.</summary>
    private static int At(ImmutableArray<int> byLevel, int level) =>
        byLevel.IsDefaultOrEmpty ? 0 : byLevel[Math.Clamp(level, 0, byLevel.Length - 1)];
}
