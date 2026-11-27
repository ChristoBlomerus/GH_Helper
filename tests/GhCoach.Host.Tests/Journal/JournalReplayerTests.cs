using System.Text;
using GhCoach.Host.Journal;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.Journal;

/// <summary>A saved journal fed through the same splitter and consumer as a live one, instantly or paced by phase lines (docs/phase-1-plan.md §3.1).</summary>
public sealed class JournalReplayerTests : IDisposable
{
    private const string PhaseLine = "{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":1}";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-replayer-tests", Guid.NewGuid().ToString("N"));

    public JournalReplayerTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private sealed class Recorder : IJournalConsumer
    {
        private readonly object _gate = new();
        private readonly List<string> _events = [];
        private int _dropped;

        public string[] Events
        {
            get
            {
                lock (_gate)
                    return [.. _events];
            }
        }

        public int Dropped => Volatile.Read(ref _dropped);

        public void FileOpened(string fileName)
        {
            lock (_gate)
                _events.Add("open:" + fileName);
        }

        public void LinesRead(IReadOnlyList<string> lines)
        {
            lock (_gate)
                _events.AddRange(lines.Select(line => "line:" + line));
        }

        public void LinesDropped(int count) => Interlocked.Add(ref _dropped, count);
    }

    private string Journal(string text)
    {
        var path = Path.Combine(_directory, "journal-test.ndjson");
        File.WriteAllText(path, text, new UTF8Encoding(false));
        return path;
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the replayer.");
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Instant_replay_opens_the_file_and_delivers_every_line_in_order()
    {
        var recorder = new Recorder();
        var path = Journal($"a\r\n{PhaseLine}\n\nb\n");

        await new JournalReplayer(path, TimeSpan.Zero, recorder, TimeProvider.System).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-test.ndjson", "line:a", "line:" + PhaseLine, "line:b"], recorder.Events);
    }

    [Fact]
    public async Task Delivers_a_last_line_that_has_no_newline_because_a_saved_file_is_complete()
    {
        var recorder = new Recorder();
        var path = Journal("a\nunfinished");

        await new JournalReplayer(path, TimeSpan.Zero, recorder, TimeProvider.System).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-test.ndjson", "line:a", "line:unfinished"], recorder.Events);
    }

    [Fact]
    public async Task Waits_after_each_phase_line_when_a_delay_is_set()
    {
        var recorder = new Recorder();
        var time = new FakeTimeProvider();
        var path = Journal($"a\n{PhaseLine}\nb\n{PhaseLine}\nc\n");
        var run = new JournalReplayer(path, TimeSpan.FromMilliseconds(300), recorder, time).RunAsync(TestContext.Current.CancellationToken);

        await WaitForAsync(() => recorder.Events.Length == 3);
        Assert.Equal(["open:journal-test.ndjson", "line:a", "line:" + PhaseLine], recorder.Events); // paused after the phase line

        await AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(300), () => recorder.Events.Length >= 5);
        Assert.Equal("line:b", recorder.Events[3]);

        await AdvanceUntilAsync(time, TimeSpan.FromMilliseconds(300), () => run.IsCompleted);
        await run;
        Assert.Equal("line:c", recorder.Events[^1]);
    }

    /// <summary>The replayer registers its delay on another thread, so advance until it has noticed (an early advance would be missed).</summary>
    private static async Task AdvanceUntilAsync(FakeTimeProvider time, TimeSpan step, Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the replayer.");
            time.Advance(step);
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task Counts_lines_that_were_too_long_to_keep()
    {
        var recorder = new Recorder();
        var path = Journal(new string('x', 100) + "\nok\n");

        await new JournalReplayer(path, TimeSpan.Zero, recorder, TimeProvider.System, maxLineBytes: 16).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-test.ndjson", "line:ok"], recorder.Events);
        Assert.Equal(1, recorder.Dropped);
    }

    [Fact]
    public async Task Stops_with_a_cancellation_while_waiting_between_phases()
    {
        var recorder = new Recorder();
        using var cancellation = new CancellationTokenSource();
        var path = Journal($"{PhaseLine}\nb\n");
        var run = new JournalReplayer(path, TimeSpan.FromSeconds(30), recorder, new FakeTimeProvider()).RunAsync(cancellation.Token);
        await WaitForAsync(() => recorder.Events.Length == 2);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task Reports_a_missing_file()
    {
        var replayer = new JournalReplayer(Path.Combine(_directory, "nope.ndjson"), TimeSpan.Zero, new Recorder(), TimeProvider.System);

        await Assert.ThrowsAsync<FileNotFoundException>(() => replayer.RunAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Rejects_missing_arguments_and_a_negative_delay()
    {
        var consumer = new Recorder();

        Assert.Throws<ArgumentException>(() => new JournalReplayer("", TimeSpan.Zero, consumer, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() => new JournalReplayer("f", TimeSpan.Zero, null!, TimeProvider.System));
        Assert.Throws<ArgumentNullException>(() => new JournalReplayer("f", TimeSpan.Zero, consumer, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JournalReplayer("f", TimeSpan.FromMilliseconds(-1), consumer, TimeProvider.System));
    }
}
