using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Evaluators;

/// <summary>The win chance at one moment, with the objectives it was judged against.</summary>
/// <param name="ObjectivesKnown">False when the journal doesn't list objectives (written before the plugin did) and the kill-everything win was assumed.</param>
public sealed record OutlookPoint(WinOutlook Outlook, ObjectiveAssessment Assessment, bool ObjectivesKnown)
{
    /// <summary>The party the chance was worked out for, so that a what-if can change one thing in it and work the chance out again (docs/phase-4-review-plan.md §4h).</summary>
    public PartyOutlook? Party { get; init; }

    /// <summary>The enemies in view, each with the damage the Threat forecast expects of one like it, for the what-if that kills one.</summary>
    public ImmutableArray<LeverMonster> Enemies { get; init; } = [];
}

/// <summary>An enemy in view and what it does to the party (docs/phase-4-review-plan.md §4h, H3).</summary>
/// <param name="Health">The health it has.</param>
/// <param name="Share">The damage a round the forecast expects of a monster of its class on each party class, by class id; empty when the forecast says nothing.</param>
public sealed record LeverMonster(string ClassId, int Health, ImmutableDictionary<string, double> Share);

/// <param name="Chance">Null when the round's objectives have no model.</param>
public sealed record RoundChance(int Round, double? Chance);

/// <summary>The outlook at the start of one round.</summary>
public sealed record RoundPoint(int Round, OutlookPoint Point);

/// <summary>
/// The win chance of a scenario segment, now and at the start of each round (docs/phase-2-m5-plan.md §3.4 and §3.5). What a round has shown
/// the party (damage dealt and taken, healing, the Threat forecast) is read from the events up to the round's start, never from the round
/// under way, so a rate is only ever made of whole rounds. The board (health, cards, enemies, objectives) is read from the live line asked about.
/// </summary>
public static class ScenarioOutlook
{
    private const string EnemyFaction = "enemy";

    /// <summary>What was worked out for a round start; it never changes, so it is kept for as long as the round start's line is alive.</summary>
    private sealed record RoundBasis(
        RulesDatabase Rules,
        int Completed,
        double SampleVariance,
        int Kills,
        ImmutableDictionary<string, double> DamageByClass,
        ImmutableDictionary<string, double> TakenByClass,
        ImmutableDictionary<string, double> HealedByClass,
        ImmutableDictionary<string, double> ForecastByClass,
        ImmutableDictionary<string, ImmutableDictionary<string, double>> ShareByMonsterClass);

    private sealed class Memo(RoundBasis basis)
    {
        public RoundBasis Basis { get; } = basis;
    }

    private static readonly ConditionalWeakTable<JournalEvent, Memo> Bases = [];

    /// <returns>The chance as the latest live line shows the board; null before there is one.</returns>
    public static OutlookPoint? Now(ScenarioSegment segment, RulesDatabase rules, OutlookSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(rules);
        if (segment.Live is not { } live || segment.RoundStarts.Count == 0)
            return null;
        return Evaluate(live, BasisOf(segment, segment.RoundStarts[^1], rules), segment.Map, rules, settings ?? OutlookSettings.Default);
    }

    /// <returns>The chance at the start of each round the journal saw, in round order.</returns>
    public static ImmutableArray<RoundChance> RoundChances(ScenarioSegment segment, RulesDatabase rules, OutlookSettings? settings = null) =>
        [.. RoundPoints(segment, rules, settings).Select(point => new RoundChance(point.Round, point.Point.Outlook.Chance))];

    /// <returns>The whole outlook at the start of each round the journal saw, in round order.</returns>
    public static ImmutableArray<RoundPoint> RoundPoints(ScenarioSegment segment, RulesDatabase rules, OutlookSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(rules);
        var used = settings ?? OutlookSettings.Default;
        return [.. segment.RoundStarts.Select(start => new RoundPoint(start.Round, Evaluate(start.Live, BasisOf(segment, start, rules), start.Map, rules, used)))];
    }

    // ---- what the rounds before this one showed ----

