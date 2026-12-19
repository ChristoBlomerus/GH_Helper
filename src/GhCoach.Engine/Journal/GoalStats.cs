using System.Collections.Immutable;

namespace GhCoach.Engine.Journal;

/// <summary>
/// Figures for the Goal tile that the other stats do not carry (docs/phase-4-review-plan.md §4j). Loot is the only one so far: the damage, kill and
/// shield figures of the other goals are <see cref="ScenarioStats"/>'s, and a reach goal's are <see cref="Advisor.Progress.ReachProgress"/>'s.
/// </summary>
public static class GoalStats
{
    private const string LootedEvent = "SEventActorLooted";
    private const string Player = "Player";
    private const string HeroSummon = "HeroSummon";

    /// <summary>
    /// How many loot tokens each party member picked up: one per <c>SEventActorLooted</c>, credited to the looter (<c>ActorClassID</c>). Money
    /// tokens and treasure both count, as the game's loot objectives do. A monster that looted (an escort, a command's doing) is not the party's.
    /// </summary>
    /// <param name="events">The scenario's events; other kinds of line are ignored.</param>
    /// <returns>Only characters that looted something are in it.</returns>
    public static ImmutableDictionary<ActorKey, int> LootTaken(IEnumerable<JournalEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var taken = new Dictionary<ActorKey, int>();
        foreach (var entry in events)
        {
            if (entry.Kind != JournalKind.Event || entry.Type != LootedEvent)
                continue;
            var type = entry.Str("ActorType");
            if (type is not (Player or HeroSummon) || entry.Str("ActorClassID") is not { Length: > 0 } classId)
                continue;
            var key = new ActorKey(classId, type);
            taken[key] = taken.GetValueOrDefault(key) + 1;
        }
        return taken.ToImmutableDictionary();
    }
}
