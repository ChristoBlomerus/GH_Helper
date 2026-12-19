using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Host.State;

/// <summary>
/// Who is in the party (docs/phase-4-plan.md §4a): the characters and hero summons that get a row in the Damage and Support tiles, and the
/// classes whose hits count as the party's. A command turns an enemy into a "Player" for the length of its action, so the type an event
/// carries is not enough to say who a figure is: a monster class never gets a row, whatever type the game reports for it.
/// </summary>
/// <param name="Rows">Characters and hero summons in order of first appearance (the live player order changes), live-only ones last.</param>
/// <param name="Classes">The classes of <paramref name="Rows"/> and every known summon class (the game logs some of a summon's own actions as <c>Player</c>).</param>
internal sealed record PartyMembers(ImmutableArray<ActorKey> Rows, ImmutableHashSet<string> Classes)
{
    private const string PlayerType = "Player";
    private const string SummonType = "HeroSummon";

    /// <summary>
    /// A class takes part unless it is known to be a monster or a summon. The live line's list of players is not asked: a character that is
    /// down or exhausted may no longer be on it, and its numbers still count.
    /// </summary>
    public static PartyMembers Of(IReadOnlyList<JournalEvent> events, LiveState? live, RulesDatabase? rules)
    {
        var summons = SummonClasses(events, live, rules);
        var monsters = MonsterClasses(events, live, rules);

        bool IsCharacter(string classId) => !monsters.Contains(classId) && !summons.Contains(classId);

        var order = new List<ActorKey>();
        var seen = new HashSet<ActorKey>();
        void Note(string? classId, string? type)
        {
            if (string.IsNullOrEmpty(classId))
                return;
            var qualifies = type switch
            {
                PlayerType => IsCharacter(classId),
                SummonType => !monsters.Contains(classId),
                _ => false,
            };
            var key = new ActorKey(classId, type ?? "");
            if (qualifies && seen.Add(key))
                order.Add(key);
        }

        foreach (var entry in events)
        {
            Note(entry.Str("ActorClassID"), entry.Str("ActorType"));
            Note(entry.Str("ActedOnByClassID"), entry.Str("ActedOnType"));
            Note(entry.Str("ActorClass"), entry.Str("ActorType"));
        }
        foreach (var player in live?.Players ?? [])
            Note(player.ClassId, PlayerType);
        foreach (var summon in live?.HeroSummons ?? [])
            Note(summon.ClassId, SummonType);

        var classes = order.Select(key => key.ClassId).Concat(summons.Where(summon => !monsters.Contains(summon))).ToImmutableHashSet(StringComparer.Ordinal);
        return new PartyMembers([.. order], classes);
    }

    /// <summary>
    /// Classes known as monsters: they never get a row, and their hits are never the party's. The rules and the live line's monsters say so, and
    /// so does the journal itself: a class that any event shows typed as an enemy is a monster's, whatever type a command gave it for a moment.
    /// </summary>
    private static HashSet<string> MonsterClasses(IReadOnlyList<JournalEvent> events, LiveState? live, RulesDatabase? rules)
    {
        var classes = new HashSet<string>(rules?.Monsters.Keys ?? [], StringComparer.Ordinal);
        foreach (var monster in live?.Monsters ?? [])
            classes.Add(monster.ClassId);
        foreach (var entry in events)
        {
            AddIfHostile(classes, entry.Str("ActorClassID"), entry.Str("ActorType"));
            AddIfHostile(classes, entry.Str("ActedOnByClassID"), entry.Str("ActedOnType"));
            AddIfHostile(classes, entry.Str("ActorClass"), entry.Str("ActorType"));
        }
        return classes;
    }

    private static void AddIfHostile(HashSet<string> classes, string? classId, string? type)
    {
        if (type is "Enemy" or "Enemy2" && !string.IsNullOrEmpty(classId))
            classes.Add(classId);
    }

    /// <summary>Classes known to be hero summons: from the rules, the live summons list or a <c>HeroSummon</c> event.</summary>
    private static HashSet<string> SummonClasses(IReadOnlyList<JournalEvent> events, LiveState? live, RulesDatabase? rules)
    {
        var classes = new HashSet<string>(rules?.Summons.Keys ?? [], StringComparer.Ordinal);
        foreach (var summon in live?.HeroSummons ?? [])
            classes.Add(summon.ClassId);
        foreach (var entry in events)
        {
            AddIfSummon(classes, entry.Str("ActorClassID"), entry.Str("ActorType"));
            AddIfSummon(classes, entry.Str("ActedOnByClassID"), entry.Str("ActedOnType"));
            AddIfSummon(classes, entry.Str("ActorClass"), entry.Str("ActorType"));
        }
        return classes;
    }

    private static void AddIfSummon(HashSet<string> classes, string? classId, string? type)
    {
        if (type == SummonType && !string.IsNullOrEmpty(classId))
            classes.Add(classId);
    }
}
