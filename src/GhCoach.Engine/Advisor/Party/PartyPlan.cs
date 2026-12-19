using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Advisor.Rests;

namespace GhCoach.Engine.Advisor.Party;

/// <summary>One thing a character could do in the party's plan: a pair with its lead, or a rest.</summary>
/// <param name="Extra">What it comes to beyond its turn: a rest's price, which the round played forward does not charge.</param>
internal sealed record PlanCandidate(RoundChoice Choice, double Extra = 0);

/// <summary>A character the plan chooses for, with what it could do, its own best first.</summary>
internal sealed record PlanSeat(string ClassId, ImmutableArray<PlanCandidate> Candidates);

/// <summary>The plan and what it is worth.</summary>
/// <param name="Picks">The candidate each seat takes, in the seats' order; 0 is its own best.</param>
/// <param name="Value">
/// The picks' value: the mean of the round played forward on each draw of the monsters' cards, with the rests' prices. When the plan changes
/// something and was given further draws to check it on, it is read on those.
/// </param>
/// <param name="OwnValue">The same of every character's own best.</param>
/// <param name="TimedOut">The time ran out before every candidate was tried.</param>
/// <param name="Played">The picks played forward on the first of the draws their value is read on.</param>
internal sealed record PartyPlanResult(ImmutableArray<int> Picks, double Value, double OwnValue, bool TimedOut, PlayoutResult Played);

/// <summary>
/// The characters' cards chosen together (docs/phase-3-party-plan.md §3v): iterative best response. It starts from every character's own best;
/// then each in turn, in the order they act, tries its other candidates with the rest as they are, keeping the one that makes the round
/// best. A second pass runs when the first changed anything. It is never worth less than the own bests, since it starts from them.
/// <para>
/// The picks that do best on a few draws are partly the lucky ones, so what they gain there is more than they will. Further draws, which
/// played no part in choosing, say what they gain; when that is nothing, the own bests are kept.
/// </para>
/// </summary>
internal static class PartyPlan
{
    private const int Passes = 2;

    /// <summary>What a change must gain to be made, in health: less is not worth telling, and keeps what is there, the own best first.</summary>
    internal const double Gain = 0.05;

    /// <param name="draws">The monsters' cards each plan is valued on, by class id; the same for all, so luck does not decide between them.</param>
    /// <param name="limit">The time to look for better picks in; the own bests are valued however long that takes, and so is the check.</param>
    /// <param name="check">Further draws the picks and the own bests are compared on once chosen; no check when left out.</param>
    /// <param name="workers">How many playouts run at once, on threads below the game's priority; half the logical processors when left out.</param>
    /// <param name="passes">The most times each character tries its other choices; two when left out (decision 2).</param>
    public static PartyPlanResult Choose(
        RoundPlayout playout,
        ImmutableArray<PlanSeat> seats,
        ImmutableArray<ImmutableDictionary<string, int>> draws,
        TimeSpan limit,
        ImmutableArray<ImmutableDictionary<string, int>> check = default,
        int? workers = null,
        CancellationToken cancel = default,
        int passes = Passes)
    {
        ArgumentNullException.ThrowIfNull(playout);

        var clock = Stopwatch.StartNew();
        var across = workers ?? CardSelection.DefaultWorkers;
        ImmutableArray<ImmutableDictionary<string, int>> cards = draws.IsDefaultOrEmpty ? [ImmutableDictionary<string, int>.Empty] : draws;

        var picks = seats.Select(_ => 0).ToImmutableArray();
        var best = Weigh(playout, seats, [picks], cards, across)[0];
        var own = best.Value;
        var longest = clock.Elapsed;
        var timedOut = false;
        for (var pass = 0; pass < passes && !timedOut; pass++)
        {
            var changed = false;
            foreach (var seat in InOrder(seats, picks))
            {
                var trials = Enumerable.Range(0, seats[seat].Candidates.Length)
                    .Where(candidate => candidate != picks[seat])
                    .Select(candidate => picks.SetItem(seat, candidate))
                    .ToImmutableArray();
                if (trials.IsEmpty)
                    continue;
                // A batch is not begun when the longest one so far would not fit in what is left.
                if (clock.Elapsed + longest >= limit || cancel.IsCancellationRequested)
                {
                    timedOut = true;
                    break;
                }

                var before = clock.Elapsed;
                var tried = Weigh(playout, seats, trials, cards, across);
                longest = TimeSpan.FromTicks(Math.Max(longest.Ticks, (clock.Elapsed - before).Ticks));
                for (var index = 0; index < tried.Length; index++)
                {
                    if (tried[index].Value <= best.Value + Gain)
                        continue;
                    best = tried[index];
                    picks = trials[index];
                    changed = true;
                }
            }
            if (!changed)
                break;
        }

        var ownPicks = seats.Select(_ => 0).ToImmutableArray();
        if (check.IsDefaultOrEmpty || picks.SequenceEqual(ownPicks) || cancel.IsCancellationRequested)
            return new PartyPlanResult(picks, best.Value, own, timedOut, best.First);

        var checkedPlans = Weigh(playout, seats, [ownPicks, picks], check, across);
        var (kept, changedTo) = (checkedPlans[0], checkedPlans[1]);
        return changedTo.Value > kept.Value + Gain
            ? new PartyPlanResult(picks, changedTo.Value, kept.Value, timedOut, changedTo.First)
            : new PartyPlanResult(ownPicks, kept.Value, kept.Value, timedOut, kept.First);
    }

