using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>What the rules say that matters when a condition is put on a monster (docs/phase-3-plan.md §3h).</summary>
/// <param name="IsImmune">Whether a monster on the board is immune to the condition at its level.</param>
/// <param name="IsBoss">Whether the class is a boss, which draws from an attack modifier deck of its own; every other enemy shares one.</param>
/// <param name="MonsterDeckSize">The cards in a monster attack modifier deck as it starts, which is what a curse goes into.</param>
public sealed record ConditionRules(Func<BoardFigure, string, bool> IsImmune, Func<string, bool> IsBoss, int MonsterDeckSize)
{
    private const int StandardDeckSize = 20;

    /// <summary>No rules at hand: nothing is immune, no one is a boss or an elite, and the monster deck is the game's usual one.</summary>
    public static ConditionRules None { get; } = new((_, _) => false, _ => false, StandardDeckSize);

    /// <summary>Whether the class is an elite, which a kill of normal enemies alone passes over (docs/phase-3-completion-plan.md §3q).</summary>
    public Func<string, bool> IsElite { get; init; } = _ => false;

    public static ConditionRules From(RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var size = ThreatForecaster.MonsterDeckSize(rules);
        return new ConditionRules(
            (figure, condition) => rules.Monsters.TryGetValue(figure.ClassId, out var monster)
                && monster.StatsByLevel.TryGetValue(figure.Level, out var stats)
                && stats.Immunities.Contains(condition, StringComparer.OrdinalIgnoreCase),
            classId => rules.Monsters.TryGetValue(classId, out var monster) && monster.Kind == MonsterKind.Boss,
            size > 0 ? size : StandardDeckSize)
        {
            IsElite = classId => rules.Monsters.TryGetValue(classId, out var monster) && monster.IsElite,
        };
    }
}
