using System.Collections.Immutable;

namespace GhCoach.Engine.Journal;

/// <summary>The figures a character's records are kept for (docs/phase-4-review-plan.md §4l, decision 3). The names are the wire's and the store's.</summary>
public static class RecordStat
{
    public const string Damage = "damage";
    public const string Kills = "kills";
    public const string KillsBeforeAct = "killsBeforeAct";
    public const string BiggestHit = "biggestHit";
    public const string DamageInRound = "damageInRound";
    public const string Healing = "healing";
    public const string Shielded = "shielded";
    public const string Assists = "assists";
    public const string ConditionDamage = "conditionDamage";
    public const string DamageTaken = "damageTaken";
    public const string Xp = "xp";

    /// <summary>Every stat, in the order the Records tile lists them.</summary>
    public static readonly ImmutableArray<string> All =
    [
        Damage, Kills, KillsBeforeAct, BiggestHit, DamageInRound, Healing, Shielded, Assists, ConditionDamage, DamageTaken, Xp,
    ];

    /// <summary>The stats that are the largest of something rather than a total: they are not added up when one scenario is played over two launches.</summary>
    public static bool IsMaximum(string stat) => stat is BiggestHit or DamageInRound;

    /// <summary>Two halves of one scenario's figure put together: a total adds up, a largest stays the larger.</summary>
    public static int Combine(string stat, int first, int second) => IsMaximum(stat) ? Math.Max(first, second) : first + second;
}

/// <summary>
/// Each character's figures for one scenario, for its records (docs/phase-4-review-plan.md §4l, L2): worked out from <see cref="ScenarioStats"/>,
/// the condition ledger (§4i) and the hits themselves, so they match what the Damage and Support tiles show. A character is its class; a hero's
/// summon has no records of its own, and what it does is the owner's only where the other tiles already say so.
/// </summary>
public static class RecordStats
{
    private const string Player = "Player";
    private const string Enemy = "Enemy";
    private const string Enemy2 = "Enemy2";
    private const string SelfCause = "Self";

    /// <param name="events">The scenario's events; other kinds of line are ignored.</param>
    /// <param name="characters">The classes of the party's characters (not their summons).</param>
    /// <returns>For each character class, each stat of <see cref="RecordStat.All"/> (0 when it has done none of it).</returns>
    public static ImmutableDictionary<string, ImmutableDictionary<string, int>> Of(
        IEnumerable<JournalEvent> events,
        ScenarioReport report,
        ConditionReport conditions,
        IReadOnlyCollection<string> characters)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(characters);

        var hits = Hits(events, characters);
        var result = ImmutableDictionary.CreateBuilder<string, ImmutableDictionary<string, int>>(StringComparer.Ordinal);
        foreach (var classId in characters)
        {
            var stats = report.Actors.TryGetValue(new ActorKey(classId, Player), out var found) ? found : ActorStats.None(new ActorKey(classId, Player));
            var (biggest, busiestRound) = hits.TryGetValue(classId, out var mine) ? mine : (0, 0);
            result[classId] = ImmutableDictionary<string, int>.Empty
                .Add(RecordStat.Damage, stats.EffectiveDamage)
                .Add(RecordStat.Kills, stats.Kills)
                .Add(RecordStat.KillsBeforeAct, stats.KillsBeforeAct)
                .Add(RecordStat.BiggestHit, biggest)
                .Add(RecordStat.DamageInRound, busiestRound)
                .Add(RecordStat.Healing, stats.HealingGiven + stats.HealingSelf)
                .Add(RecordStat.Shielded, stats.DamageShielded)
                .Add(RecordStat.Assists, stats.DamageAssist + stats.HealAssist + stats.ShieldAssist)
                .Add(RecordStat.ConditionDamage, conditions.OnMonsters.Where(row => row.Applier.ClassId == classId).Sum(row => row.Damage))
                .Add(RecordStat.DamageTaken, stats.DamageTaken)
                .Add(RecordStat.Xp, stats.Xp);
        }
        return result.ToImmutable();
    }

    /// <summary>For each character, its biggest single hit on a monster and the most damage it did in one round, both without the overkill.</summary>
    private static Dictionary<string, (int Biggest, int InRound)> Hits(IEnumerable<JournalEvent> events, IReadOnlyCollection<string> characters)
    {
        var byRound = new Dictionary<(string Class, int Round), int>();
        var biggest = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in events)
        {
            if (entry.Kind != JournalKind.Event || entry.Type != "SEventActorDamaged" || entry.Str("ActorType") is not (Enemy or Enemy2)
                || entry.Str("ActedOnType") != Player || entry.Str("ActedOnByClassID") is not { Length: > 0 } attacker || !characters.Contains(attacker)
                || entry.Str("CauseOfDamage") == SelfCause)
                continue;
            var taken = Math.Max(0, entry.Int("DamageTaken"));
            var effective = taken - Math.Min(taken, Math.Max(0, -entry.Int("Health")));
            biggest[attacker] = Math.Max(biggest.GetValueOrDefault(attacker), effective);
            byRound[(attacker, entry.Round)] = byRound.GetValueOrDefault((attacker, entry.Round)) + effective;
        }
        return characters
            .Where(biggest.ContainsKey)
            .ToDictionary(
                classId => classId,
                classId => (biggest[classId], byRound.Where(pair => pair.Key.Class == classId).Select(pair => pair.Value).DefaultIfEmpty(0).Max()),
                StringComparer.Ordinal);
    }
}
