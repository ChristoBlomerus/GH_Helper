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
/// </summary>
internal sealed class AdviceService(
    JournalPipeline pipeline,
    RulesHolder rules,
    ProtocolWriter writer,
    TextWriter log,
    Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer>? advisor = null)
{
    private readonly Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> _advisor = advisor ?? ((events, database) => LiveAdvisor.Ask(events, database));
    private int _working;

    /// <returns>A task that ends when the answer has been sent; it never faults.</returns>
    public Task AskAsync(int id)
    {
        if (Interlocked.CompareExchange(ref _working, 1, 0) != 0)
        {
            Send(id, "busy", "The last question is still being worked out.", null);
            return Task.CompletedTask;
        }
        return Task.Run(() => Work(id));
    }

    private void Work(int id)
    {
        try
        {
            Answer(id);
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
    }

    private void Answer(int id)
    {
        var snapshot = rules.Current;
        if (snapshot.State != RulesState.Loaded || snapshot.Database is not { } database)
        {
            Send(id, $"rules-{snapshot.State.ToWire()}", RulesMessage(snapshot.State), null);
            return;
        }
        if (!pipeline.TryGetAskInput(out var input) || input is null)
        {
            Send(id, "no-scenario", "There is no scenario to advise on yet: start or resume one in the game.", null);
            return;
        }

        var answer = _advisor(input, database);
        Send(id, "answer", null, AdviceBuilder.Build(answer, classId => ActorNames.Of(database, classId, summon: false)));
    }

    private static string RulesMessage(RulesState state) => state switch
    {
        RulesState.Loading => "The game's rules are still loading. Ask again in a moment.",
        RulesState.Missing => "The rules export folder was not found, so there is nothing to advise from.",
        _ => "The rules export could not be read. The details are in the host log.",
    };

    private void Send(int id, string status, string? message, AdviceBody? advice)
    {
        try
        {
            writer.Write(new AdviceMessage(ProtocolVersion.Current, "advice", id, status, message, advice), ProtocolJson.Default.AdviceMessage);
        }
        catch (IOException ex)
        {
            log.WriteLine($"The answer to ask {id} could not be sent: {ex.Message}");
        }
    }
}
