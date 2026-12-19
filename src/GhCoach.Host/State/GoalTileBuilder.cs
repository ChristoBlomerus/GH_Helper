using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Journal;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>
/// The Goal tile (docs/phase-4-review-plan.md §4j): for each kind of win objective the live line lists, the figures that say who did what for it.
/// Pure, like the rest of the state: it works from the segment and the party list it is given.
/// <list type="bullet">
/// <item><b>Reach a hex:</b> steps gained toward the nearest revealed goal hex between the round starts and now, steps still to go, and the round a
/// character first stood on it. A gain counts every move that took the character nearer, its own or another's: telling those apart needs the
/// moves' hexes that plugin 0.4.0 writes.</item>
/// <item><b>Kill:</b> each character's share of the party's effective damage, its kills and the damage itself, the Damage tile's figures. For the
/// bosses' objective they cover every enemy, not only the bosses, and the note says so.</item>
/// <item><b>Loot:</b> loot picked up.</item>
/// <item><b>Survive until a round:</b> damage shielded or negated, damage taken and healing given.</item>
/// </list>
/// Any other objective (destroy objects, activate plates, escape) has no figures yet and no group.
/// </summary>
internal static class GoalTileBuilder
{
    private const string PlayerType = "Player";
    private const string SummonType = "HeroSummon";
    private const string SurviveType = "ReachRound";
    private const int RatioDigits = 4;

    private static readonly ImmutableHashSet<string> KillTypes = ["KillAllEnemies", "KillAllBosses"];
    private static readonly ImmutableHashSet<string> LootTypes = ["LootX", "AllCharactersMustLoot"];
    private static readonly ImmutableHashSet<string> ReachTypes = ["ActorReachPosition", "AnyActorReachPosition"];

