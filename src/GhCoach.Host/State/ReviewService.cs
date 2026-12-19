using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// Judges each of your card choices and turns once it is over, in the background (docs/phase-4-plan.md §4f): the advisor's answer for the
/// moment, set against what was played, kept in <see cref="JournalPipeline.Review"/> for the Review tile and the session file. It works on a
/// thread of its own at below-normal priority, one moment at a time, the latest round first, and stands aside while F10 is being answered,
/// so the game and the question you asked are never held up by it.
/// </summary>
internal sealed class ReviewService(
    JournalPipeline pipeline,
    RulesHolder rules,
    TextWriter log,
    Func<bool>? isAdviceWorking = null,
    Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueMoment>>? dueMoments = null,
    TimeSpan? poll = null,
    TimeSpan? budget = null)
{
    /// <summary>How often the scenario's lines are looked at for moments that have ended.</summary>
    public static readonly TimeSpan DefaultPoll = TimeSpan.FromSeconds(1);

    /// <summary>How long the advisor may take over one moment, which is what F10 gives each of your characters at the least.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(2);

    private readonly Func<bool> _isAdviceWorking = isAdviceWorking ?? (() => false);
    private readonly Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueMoment>> _dueMoments = dueMoments ?? ReviewMoments.Due;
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
                log.WriteLine($"The review failed: {ex.GetType().Name}: {ex.Message}");
            }
            if (cancellationToken.WaitHandle.WaitOne(_poll))
                return;
        }
    }

    /// <summary>Looks at the scenario once and judges every moment that has ended and has not been judged.</summary>
    /// <returns>How many moments were judged, including those the advisor had nothing to say on.</returns>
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

        var store = pipeline.Review;
        var waiting = _dueMoments(input.Lines, database)
            .Where(moment => !store.IsDone(input.File, input.Scenario, moment.Key))
            .OrderByDescending(moment => moment.Key.Round)
            .ToList();
        Tell(store.SetPending(input.File, input.Scenario, waiting.Count));

        var judged = 0;
        foreach (var moment in waiting)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_isAdviceWorking())
                return judged; // F10 goes first: the rest waits for the next look
            Tell(store.Put(input.File, input.Scenario, moment.Key, Judge(moment)));
            Tell(store.SetPending(input.File, input.Scenario, waiting.Count - ++judged));
        }
        _settled = seen;
        return judged;
    }

    /// <summary>A moment the advisor fails on is left unjudged, with the details in the log, rather than tried again at every look.</summary>
    private ReviewMoment? Judge(DueMoment moment)
    {
        try
        {
            return moment.Compute(_budget);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"The review of round {moment.Key.Round} ({moment.Key.Kind}) failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private void Tell(bool changed)
    {
        if (changed)
            pipeline.MarkDirty();
    }
}
