using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// Judges each turn for the team once it is over, in the background (docs/phase-4-play-plan.md §4p, part A): the advisor's candidates for the
/// turn played out with the allies after it, kept in <see cref="JournalPipeline.Team"/> for the Team synergy tile and the session file. It is
/// the review's service for another question, and works the same way: a thread of its own at below-normal priority, one turn at a time, the
/// latest round first, standing aside while F10 or the answer made ahead of it is being worked out.
/// </summary>
internal sealed class TeamService(
    JournalPipeline pipeline,
    RulesHolder rules,
    TextWriter log,
    Func<bool>? isAdviceWorking = null,
    Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueTeamTurn>>? dueTurns = null,
    TimeSpan? poll = null,
    TimeSpan? budget = null)
{
    /// <summary>How often the scenario's lines are looked at for turns that have ended.</summary>
    public static readonly TimeSpan DefaultPoll = TimeSpan.FromSeconds(1);

    /// <summary>How long the advisor may take over the search for one turn, which is what the review gives a moment.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(2);

    private readonly Func<bool> _isAdviceWorking = isAdviceWorking ?? (() => false);
    private readonly Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueTeamTurn>> _dueTurns = dueTurns ?? ((lines, database) => TeamMoments.Due(lines, database));
    private readonly TimeSpan _poll = poll ?? DefaultPoll;
    private readonly TimeSpan _budget = budget ?? DefaultBudget;

    // The scenario and its line count the last complete pass saw: with nothing new and nothing left over, there is nothing to look at.
    private (string File, int Scenario, int Lines)? _settled;

    /// <returns>A task that ends when <paramref name="cancellationToken"/> is cancelled; it never faults.</returns>
    public Task RunAsync(CancellationToken cancellationToken) =>
        Task.Factory.StartNew(() => Loop(cancellationToken), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Loop(CancellationToken cancellationToken)
    {
        Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Pass(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                log.WriteLine($"The team judging failed: {ex.GetType().Name}: {ex.Message}");
            }
            if (cancellationToken.WaitHandle.WaitOne(_poll))
                return;
        }
    }

    /// <summary>Looks at the scenario once and judges every turn that has ended and has not been judged.</summary>
    /// <returns>How many turns were judged, including those with nothing to say on.</returns>
    internal int Pass(CancellationToken cancellationToken)
    {
        var snapshot = rules.Current;
        if (snapshot.State != RulesState.Loaded || snapshot.Database is not { } database)
            return 0;
        if (!pipeline.TryGetReviewInput(out var input) || input is null)
            return 0;
        var seen = (input.File, input.Scenario, input.Lines.Count);
        if (_settled == seen)
            return 0;

        var store = pipeline.Team;
        var waiting = _dueTurns(input.Lines, database)
            .Where(turn => !store.IsDone(input.File, input.Scenario, turn.Key))
            .OrderByDescending(turn => turn.Key.Round)
            .ToList();
        Tell(store.SetPending(input.File, input.Scenario, waiting.Count));

        var judged = 0;
        foreach (var turn in waiting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_isAdviceWorking())
                return judged; // F10 goes first: the rest waits for the next look
            Tell(store.Put(input.File, input.Scenario, turn.Key, Judge(turn)));
            Tell(store.SetPending(input.File, input.Scenario, waiting.Count - ++judged));
        }
        _settled = seen;
        return judged;
    }

    /// <summary>A turn the advisor fails on is left unjudged, with the details in the log, rather than tried again at every look.</summary>
    private TeamJudgement? Judge(DueTeamTurn turn)
    {
        try
        {
            return turn.Compute(_budget);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"The team judging of round {turn.Key.Round} ({turn.Key.ClassId}) failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private void Tell(bool changed)
    {
        if (changed)
            pipeline.MarkDirty();
    }
}