    /// <param name="members">The party's characters and hero summons, in order.</param>
    /// <param name="nameOf">A member's display name.</param>
    public static GoalTile Build(ScenarioSegment segment, ScenarioReport report, ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(segment);
        if (segment.Live is not { } live)
            return GoalTile.None("no-live");

        var groups = ImmutableArray.CreateBuilder<GoalGroup>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var objective in (LiveObjectives.From(live) ?? []).Where(objective => objective.IsWin))
        {
            if (KindOf(objective.Type) is not { } kind || !seen.Add(kind))
                continue;
            groups.Add(kind switch
            {
                "reach" => Reach(segment, objective, members, nameOf),
                "kill" => Kill(objective, report, members, nameOf),
                "loot" => Loot(segment, objective, members, nameOf),
                _ => Survive(segment, objective, report, members, nameOf),
            });
        }
        return groups.Count == 0 ? GoalTile.None("no-goal") : new GoalTile("ok", groups.ToImmutable());
    }

    private static string? KindOf(string type) =>
        ReachTypes.Contains(type) ? "reach"
        : KillTypes.Contains(type) ? "kill"
        : LootTypes.Contains(type) ? "loot"
        : type == SurviveType ? "survive"
        : null;

    private static GoalGroup Reach(ScenarioSegment segment, LiveObjective objective, ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf)
    {
        var title = objective.Type == "AnyActorReachPosition" ? "Get a character to the goal" : "Get to the goal";
        ImmutableArray<GoalColumn> columns =
        [
            new("gained", "Hexes gained", "signed"),
            new("togo", "Hexes to go", "count"),
            new("round", "Reached on", "round"),
        ];

        if (ReachProgress.Of(segment) is not { } figures)
            return new GoalGroup("reach", title, "The goal is not revealed yet.", columns, []);

        var rows = members.Where(key => key.Type == PlayerType).Select(key =>
            Row(key, nameOf, figures.TryGetValue(key.ClassId, out var figure)
                ? [figure.Gained, figure.ToGo, figure.ReachedRound]
                : [null, null, null]));
        var progress = objective is { Current: { } current, Target: { } target } ? $"{current} of {target} at the goal. " : "";
        return new GoalGroup("reach", title, progress + "Steps on the revealed map. A gain counts every move toward the goal, whoever's card made it.", columns, [.. rows]);
    }

    private static GoalGroup Kill(LiveObjective objective, ScenarioReport report, ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf)
    {
        var bosses = objective.Type == "KillAllBosses";
        ImmutableArray<GoalColumn> columns =
        [
            new("share", "Share of the damage", "percent"),
            new("kills", "Kills", "count"),
            new("damage", "Damage dealt", "count"),
        ];

        var total = members.Sum(key => StatsOf(report, key).EffectiveDamage);
        var rows = Rows(members, nameOf, key =>
        {
            var stats = StatsOf(report, key);
            return [Ratio(stats.EffectiveDamage, total), stats.Kills, stats.EffectiveDamage];
        });

        var notes = new List<string>();
        if (objective.Fraction is { } fraction)
            notes.Add($"{Math.Round(fraction * 100)}% of the enemies killed.");
        if (bosses)
            notes.Add("The figures cover every enemy, not only the bosses.");
        return new GoalGroup("kill", bosses ? "Kill the bosses" : "Kill all enemies", notes.Count == 0 ? null : string.Join(' ', notes), columns, [.. rows]);
    }

    private static GoalGroup Loot(ScenarioSegment segment, LiveObjective objective, ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf)
    {
        var taken = GoalStats.LootTaken(segment.Events);
        // The game types a summon as a player in some events, so loot is matched by class.
        var rows = Rows(members, nameOf, key => [taken.Where(pair => pair.Key.ClassId == key.ClassId).Sum(pair => pair.Value)]);
        var note = objective is { Current: { } current, Target: { } target } ? $"{current} of {target} taken." : null;
        return new GoalGroup(
            "loot",
            objective.Type == "AllCharactersMustLoot" ? "Every character loots" : "Loot",
            note,
            [new GoalColumn("loot", "Loot taken", "count")],
            [.. rows]);
    }

    private static GoalGroup Survive(ScenarioSegment segment, LiveObjective objective, ScenarioReport report, ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf)
    {
        var rows = Rows(members, nameOf, key =>
        {
            var stats = StatsOf(report, key);
            return [stats.DamagePrevented, stats.DamageTaken, stats.HealingGiven];
        });
        var end = EndRound(objective);
        return new GoalGroup(
            "survive",
            end is { } round ? $"Survive until round {round}" : "Survive",
            end is { } last && segment.Round >= 1 ? $"Round {Math.Min(segment.Round, last)} of {last}." : null,
            [
                new GoalColumn("prevented", "Damage prevented", "count"),
                new GoalColumn("taken", "Damage taken", "count"),
                new GoalColumn("healing", "Healing given", "count"),
            ],
            [.. rows]);
    }

    /// <summary>The round the objective is met at the end of: its number, counted from the round it was activated in when it says so.</summary>
    private static int? EndRound(LiveObjective objective) =>
        objective.ReachRound is { } reach ? reach + (objective.CountFromActivation ? objective.RoundActivatedOn ?? 0 : 0) : null;

    private static ActorStats StatsOf(ScenarioReport report, ActorKey key) =>
        report.Actors.TryGetValue(key, out var stats) ? stats : ActorStats.None(key);

    private static GoalRow Row(ActorKey key, Func<ActorKey, string> nameOf, double?[] cells) =>
        new(key.ClassId, nameOf(key), key.Type == SummonType, [.. cells]);

    /// <summary>A row for each character, and for each summon that has anything to show: a summon that did nothing for the goal would only be a row of zeros.</summary>
    private static IEnumerable<GoalRow> Rows(ImmutableArray<ActorKey> members, Func<ActorKey, string> nameOf, Func<ActorKey, double?[]> cellsOf) =>
        members
            .Select(key => (Key: key, Cells: cellsOf(key)))
            .Where(entry => entry.Key.Type != SummonType || entry.Cells.Any(cell => cell is > 0))
            .Select(entry => Row(entry.Key, nameOf, entry.Cells));

    private static double? Ratio(int part, int whole) => whole == 0 ? null : Math.Round((double)part / whole, RatioDigits);
}