    private static RoundBasis BasisOf(ScenarioSegment segment, RoundStart start, RulesDatabase rules)
    {
        var memo = Bases.GetValue(start.Live, _ => new Memo(BuildBasis(segment, start, rules)));
        if (ReferenceEquals(memo.Basis.Rules, rules))
            return memo.Basis;

        // The same line with other rules (the rules data loaded after it was first seen): work it out again and keep the new one.
        var fresh = BuildBasis(segment, start, rules);
        Bases.Remove(start.Live);
        Bases.Add(start.Live, new Memo(fresh));
        return fresh;
    }

    private static RoundBasis BuildBasis(ScenarioSegment segment, RoundStart start, RulesDatabase rules)
    {
        var history = segment.Events.Take(start.EventCount).ToList();
        var report = ScenarioStats.From(history, start.Round, finished: false);
        var completed = Math.Max(0, start.Round - segment.StartRound);
        var owners = SummonOwners.Of(rules);

        var damage = new Dictionary<string, double>(StringComparer.Ordinal);
        var taken = new Dictionary<string, double>(StringComparer.Ordinal);
        var healed = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (key, stats) in report.Actors)
        {
            if (key.Type is not ("Player" or "HeroSummon"))
                continue;
            var owner = owners.TryGetValue(key.ClassId, out var summonOwner) ? summonOwner : key.Type == "Player" ? key.ClassId : null;
            if (owner is null)
                continue;
            Add(damage, owner, stats.EffectiveDamage);
            if (key.Type == "Player" && !owners.ContainsKey(key.ClassId))
            {
                Add(taken, owner, stats.EnemyDamageTaken);
                Add(healed, owner, stats.HealingReceived);
            }
        }