    /// <summary>The seats in the order their picks act: by the leading card, then the other; a rest last.</summary>
    private static IEnumerable<int> InOrder(ImmutableArray<PlanSeat> seats, ImmutableArray<int> picks) =>
        Enumerable.Range(0, seats.Length)
            .OrderBy(seat => seats[seat].Candidates[picks[seat]].Choice.Initiative)
            .ThenBy(seat => seats[seat].Candidates[picks[seat]].Choice.Other?.Initiative ?? RestOption.LongRestInitiative)
            .ThenBy(seat => seat);

    private static ImmutableArray<(double Value, PlayoutResult First)> Weigh(
        RoundPlayout playout,
        ImmutableArray<PlanSeat> seats,
        ImmutableArray<ImmutableArray<int>> plans,
        ImmutableArray<ImmutableDictionary<string, int>> draws,
        int workers)
    {
        var played = new PlayoutResult[plans.Length * draws.Length];
        OnQuietThreads(workers, played.Length, job =>
        {
            var picks = plans[job / draws.Length];
            var choices = Enumerable.Range(0, seats.Length).ToDictionary(
                seat => seats[seat].ClassId,
                seat => seats[seat].Candidates[picks[seat]].Choice,
                StringComparer.Ordinal);
            played[job] = playout.Play(choices, draws[job % draws.Length]);
        });

        return
        [
            .. plans.Select((picks, plan) =>
                (Enumerable.Range(0, draws.Length).Average(draw => played[(plan * draws.Length) + draw].Value)
                    + Enumerable.Range(0, seats.Length).Sum(seat => seats[seat].Candidates[picks[seat]].Extra),
                 played[plan * draws.Length])),
        ];
    }

    /// <summary>Runs <paramref name="job"/> for 0 up to <paramref name="jobs"/> on threads below normal priority, so the game keeps its frames.</summary>
    internal static void OnQuietThreads(int workers, int jobs, Action<int> job)
    {
        var next = -1;
        var failures = new ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, Math.Clamp(workers, 1, Math.Max(1, jobs)))
            .Select(_ => new Thread(() =>
            {
                try
                {
                    for (var index = Interlocked.Increment(ref next); index < jobs && failures.IsEmpty; index = Interlocked.Increment(ref next))
                        job(index);
                }
                // Kept for the caller: an exception left on a thread of its own would take the process down.
                catch (Exception exception)
                {
                    failures.Enqueue(exception);
                }
            })
            {
                IsBackground = true,
                Priority = ThreadPriority.BelowNormal,
            })
            .ToList();
        threads.ForEach(thread => thread.Start());
        threads.ForEach(thread => thread.Join());
        if (!failures.IsEmpty)
            throw new AggregateException(failures);
    }
}
