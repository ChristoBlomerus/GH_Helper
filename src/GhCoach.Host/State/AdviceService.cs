using System.Text.Json.Serialization.Metadata;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// Answers the overlay's <c>ask</c> (docs/phase-3-plan.md, P3-M6). The advisor takes seconds, so the work is done off the reading thread, one
/// question at a time: a second ask while one is being worked out is told so at once. Every outcome is an <c>advice</c> message with the id it
/// came with, so the overlay is never left waiting, and a failure puts its details in the log and only a plain sentence on the wire.
/// <para>
/// An answer that says a plan follows is followed by a <c>plan</c> message with the same id (docs/phase-3-party-plan.md §3v). The plan takes
/// longer than the answer, so another ask is taken while it is worked out, and drops it.
/// </para>
/// </summary>
internal sealed class AdviceService(
    JournalPipeline pipeline,
    RulesHolder rules,
    ProtocolWriter writer,
    TextWriter log,
    Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer>? advisor = null,
    Func<LiveAnswer, Func<CancellationToken, LivePlan?>?>? planner = null,
    PredictionService? predictions = null,
    TimeSpan? predictionWait = null)
{
    /// <summary>
    /// How long a question waits for a prediction still being worked out before it searches for itself: a little over the advisor's own 3 s,
    /// since the prediction started earlier and runs at the lower priority.
    /// </summary>
    public static readonly TimeSpan DefaultPredictionWait = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _predictionWait = predictionWait ?? DefaultPredictionWait;
    private readonly Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> _advisor = advisor ?? ((events, database) => LiveAdvisor.Ask(events, database));
    private readonly Func<LiveAnswer, Func<CancellationToken, LivePlan?>?> _planner = planner
        ?? (answer => answer.FollowUp is { } followUp ? cancel => followUp.Run(cancel: cancel) : null);
    private int _working;
    private CancellationTokenSource? _latest;

    /// <summary>An answer is being worked out: the review stands aside meanwhile (docs/phase-4-plan.md §4f).</summary>
    public bool IsWorking => Volatile.Read(ref _working) != 0;

    /// <returns>A task that ends when the answer has been sent; it never faults.</returns>
    public Task AskAsync(int id)
    {
        if (Interlocked.CompareExchange(ref _working, 1, 0) != 0)
        {
            Send(id, "busy", "The last question is still being worked out.", null);
            return Task.CompletedTask;
        }
        // The plan of an earlier question, still being worked out, is no longer wanted. The source has no timer or wait of its own to free.
        var asked = new CancellationTokenSource();
        Interlocked.Exchange(ref _latest, asked)?.Cancel();
        return Task.Run(() => Work(id, asked.Token));
    }

    private void Work(int id, CancellationToken dropped)
    {
        Planned? follows = null;
        try
        {
            follows = Answer(id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"The advisor failed on ask {id}: {ex.GetType().Name}: {ex.Message}");
            Send(id, "failed", "The advisor failed. The details are in the host log.", null);
        }
        finally
        {
            Volatile.Write(ref _working, 0);
        }
        if (follows is not null)
            Follow(id, follows, dropped);
    }

    /// <summary>A plan still to be worked out, and the rules its characters are named from.</summary>
    private sealed record Planned(Func<CancellationToken, LivePlan?> Plan, RulesDatabase Database);

    private void Follow(int id, Planned follows, CancellationToken dropped)
    {
        PlanBody? body = null;
        try
        {
            if (follows.Plan(dropped) is { } plan)
                body = AdviceBuilder.Build(plan, classId => ActorNames.Of(follows.Database, classId, summon: false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"The party plan failed on ask {id}: {ex.GetType().Name}: {ex.Message}");
        }
        if (!dropped.IsCancellationRequested)
            Write(id, new PlanMessage(ProtocolVersion.Current, "plan", id, body), ProtocolJson.Default.PlanMessage);
    }

    private Planned? Answer(int id)
    {
        var snapshot = rules.Current;
        if (snapshot.State != RulesState.Loaded || snapshot.Database is not { } database)
        {
            Send(id, $"rules-{snapshot.State.ToWire()}", RulesMessage(snapshot.State), null);
            return null;
        }
        if (!pipeline.TryGetAskInput(out var input) || input is null)
        {
            Send(id, "no-scenario", "There is no scenario to advise on yet: start or resume one in the game.", null);
            return null;
        }

        var answer = Predicted(input) ?? _advisor(input, database);
        var plan = _planner(answer);
        var body = AdviceBuilder.Build(answer, classId => ActorNames.Of(database, classId, summon: false)) with { PlanFollows = plan is not null };
        Send(id, "answer", null, body);
        return plan is null ? null : new Planned(plan, database);
    }

    /// <summary>
    /// The answer made ahead of the question for exactly this input (docs/phase-4-plan.md §4f decision 1), at once when it is done, and after
    /// the rest of it when it is under way, so that the search is not made twice. Null when none was made, it failed, or it took too long.
    /// </summary>
    private LiveAnswer? Predicted(IReadOnlyList<JournalEvent> input)
    {
        if (predictions?.Find(input) is not { } prediction)
            return null;
        return prediction.Wait(_predictionWait) ? prediction.Result : null;
    }

    private static string RulesMessage(RulesState state) => state switch
    {
        RulesState.Loading => "The game's rules are still loading. Ask again in a moment.",
        RulesState.Missing => "The rules export folder was not found, so there is nothing to advise from.",
        _ => "The rules export could not be read. The details are in the host log.",
    };

    private void Send(int id, string status, string? message, AdviceBody? advice) =>
        Write(id, new AdviceMessage(ProtocolVersion.Current, "advice", id, status, message, advice), ProtocolJson.Default.AdviceMessage);

    private void Write<T>(int id, T message, JsonTypeInfo<T> type)
    {
        try
        {
            writer.Write(message, type);
        }
        catch (IOException ex)
        {
            log.WriteLine($"The answer to ask {id} could not be sent: {ex.Message}");
        }
    }
}
