using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Evaluators;

public enum NeedKind
{
    /// <summary>Already met.</summary>
    Done,

    /// <summary>Enemy (or object) health the party has to remove.</summary>
    Damage,

    /// <summary>Rounds the party has to last.</summary>
    Survive,

    /// <summary>A kind of objective the model has no estimate for; only its progress is shown.</summary>
    Unmodelled,

    /// <summary>Can no longer be met, so the scenario is lost (the game's rule for an objective that cannot be completed).</summary>
    Failed,
}

/// <summary>What one win objective asks of the party.</summary>
/// <param name="Amount">Health to remove for <see cref="NeedKind.Damage"/>, rounds to last for <see cref="NeedKind.Survive"/>.</param>
public sealed record WinNeed(string Type, NeedKind Kind, double Amount, bool Optional, bool EnoughToWinAlone, bool WinsDespiteExhaustion);

public enum DeadlineKind
{
    /// <summary>The scenario is lost when this many rounds have passed.</summary>
    Rounds,

    /// <summary>The scenario is lost when this many more characters have fallen.</summary>
    Characters,
}

public sealed record LoseDeadline(string Type, DeadlineKind Kind, double Amount);

/// <summary>One row for the tile: how far along an objective is, in plain terms.</summary>
/// <param name="Progress">0 to 1, or null when unknown.</param>
/// <param name="Detail">Plain text such as "round 7 of 10" or "3 of 5".</param>
/// <param name="Modelled">Whether the win chance takes it into account.</param>
public sealed record ObjectiveStatus(string Type, bool IsWin, bool Complete, bool Optional, double? Progress, string? Detail, bool Modelled);

/// <param name="Lost">A lose objective is complete, so the scenario is lost.</param>
/// <param name="Assumed">The journal doesn't list objectives (written before the plugin did), so the usual kill-everything win is assumed.</param>
public sealed record ObjectiveAssessment(
    ImmutableArray<ObjectiveStatus> Statuses,
    ImmutableArray<WinNeed> Wins,
    ImmutableArray<LoseDeadline> Loses,
    bool Lost,
    bool Assumed);

/// <summary>What the live line shows that the objectives need: enemies in view, kills so far, bosses and objects.</summary>
/// <param name="EnemyHealth">Health left on the living enemy-faction monsters in view, summons excluded.</param>
/// <param name="EnemiesVisible">How many of those there are.</param>
/// <param name="MeanEnemyMaxHealth">The mean full health of the enemies seen so far; null before any was seen.</param>
/// <param name="Kills">Enemies the party has killed so far.</param>
/// <param name="MeanObjectHealth">The mean health of the destroyable objects in view; null when none is.</param>
public sealed record ObjectiveContext(
    int Round,
    double EnemyHealth,
    int EnemiesVisible,
    double? MeanEnemyMaxHealth,
    int Kills,
    double BossHealth,
    int BossesVisible,
    double? MeanObjectHealth)
{
    /// <summary>
    /// The rounds a reach objective's furthest character still needs to walk to its goal (§3s); null when the goals are not in view, so that
    /// the objective has no estimate.
    /// </summary>
    public int? ReachRounds { get; init; }
}

/// <summary>Turns the scenario's objectives into needs the damage race can weigh (docs/phase-2-m5-plan.md §3.3).</summary>
public static class ObjectiveModel
{
    private const string KillAllEnemies = "KillAllEnemies";
    private const string KillAllBosses = "KillAllBosses";
    private const string DestroyXObjects = "DestroyXObjects";
    private const string ReachRound = "ReachRound";
    private const string XCharactersDie = "XCharactersDie";
    private const string LootX = "LootX";
    private const string ActorReach = "ActorReachPosition";
    private const string AnyActorReach = "AnyActorReachPosition";

    /// <param name="objectives">The live line's objectives; null when it has none to give (an old journal), which assumes the kill-everything win.</param>
    public static ObjectiveAssessment Assess(IReadOnlyList<LiveObjective>? objectives, ObjectiveContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (objectives is null)
        {
            return new ObjectiveAssessment(
                [new ObjectiveStatus(KillAllEnemies, true, false, false, null, null, true)],
                [new WinNeed(KillAllEnemies, NeedKind.Damage, context.EnemyHealth, false, false, false)],
                [],
                false,
                true);
        }

        var statuses = ImmutableArray.CreateBuilder<ObjectiveStatus>();
        var wins = ImmutableArray.CreateBuilder<WinNeed>();
        var loses = ImmutableArray.CreateBuilder<LoseDeadline>();
        var lost = false;
        foreach (var objective in objectives)
        {
            if (objective.IsWin)
            {
                var need = WinNeedOf(objective, context);
                wins.Add(need);
                statuses.Add(StatusOf(objective, context, need.Kind != NeedKind.Unmodelled));
                continue;
            }

            lost |= objective.Complete;
            var deadline = DeadlineOf(objective, context);
            if (deadline is not null)
                loses.Add(deadline);
            statuses.Add(StatusOf(objective, context, deadline is not null));
        }
        return new ObjectiveAssessment(statuses.ToImmutable(), wins.ToImmutable(), loses.ToImmutable(), lost, false);
    }

