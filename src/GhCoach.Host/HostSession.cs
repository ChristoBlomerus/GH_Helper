using GhCoach.Host.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host;

/// <summary>
/// One run of the host with all its parts wired together: rules loading, the journal source (a followed folder or a replayed file), the
/// pipeline and the publisher. <see cref="HostApp"/> chooses which of the two ways to run it.
/// </summary>
internal sealed class HostSession
{
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(1);

    private readonly HostOptions _options;
    private readonly TextWriter _log;
    private readonly TimeProvider _time;
    private readonly ProtocolWriter _writer;
    private readonly RulesHolder _rules;
    private readonly JournalPipeline _pipeline;
    private readonly StatePublisher _publisher;
    private readonly AdviceService _advice;
    private readonly PredictionService _predictions;
    private readonly ReviewService _review;
    private readonly TeamService _team;
    private readonly JournalFollower? _follower;
    private volatile StatusError? _fault;

    public HostSession(HostOptions options, ProtocolWriter writer, TextWriter log, TimeProvider time)
    {
        _options = options;
        _writer = writer;
        _log = log;
        _time = time;
        _rules = new RulesHolder(() => _pipeline!.RulesSettled());
        _pipeline = new JournalPipeline(_rules, new SessionDumper(options.SessionsDirectory, log), time, new RecordsStore(options.RecordsDirectory, log));
        _follower = options.Mode == HostMode.Live ? new JournalFollower(options.JournalDirectory!, time, _pipeline) : null;
        _publisher = new StatePublisher(_pipeline, _rules, () => _fault ?? _follower?.Status.Error, writer, time, log, ex => _fault = new StatusError("host-internal", ex.Message));
        // F10 comes first, then the answer made ahead of it, then the review and the team judging: each stands aside for F10 and the answer before it.
        _predictions = new PredictionService(_pipeline, _rules, log, isAdviceWorking: () => _advice!.IsWorking);
        _advice = new AdviceService(_pipeline, _rules, writer, log, predictions: _predictions);
        _review = new ReviewService(_pipeline, _rules, log, () => _advice.IsWorking || _predictions.IsWorking);
        _team = new TeamService(_pipeline, _rules, log, () => _advice.IsWorking || _predictions.IsWorking);
    }

    /// <summary>
    /// Replays the whole journal at once, writes the session files, sends the final state and returns. The rules are read first, so the
    /// files have the same names and cards a live run would have given them.
    /// </summary>
    /// <returns>0, or 1 when the journal couldn't be read.</returns>
    public async Task<int> RunInstantReplayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await LoadRulesAsync(cancellationToken);
            await new JournalReplayer(_options.JournalFile!, TimeSpan.Zero, _pipeline, _time).RunAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Stopped early: still write what was read.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("replay-file-unreadable", ex);
        }
        catch (Exception ex)
        {
            return Fail("host-internal", ex);
        }

        _pipeline.Complete();
        _publisher.PublishState();
        _publisher.PublishStatus();
        return 0;
    }

    private int Fail(string code, Exception ex)
    {
        _log.WriteLine($"{ex.GetType().Name}: {ex.Message}");
        _fault = new StatusError(code, ex.Message);
        _publisher.PublishStatus();
        return 1;
    }

    /// <summary>Runs until the overlay says stop, closes stdin, or <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task<int> RunInteractiveAsync(TextReader stdin, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = GuardAsync(() => LoadRulesAsync(stop.Token)); // not awaited at the end: reading the export can't be interrupted, and the host must exit within a second
        var background = new[]
        {
            GuardAsync(() => RunSourceAsync(stop.Token)),
            GuardAsync(() => _publisher.RunAsync(stop.Token)),
            GuardAsync(() => _review.RunAsync(stop.Token)),
            GuardAsync(() => _team.RunAsync(stop.Token)),
            GuardAsync(() => _predictions.RunAsync(stop.Token)),
        };
        try
        {
            await CommandReader.ReadAsync(stdin, _writer, stop.Token, id => _ = _advice.AskAsync(id)); // answered in its own time: the key must not wait for the advisor
        }
        finally
        {
            await stop.CancelAsync();
            await StopAsync(background);
            CompleteSafely();
        }
        return 0;
    }

    /// <summary>The last scenario's file is written whatever else went wrong on the way out.</summary>
    private void CompleteSafely()
    {
        try
        {
            _pipeline.Complete();
        }
        catch (Exception ex)
        {
            _log.WriteLine($"Writing the last scenario file failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private Task LoadRulesAsync(CancellationToken cancellationToken) =>
        _rules.LoadAsync(_options.RulesDirectory, RulesHolder.DefaultLoad(_options.Ruleset), _log, cancellationToken);

    private async Task RunSourceAsync(CancellationToken cancellationToken)
    {
        if (_follower is { } follower)
        {
            await follower.RunAsync(cancellationToken);
            return;
        }
        await new JournalReplayer(_options.JournalFile!, TimeSpan.FromMilliseconds(_options.PhaseDelayMs), _pipeline, _time).RunAsync(cancellationToken);
        _pipeline.Complete(); // the file has ended, so its last scenario is final now, not when the host exits
    }

    /// <summary>
    /// Turns a background task's failure into a status error and a log line instead of an unobserved exception. The work starts on the
    /// thread pool, so a slow first look at a network share can't delay the stdin loop or the first status.
    /// </summary>
    private async Task GuardAsync(Func<Task> work)
    {
        try
        {
            await Task.Yield();
            await work();
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }
        catch (Exception ex)
        {
            _log.WriteLine($"{ex.GetType().Name}: {ex.Message}");
            _fault = new StatusError(ex is FileNotFoundException or DirectoryNotFoundException ? "replay-file-missing" : "host-internal", ex.Message);
        }
    }

    private async Task StopAsync(Task[] background)
    {
        try
        {
            await Task.WhenAll(background).WaitAsync(StopTimeout);
        }
        catch (TimeoutException)
        {
            _log.WriteLine("A background task didn't stop within a second; exiting anyway.");
        }
        catch (Exception ex)
        {
            _log.WriteLine($"A background task ended with an error: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
