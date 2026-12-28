using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// Makes the advisor's answer before F10 is pressed (docs/phase-4-plan.md §4f decision 1): once for each live line of a card choice or of a
/// turn, in the background, so that F10 on that line is answered at once, or waits only for the rest of an answer already under way, instead
/// of starting the search. It works on a thread of its own at below-normal priority, the advisor's own search keeps to half the cores, and it
/// never starts while F10 is being answered. The answer is the one F10 would have given on that input, from the same call.
/// </summary>
internal sealed class PredictionService(
    JournalPipeline pipeline,
    RulesHolder rules,
    TextWriter log,
    Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer>? advisor = null,
    Func<bool>? isAdviceWorking = null,
    TimeSpan? poll = null)
{
    /// <summary>How often the latest line is looked at.</summary>
    public static readonly TimeSpan DefaultPoll = TimeSpan.FromMilliseconds(250);

    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const string ActionPhase = "ActionSelection";

    private readonly Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> _advisor = advisor ?? ((events, database) => LiveAdvisor.Ask(events, database));
    private readonly Func<bool> _isAdviceWorking = isAdviceWorking ?? (() => false);
    private readonly TimeSpan _poll = poll ?? DefaultPoll;
    private readonly object _gate = new();
    private Held? _held;
    private int _working;

    /// <summary>One prediction: the input it was made for, and its answer, which is null when the advisor failed.</summary>
    private sealed record Held(int Count, JournalEvent Live, TaskCompletionSource<LiveAnswer?> Done);

    /// <summary>An answer is being worked out in the background: the review stands aside meanwhile.</summary>
    public bool IsWorking => Volatile.Read(ref _working) != 0;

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
                Step();
            }
            catch (Exception ex)
            {
                log.WriteLine($"The prediction failed: {ex.GetType().Name}: {ex.Message}");
            }
            if (cancellationToken.WaitHandle.WaitOne(_poll))
                return;
        }
    }

    /// <summary>
    /// Looks at the latest line once and, when it is a line a choice or a turn is made on and nothing has been made for it, makes the answer.
    /// </summary>
    /// <returns>Whether a prediction was made now, a failed one included.</returns>
    internal bool Step()
    {
        var snapshot = rules.Current;
        if (snapshot.State != RulesState.Loaded || snapshot.Database is not { } database)
            return false;
        if (!pipeline.TryGetAskInput(out var input) || input is null || input.Count == 0)
            return false;
        var live = input[^1];
        if (live.Kind != JournalKind.Live || live.Phase is not (SelectionPhase or ActionPhase))
            return false;
        // One for each line: what the game writes after it (the acting figure is read from there) is not a reason to search again.
        // F10 goes first: its own search is what the question waits for.
        if (_isAdviceWorking())
            return false;

        Held held;
        lock (_gate)
        {
            if (_held is { } known && ReferenceEquals(known.Live, live))
                return false;
            _held = held = new Held(input.Count, live, new TaskCompletionSource<LiveAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously));
        }
        Volatile.Write(ref _working, 1);
        try
        {
            held.Done.SetResult(_advisor(input, database));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"The prediction for round {live.Round} ({live.Phase}) failed: {ex.GetType().Name}: {ex.Message}");
            held.Done.SetResult(null);
        }
        finally
        {
            Volatile.Write(ref _working, 0);
        }
        return true;
    }

    /// <summary>
    /// The prediction made for exactly this input, finished or still being worked out; null when none was made for it. Its result is null when
    /// the advisor failed on it, so that the question is worked out as it would have been.
    /// </summary>
    public Task<LiveAnswer?>? Find(IReadOnlyList<JournalEvent> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Count == 0)
            return null;
        lock (_gate)
            return _held is { } held && held.Count == input.Count && ReferenceEquals(held.Live, input[^1]) ? held.Done.Task : null;
    }
}
