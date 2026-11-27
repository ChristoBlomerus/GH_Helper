using System.Text.Json;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>What goes on stdout and when: state at most four times a second and only when something changed, status every second (docs/phase-1-plan.md §3.1–3.2).</summary>
public sealed class StatePublisherTests : IDisposable
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    private readonly string _sessions = Path.Combine(Path.GetTempPath(), "ghcoach-publisher-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
    private readonly StringWriter _stdout = new() { NewLine = "\n" };
    private readonly StringWriter _log = new();
    private readonly RulesHolder _rules = new();
    private readonly JournalPipeline _pipeline;
    private StatusError? _error;

    public StatePublisherTests() => _pipeline = new JournalPipeline(_rules, new SessionDumper(_sessions, TextWriter.Null), _time);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_sessions, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
    }

    private StatePublisher Create() => new(_pipeline, _rules, () => _error, new ProtocolWriter(_stdout), _time, _log);

    private JsonElement[] Messages(string? type = null)
    {
        var lines = _stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [.. lines.Select(line => JsonDocument.Parse(line).RootElement.Clone()).Where(json => type is null || json.GetProperty("type").GetString() == type)];
    }

    private void Feed(params string[] lines)
    {
        _pipeline.FileOpened("journal-1.ndjson");
        _pipeline.LinesRead(lines);
    }

    private static string Phase(string name, int round, long? t = null) =>
        $"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}{(t is { } time ? $",\"t\":{time}" : "")}}}";

    [Fact]
    public void Sends_a_state_message_with_the_whole_tile_state_and_a_rising_sequence_number()
    {
        var publisher = Create();
        Feed(Phase(Select, 3));

        publisher.PublishState();
        _pipeline.LinesRead([Phase("Action", 3)]);
        publisher.PublishState();

        var states = Messages("state");
        Assert.Equal([1L, 2L], states.Select(state => state.GetProperty("seq").GetInt64()));
        Assert.Equal(1, states[0].GetProperty("v").GetInt32());
        Assert.Equal(3, states[1].GetProperty("scenario").GetProperty("round").GetInt32());
        Assert.Equal("Action", states[1].GetProperty("scenario").GetProperty("phase").GetString());
        foreach (var tile in new[] { "board", "damage", "support", "pace", "deck" })
            Assert.Equal(JsonValueKind.Object, states[1].GetProperty("tiles").GetProperty(tile).ValueKind);
    }

    [Fact]
    public void Sends_nothing_when_nothing_changed_or_there_is_no_scenario_yet()
    {
        var publisher = Create();

        publisher.PublishState();
        Feed(Phase(Select, 1));
        publisher.PublishState();
        publisher.PublishState();

        Assert.Single(Messages("state"));
    }

    [Fact]
    public void Reports_the_journal_the_rules_and_the_lag_in_status()
    {
        var publisher = Create();
        Feed(Phase(Select, 1, t: 9_700), "garbage");
        publisher.PublishState(); // measures the lag

        publisher.PublishStatus();

        var status = Messages("status").Single();
        var journal = status.GetProperty("journal");
        Assert.Equal(("journal-1.ndjson", 2, 1, 300), (journal.GetProperty("file").GetString(), journal.GetProperty("lines").GetInt32(), journal.GetProperty("badLines").GetInt32(), journal.GetProperty("lagMs").GetInt32()));
        Assert.Equal("loading", status.GetProperty("rules").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("error").ValueKind);
    }

    [Fact]
    public void Reports_no_journal_and_the_followers_error_before_a_file_opens()
    {
        _error = new StatusError("journal-folder-missing", "The journal folder doesn't exist yet.");

        Create().PublishStatus();

        var status = Messages("status").Single();
        Assert.Equal(JsonValueKind.Null, status.GetProperty("journal").ValueKind);
        Assert.Equal("journal-folder-missing", status.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Sends_status_and_state_at_once_when_it_starts()
    {
        var publisher = Create();
        using var cancellation = new CancellationTokenSource();
        Feed(Phase(Select, 1));

        var run = publisher.RunAsync(cancellation.Token);

        Assert.Single(Messages("status"));
        Assert.Single(Messages("state"));
        await cancellation.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Publishes_changes_every_quarter_second_and_status_every_second()
    {
        var publisher = Create();
        using var cancellation = new CancellationTokenSource();
        Feed(Phase(Select, 1));
        var run = publisher.RunAsync(cancellation.Token);

        _pipeline.LinesRead([Phase("Action", 1)]);
        await AdvanceUntilAsync(() => Messages("state").Length >= 2);
        await AdvanceUntilAsync(() => Messages("status").Length >= 2);

        await cancellation.CancelAsync();
        await run;
    }

    [Fact]
    public void Summarises_the_lag_in_the_log_once_a_minute_with_the_time_it_was_written()
    {
        var publisher = Create(); // the host starts at 10 000
        _time.Advance(TimeSpan.FromMilliseconds(1_500));
        Feed(Phase(Select, 1, t: 10_500));
        publisher.PublishState(); // lag 1000
        _time.Advance(TimeSpan.FromMilliseconds(400));
        _pipeline.LinesRead([Phase("Action", 1, t: 11_800)]);
        publisher.PublishState(); // lag 100

        publisher.LogLag();

        var line = _log.ToString();
        Assert.StartsWith("[1970-01-01 00:00:11Z] lag over 2 publishes: p50 100 ms, p95 1000 ms", line, StringComparison.Ordinal);
        Assert.DoesNotContain("catch-up", line, StringComparison.Ordinal);
        publisher.LogLag(); // nothing new to report
        Assert.Single(_log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Leaves_lines_written_before_the_host_started_out_of_the_lag_and_says_so()
    {
        var publisher = Create(); // the host starts at 10 000
        _time.Advance(TimeSpan.FromMilliseconds(1_500));
        Feed(Phase(Select, 1, t: 9_000)); // an old journal read from its start: 2.5 s "late", but only because the host wasn't there
        publisher.PublishState();
        _pipeline.LinesRead([Phase("Action", 1, t: 11_300)]);
        publisher.PublishState(); // lag 200, a real sample

        publisher.LogLag();

        var line = _log.ToString();
        Assert.Contains("lag over 1 publishes: p50 200 ms, p95 200 ms", line, StringComparison.Ordinal);
        Assert.Contains("1 catch-up read of lines written before the host started left out", line, StringComparison.Ordinal);
    }

    [Fact]
    public void Reports_a_minute_of_only_catch_up_reads_without_a_percentile()
    {
        var publisher = Create();
        _time.Advance(TimeSpan.FromMilliseconds(1_500));
        Feed(Phase(Select, 1, t: 9_000));
        publisher.PublishState();

        publisher.LogLag();

        var line = _log.ToString();
        Assert.Contains("1 catch-up read of lines written before the host started, not counted", line, StringComparison.Ordinal);
        Assert.DoesNotContain("p95", line, StringComparison.Ordinal);
    }

    private sealed class ClosedPipeWriter : StringWriter
    {
        public override void Write(string? value) => throw new IOException("The pipe has been ended.");
    }

    [Fact]
    public async Task Ends_quietly_when_stdout_is_closed()
    {
        var publisher = new StatePublisher(_pipeline, _rules, () => null, new ProtocolWriter(new ClosedPipeWriter()), _time, _log);

        await publisher.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.Contains("stdout", _log.ToString());
    }

    [Fact]
    public async Task Keeps_going_and_reports_when_producing_a_message_fails()
    {
        var faults = new List<Exception>();
        var publisher = new StatePublisher(_pipeline, _rules, () => throw new InvalidOperationException("boom"), new ProtocolWriter(_stdout), _time, _log, faults.Add);
        using var cancellation = new CancellationTokenSource();

        var run = publisher.RunAsync(cancellation.Token);
        Assert.False(run.IsCompleted); // the first failure didn't end the loop
        await cancellation.CancelAsync();
        await run;

        Assert.Equal("boom", faults[0].Message);
    }

    private async Task AdvanceUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the publisher.");
            _time.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(10);
        }
    }
}