        var (forecast, shares) = Forecast(rules, start, history);
        return new RoundBasis(
            rules,
            completed,
            SampleVariance(report, segment.StartRound, completed),
            report.TotalKills,
            damage.ToImmutableDictionary(),
            taken.ToImmutableDictionary(),
            healed.ToImmutableDictionary(),
            forecast,
            shares);
    }

    private static void Add(Dictionary<string, double> totals, string classId, double amount) =>
        totals[classId] = totals.GetValueOrDefault(classId) + amount;

    /// <summary>The sample variance of the party's effective damage over the completed rounds; zero until there are two.</summary>
    private static double SampleVariance(ScenarioReport report, int firstRound, int completed)
    {
        if (completed < 2)
            return 0;
        var perRound = Enumerable.Range(firstRound, completed).Select(round => (double)report.EffectiveDamageByRound.GetValueOrDefault(round)).ToList();
        var mean = perRound.Average();
        return perRound.Sum(x => (x - mean) * (x - mean)) / (perRound.Count - 1);
    }

    /// <summary>The Threat forecast's expected damage per character for the round that starts here; empty without a map.</summary>
    private static (ImmutableDictionary<string, double> ByClass, ImmutableDictionary<string, ImmutableDictionary<string, double>> ShareByMonsterClass) Forecast(
        RulesDatabase rules,
        RoundStart start,
        IReadOnlyList<JournalEvent> history)
    {
        if (start.Map is not { } map)
            return (ImmutableDictionary<string, double>.Empty, ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty);
        var decks = MonsterDeckTracker.From(rules, history, start.Round);
        var forecast = ThreatForecaster.Forecast(rules, BoardMap.From(map), LiveBoard.From(start.Live), decks, MonsterRules.Observed);
        var byClass = forecast.Targets
            .Where(target => target.Role == FigureRole.Player)
            .GroupBy(target => target.ClassId)
            .ToImmutableDictionary(group => group.Key, group => group.First().Expected);
        return (byClass, SharesOf(forecast, LiveState.From(start.Live)));
    }

    /// <summary>
    /// What one monster of each class is expected to do to each party class a round: the forecast's shares of the monsters of the class,
    /// spread over all the monsters of the class in view at the round's start, since the one that is killed is picked by class and health.
    /// </summary>
    private static ImmutableDictionary<string, ImmutableDictionary<string, double>> SharesOf(ThreatForecast forecast, LiveState live) =>
        forecast.Monsters
            .GroupBy(share => share.ClassId, StringComparer.Ordinal)
            .ToImmutableDictionary(
                group => group.Key,
                group =>
                {
                    var inView = Math.Max(1, live.Monsters.Count(monster => monster.Faction == EnemyFaction && !monster.Summon && monster.Health > 0 && monster.ClassId == group.Key));
                    return group
                        .SelectMany(share => share.Expected)
                        .GroupBy(pair => pair.Key, StringComparer.Ordinal)
                        .ToImmutableDictionary(damage => damage.Key, damage => damage.Sum(pair => pair.Value) / inView);
                },
                StringComparer.Ordinal);

    // ---- the board as one live line shows it ----

    private static OutlookPoint Evaluate(JournalEvent line, RoundBasis basis, JournalEvent? map, RulesDatabase rules, OutlookSettings settings)
    {
        var live = LiveState.From(line);
        var forms = live.Players.Where(player => player.Health > 0).Select(player => Form(player, basis)).ToList();
        var party = PartyOutlook.From(forms, basis.SampleVariance, basis.Completed, settings);

        var objectives = LiveObjectives.From(line);
        // A reach objective asks for the rounds the walk takes, once its goals are on a revealed tile (§3s).
        var reach = map is not null && ProgressSetup.ReachObjective(objectives) is { } goal
            ? ProgressSetup.RoundsToReach(BoardMap.From(map), LiveBoard.From(line), rules, live.Players, goal)
            : null;
        var assessment = ObjectiveModel.Assess(objectives, ContextOf(live, basis, rules) with { ReachRounds = reach });
        return new OutlookPoint(WinChance.Of(party, assessment, settings), assessment, objectives is not null)
        {
            Party = party,
            Enemies = EnemiesOf(live, basis, rules),
        };
    }

    /// <summary>The enemies a kill could be picked from: those that count toward a win (no summons, no objects), with their class's share of the forecast.</summary>
    private static ImmutableArray<LeverMonster> EnemiesOf(LiveState live, RoundBasis basis, RulesDatabase rules) =>
    [
        .. live.Monsters
            .Where(monster => monster.Faction == EnemyFaction && !monster.Summon && monster.Health > 0)
            .Where(monster => !(rules.Monsters.TryGetValue(monster.ClassId, out var known) && known.Kind == MonsterKind.Object))
            .Select(monster => new LeverMonster(monster.ClassId, monster.Health, basis.ShareByMonsterClass.GetValueOrDefault(monster.ClassId) ?? ImmutableDictionary<string, double>.Empty)),
    ];

    private static CharacterForm Form(LivePlayer player, RoundBasis basis)
    {
        var hand = Math.Max(0, player.HandCount);
        var discard = Math.Max(0, player.DiscardCount) + Math.Max(0, player.RoundCount); // this round's cards are discarded when the round ends
        return new CharacterForm(
            player.ClassId,
            player.Health,
            StaminaMath.RoundsLeft(hand, discard, player.LongResting),
            basis.Completed,
            basis.DamageByClass.GetValueOrDefault(player.ClassId),
            basis.TakenByClass.GetValueOrDefault(player.ClassId),
            basis.HealedByClass.GetValueOrDefault(player.ClassId),
            basis.ForecastByClass.TryGetValue(player.ClassId, out var expected) ? expected : null);
    }

    private static ObjectiveContext ContextOf(LiveState live, RoundBasis basis, RulesDatabase rules)
    {
        var alive = live.Monsters.Where(m => m.Faction == EnemyFaction && !m.Summon && m.Health > 0).ToList();
        MonsterKind KindOf(LiveMonster monster) => rules.Monsters.TryGetValue(monster.ClassId, out var known) ? known.Kind : MonsterKind.Monster;

        var objects = alive.Where(m => KindOf(m) == MonsterKind.Object).ToList();
        var bosses = alive.Where(m => KindOf(m) == MonsterKind.Boss).ToList();
        var enemies = alive.Where(m => KindOf(m) != MonsterKind.Object).ToList();
        return new ObjectiveContext(
            live.Round,
            enemies.Sum(m => m.Health),
            enemies.Count,
            enemies.Count == 0 ? null : enemies.Average(m => m.MaxHealth),
            basis.Kills,
            bosses.Sum(m => m.Health),
            bosses.Count,
            objects.Count == 0 ? null : objects.Average(m => m.Health));
    }
}