    private static WinNeed WinNeedOf(LiveObjective objective, ObjectiveContext context)
    {
        WinNeed Need(NeedKind kind, double amount = 0) =>
            new(objective.Type, kind, amount, objective.Optional, objective.EnoughToWinAlone, objective.WinsDespiteExhaustion);

        if (objective.Complete)
            return Need(NeedKind.Done);
        if (objective.Unable && !objective.Optional)
            return Need(NeedKind.Failed);

        switch (objective.Type)
        {
            case KillAllEnemies:
                return Need(NeedKind.Damage, KillWork(objective, context));
            case KillAllBosses:
                return Need(NeedKind.Damage, context.BossHealth);
            case DestroyXObjects when objective is { Current: { } current, Target: { } target } && context.MeanObjectHealth is { } health:
                return Need(NeedKind.Damage, Math.Max(0, target - current) * health);
            case ReachRound when RoundsLeft(objective, context) is { } left:
                return left <= 0 ? Need(NeedKind.Done) : Need(NeedKind.Survive, left);
            // A walk to the goal hexes: the party has to last as long as it takes.
            case ActorReach or AnyActorReach when context.ReachRounds is { } walk:
                return walk <= 0 ? Need(NeedKind.Done) : Need(NeedKind.Survive, walk);
            default:
                return Need(NeedKind.Unmodelled);
        }
    }

    /// <summary>
    /// The enemy health in view, plus what the kill bar says is still out of view. The bar's fraction is kills over all enemies, so with K kills
    /// the total is K/f, the rest K·(1−f)/f, and whatever isn't in view yet is to come, at the average health of the enemies seen so far.
    /// </summary>
    private static double KillWork(LiveObjective objective, ObjectiveContext context)
    {
        var work = context.EnemyHealth;
        if (objective.Fraction is not (> 0 and < 1) || context.Kills <= 0 || context.MeanEnemyMaxHealth is not { } mean)
            return work;

        var fraction = objective.Fraction.Value;
        var remaining = context.Kills * (1 - fraction) / fraction;
        var unseen = Math.Max(0, remaining - context.EnemiesVisible);
        return work + unseen * mean;
    }

    private static LoseDeadline? DeadlineOf(LiveObjective objective, ObjectiveContext context)
    {
        switch (objective.Type)
        {
            case ReachRound when RoundsLeft(objective, context) is { } left:
                return new LoseDeadline(objective.Type, DeadlineKind.Rounds, Math.Max(0, left));
            case XCharactersDie when objective is { Current: { } current, Target: { } target }:
                return new LoseDeadline(objective.Type, DeadlineKind.Characters, Math.Max(1, target - current));
            default:
                return null;
        }
    }

    /// <summary>The round a ReachRound objective is met at the end of: its number, counted from the round it was activated in when it says so.</summary>
    private static int? EndRound(LiveObjective objective) =>
        objective.ReachRound is { } reach ? reach + (objective.CountFromActivation ? objective.RoundActivatedOn ?? 0 : 0) : null;

    /// <summary>Rounds still to go, this one included; zero or less once the end round has passed.</summary>
    private static int? RoundsLeft(LiveObjective objective, ObjectiveContext context) =>
        EndRound(objective) is { } end ? end - context.Round + 1 : null;

    private static ObjectiveStatus StatusOf(LiveObjective objective, ObjectiveContext context, bool modelled)
    {
        ObjectiveStatus Status(double? progress = null, string? detail = null) =>
            new(objective.Type, objective.IsWin, objective.Complete, objective.Optional, progress, detail, modelled);

        switch (objective.Type)
        {
            case KillAllEnemies:
                return Status(objective.Fraction);
            case KillAllBosses:
                return Status(null, context.BossesVisible > 0 ? $"{context.BossesVisible} in view" : null);
            case ReachRound when EndRound(objective) is { } end:
                return Status(Math.Clamp((context.Round - 1.0) / end, 0, 1), $"round {context.Round.ToString(CultureInfo.InvariantCulture)} of {end.ToString(CultureInfo.InvariantCulture)}");
            case DestroyXObjects or XCharactersDie or LootX when objective is { Current: { } current, Target: { } target and > 0 }:
                return Status(Math.Min(1.0, (double)current / target), $"{current.ToString(CultureInfo.InvariantCulture)} of {target.ToString(CultureInfo.InvariantCulture)}");
            case ActorReach or AnyActorReach when objective is { Current: { } reached, Target: { } needed and > 0 }:
                return Status(Math.Min(1.0, (double)reached / needed), AtGoal(reached, needed, context.ReachRounds));
            case ActorReach or AnyActorReach when context.ReachRounds is { } walk:
                return Status(null, WalkLine(walk));
            default:
                return Status();
        }
    }

    /// <summary>"2 of 4 at the goal, about 3 rounds' walk": how many have got there and how far the furthest one still has to go.</summary>
    private static string AtGoal(int reached, int needed, int? walk) =>
        $"{reached.ToString(CultureInfo.InvariantCulture)} of {needed.ToString(CultureInfo.InvariantCulture)} at the goal" + (walk is > 0 ? $", {WalkLine(walk.Value)}" : string.Empty);

    private static string WalkLine(int rounds) =>
        rounds <= 0 ? "at the goal" : $"about {rounds.ToString(CultureInfo.InvariantCulture)} {(rounds == 1 ? "round's" : "rounds'")} walk";
}
