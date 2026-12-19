using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What traps and hazardous terrain do to a monster that enters their hex (docs/phase-3-plan.md §3j, C3), as the game has it
/// (<c>CObjectTrap.cs:240-287</c>, <c>CObjectHazardousTerrain.cs:82-116</c>): no shield counts, and a flyer sets off neither.
/// </summary>
/// <param name="Flies">Whether a monster on the board flies.</param>
/// <param name="TrapDamage">What a trap does when the map line doesn't say what it does itself: the scenario level's.</param>
/// <param name="HazardDamage">What hazardous terrain does: the scenario level's.</param>
public sealed record GroundRules(Func<BoardFigure, bool> Flies, int TrapDamage, int HazardDamage)
{
    /// <summary>No rules at hand: nothing flies, and neither does any damage.</summary>
    public static GroundRules None { get; } = new(_ => false, 0, 0);

    public static GroundRules From(RulesDatabase rules, int scenarioLevel)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new GroundRules(
            figure => FliesByStatCard(rules, figure),
            rules.GroundDamage.TrapAt(scenarioLevel),
            rules.GroundDamage.HazardAt(scenarioLevel));
    }

    /// <summary>A monster whose stats at its level say it flies, or a summon whose stat card does (docs/phase-3-completion-plan.md §3y, decision 7).</summary>
    private static bool FliesByStatCard(RulesDatabase rules, BoardFigure figure) =>
        (rules.Monsters.TryGetValue(figure.ClassId, out var monster)
            && monster.StatsByLevel.TryGetValue(figure.Level, out var stats)
            && stats.Flying)
        || (rules.Summons.TryGetValue(figure.ClassId, out var summon) && summon.Raw.Bool("Flying"));

    /// <summary>
    /// The scenario level at a moment: that of the last snapshot line before it that says one, else the level of a monster on the board, which
    /// in an ordinary scenario is the same.
    /// </summary>
    /// <param name="before">The journal's lines before the moment, of its scenario.</param>
    public static int LevelOf(IReadOnlyList<JournalEvent> before, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(board);
        for (var index = before.Count - 1; index >= 0; index--)
        {
            if (before[index].ScenarioLevel is { } level)
                return level;
        }
        return board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Monster)?.Level ?? 0;
    }
}

/// <summary>What entering one hex does to a figure.</summary>
/// <param name="Damage">With no shield.</param>
/// <param name="Conditions">What a trap also puts on it, which goes on a figure that lives through it.</param>
/// <param name="IsTrap">A trap is used up once it goes off; hazardous terrain stays.</param>
/// <param name="AdjacentRange">How far around it the trap also reaches, which the advisor does not count; 0 for only the figure on it.</param>
public sealed record GroundHit(int Damage, ImmutableArray<string> Conditions, bool IsTrap, int AdjacentRange);
