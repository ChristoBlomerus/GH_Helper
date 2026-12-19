using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// The overlay's heartbeat (docs/phase-1-plan.md §3.1): every 250 ms it sends the whole tile state if anything changed, every second
/// it sends the status, and every minute it logs how far behind the game the tiles were. It owns no data; the pipeline does.
/// </summary>
public sealed class StatePublisher(
    JournalPipeline pipeline,
    RulesHolder rules,
    Func<StatusError?> errorSource,
    ProtocolWriter writer,
    TimeProvider time,
    TextWriter log,
    Action<Exception>? onFault = null)
{
    private const int TicksPerStatus = 4;
    private const int TicksPerLagLog = 240;

    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(250);

    private readonly List<long> _lagSamples = [];
    private readonly DateTimeOffset _startedAt = time.GetUtcNow();
    private int _catchUpReads;
    private long _sequence;
    private RulesDatabase? _cataloguedRules;
    private string _cataloguedClasses = string.Empty;

    /// <summary>
    /// Sends status and state at once, then on the clock until cancelled (a normal end) or until stdout is gone. Anything else that goes
    /// wrong while producing a message is logged and reported through <c>onFault</c>, and the next tick tries again.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Tick, time);
            if (!Safely(() =>
            {
                PublishStatus();
                PublishState();
            }))
                return;
            for (var tick = 1; await timer.WaitForNextTickAsync(cancellationToken); tick++)
            {
                var current = tick;
                if (!Safely(() => PublishTick(current)))
                    return;
            }
        }
        catch (OperationCanceledException)
        {
            // Asked to stop.
        }
    }

    private void PublishTick(int tick)
    {
        PublishState();
        if (tick % TicksPerStatus == 0)
            PublishStatus();
        if (tick % TicksPerLagLog == 0)
            LogLag();
    }

    /// <returns>False when stdout is closed, so there is nobody left to publish to.</returns>
    private bool Safely(Action publish)
    {
        try
        {
            publish();
            return true;
        }
        catch (IOException ex)
        {
            log.WriteLine($"stdout closed, so publishing stops: {ex.Message}");
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"Publishing failed, will try again: {ex.GetType().Name}: {ex.Message}");
            onFault?.Invoke(ex);
            return true;
        }
    }

    /// <summary>Sends the tile state if something changed since the last one.</summary>
    public void PublishState()
    {
        if (!pipeline.TryBuildState(out var state, out var lagMs) || state is null)
            return;
        if (lagMs is { } lag)
        {
            // Lines the game wrote before this host started (an old journal read from its start) were never going to be on time.
            if (lag > (time.GetUtcNow() - _startedAt).TotalMilliseconds)
                _catchUpReads++;
            else
                _lagSamples.Add(lag);
        }
        PublishCatalogue(state);
        writer.Write(new StateMessage(ProtocolVersion.Current, "state", ++_sequence, state.Scenario, state.Tiles), ProtocolJson.Default.StateMessage);
    }

    /// <summary>
    /// Sends the party classes' cards (docs/phase-4-plan.md §4d D5) the first time the rules and the party are both known, and again when
    /// either changes, ahead of the state that may name those cards. The overlay keeps the latest, so a reloaded page gets it too.
    /// </summary>
    private void PublishCatalogue(OverlayState state)
    {
        var database = rules.Current.Database;
        if (database is null || state.PartyClasses.IsDefaultOrEmpty)
            return;
        var classes = string.Join('|', state.PartyClasses);
        if (ReferenceEquals(database, _cataloguedRules) && classes == _cataloguedClasses)
            return;
        _cataloguedRules = database;
        _cataloguedClasses = classes;
        var message = CatalogueBuilder.Build(database, state.PartyClasses);
        if (!message.Classes.IsEmpty)
            writer.Write(message, ProtocolJson.Default.CatalogueMessage);
    }

    public void PublishStatus()
    {
        var journal = pipeline.Status;
        var rulesSnapshot = rules.Current;
        var journalStatus = journal.File is null ? null : new JournalStatus(journal.File, journal.Lines, journal.BadLines, journal.LagMs);
        writer.Write(
            new StatusMessage(ProtocolVersion.Current, "status", journalStatus, new RulesStatus(rulesSnapshot.State.ToWire(), rulesSnapshot.Issues), errorSource()),
            ProtocolJson.Default.StatusMessage);
    }

    /// <summary>
    /// Writes the median and 95th-percentile lag since the last call to the log, with the time (UTC) so it can be matched to what was
    /// happening; nothing if there was nothing to report. Reads of lines written before the host started are counted, not measured.
    /// </summary>
    public void LogLag()
    {
        if (_lagSamples.Count == 0 && _catchUpReads == 0)
            return;
        var stamp = $"[{time.GetUtcNow():yyyy-MM-dd HH:mm:ss}Z]";
        var catchUp = _catchUpReads == 1 ? "1 catch-up read" : $"{_catchUpReads} catch-up reads";
        if (_lagSamples.Count == 0)
        {
            log.WriteLine($"{stamp} lag: {catchUp} of lines written before the host started, not counted");
        }
        else
        {
            var sorted = _lagSamples.Order().ToArray();
            var left = _catchUpReads == 0 ? "" : $" ({catchUp} of lines written before the host started left out)";
            log.WriteLine($"{stamp} lag over {sorted.Length} publishes: p50 {Percentile(sorted, 0.50)} ms, p95 {Percentile(sorted, 0.95)} ms{left}");
        }
        _lagSamples.Clear();
        _catchUpReads = 0;
    }

    /// <summary>Nearest-rank percentile of an ascending array.</summary>
    private static long Percentile(long[] sorted, double fraction) =>
        sorted[Math.Max(0, (int)Math.Ceiling(fraction * sorted.Length) - 1)];
}
