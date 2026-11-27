using System.Text;
using GhCoach.Host.Journal;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.Journal;

/// <summary>
/// Following the plugin's journal folder with real files: newest file wins, appended lines arrive, half-written lines wait,
/// and a missing or locked file becomes a status error that is retried (docs/phase-1-plan.md §3.1).
/// </summary>
public sealed class JournalFollowerTests : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-follower-tests", Guid.NewGuid().ToString("N"));

    public JournalFollowerTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Another test class's folder may still be in use; temp files are cleaned up by the OS eventually.
        }
    }

    private sealed class Recorder : IJournalConsumer
    {
        public List<string> Events { get; } = [];

        public int Dropped { get; private set; }

        public void FileOpened(string fileName) => Events.Add("open:" + fileName);

        public void LinesRead(IReadOnlyList<string> lines) => Events.AddRange(lines.Select(line => "line:" + line));

        public void LinesDropped(int count) => Dropped += count;
    }

    private string PathOf(string name) => Path.Combine(_directory, name);

    private void Write(string name, string text) => File.WriteAllText(PathOf(name), text, new UTF8Encoding(false));

    private void Append(string name, string text) => File.AppendAllText(PathOf(name), text, new UTF8Encoding(false));

    private (JournalFollower Follower, Recorder Recorder) Create(string? directory = null, TimeProvider? time = null)
    {
        var recorder = new Recorder();
        return (new JournalFollower(directory ?? _directory, time ?? TimeProvider.System, recorder), recorder);
    }

    [Fact]
    public void Reads_every_line_of_the_newest_journal_from_the_start()
    {
        Write("journal-20261119-100000-1.ndjson", "old\n");
        Write("journal-20261119-110000-2.ndjson", "a\nb\n");
        Write("notes.txt", "ignored\n");
        var (follower, recorder) = Create();

        var next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-20261119-110000-2.ndjson", "line:a", "line:b"], recorder.Events);
        Assert.Equal(PollInterval, next);
        Assert.Equal(("journal-20261119-110000-2.ndjson", null), (follower.Status.File, follower.Status.Error));
    }

    [Fact]
    public void Picks_up_lines_appended_later_and_holds_a_half_written_line_until_it_is_complete()
    {
        Write("journal-20261119-100000-1.ndjson", "a\nhalf");
        var (follower, recorder) = Create();
        follower.Poll(TestContext.Current.CancellationToken);

        Append("journal-20261119-100000-1.ndjson", "-done\nb\n");
        follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:a", "line:half-done", "line:b"], recorder.Events);
    }

    [Fact]
    public void Finishes_the_old_journal_before_switching_to_a_newer_one()
    {
        Write("journal-20261119-100000-1.ndjson", "a\n");
        var (follower, recorder) = Create();
        follower.Poll(TestContext.Current.CancellationToken);

        Append("journal-20261119-100000-1.ndjson", "last of old\n");
        Write("journal-20261119-120000-9.ndjson", "first of new\n");
        follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                "open:journal-20261119-100000-1.ndjson", "line:a",
                "line:last of old",
                "open:journal-20261119-120000-9.ndjson", "line:first of new",
            ],
            recorder.Events);
    }

    [Fact]
    public void Waits_without_an_error_while_the_folder_has_no_journal()
    {
        var (follower, recorder) = Create();

        var next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Empty(recorder.Events);
        Assert.Equal(PollInterval, next);
        Assert.Equal((null, null), (follower.Status.File, follower.Status.Error));
    }

    [Fact]
    public void Reports_a_missing_folder_as_an_error_and_recovers_when_it_appears()
    {
        var missing = Path.Combine(_directory, "not-there-yet");
        var (follower, recorder) = Create(missing);

        var next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal("journal-folder-missing", follower.Status.Error!.Code);
        Assert.Equal(RetryInterval, next);

        Directory.CreateDirectory(missing);
        File.WriteAllText(Path.Combine(missing, "journal-20261119-100000-1.ndjson"), "a\n");
        next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Null(follower.Status.Error);
        Assert.Equal(PollInterval, next);
        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:a"], recorder.Events);
    }

    [Fact]
    public async Task Reads_a_journal_that_the_game_still_has_open_for_writing()
    {
        await using var writer = new FileStream(PathOf("journal-20261119-100000-1.ndjson"), FileMode.Create, FileAccess.Write, FileShare.Read);
        await writer.WriteAsync("a\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await writer.FlushAsync(TestContext.Current.CancellationToken);
        var (follower, recorder) = Create();
        follower.Poll(TestContext.Current.CancellationToken);

        await writer.WriteAsync("b\n"u8.ToArray(), TestContext.Current.CancellationToken);
        await writer.FlushAsync(TestContext.Current.CancellationToken);
        follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:a", "line:b"], recorder.Events);
    }

    [Fact]
    public async Task Reports_a_locked_journal_as_an_error_and_reads_it_from_the_start_once_it_is_free()
    {
        var path = PathOf("journal-20261119-100000-1.ndjson");
        var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        writer.Write("a\n"u8);
        writer.Flush();
        var (follower, recorder) = Create();

        var next = follower.Poll(TestContext.Current.CancellationToken);
        Assert.Equal(("journal-unreadable", RetryInterval), (follower.Status.Error!.Code, next));
        Assert.Empty(recorder.Events);

        await writer.DisposeAsync();
        next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Null(follower.Status.Error);
        Assert.Equal(PollInterval, next);
        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:a"], recorder.Events);
    }

    private sealed class FlakyConsumer : IJournalConsumer
    {
        private bool _thrown;

        public List<string> Events { get; } = [];

        public void FileOpened(string fileName) => Events.Add("open:" + fileName);

        public void LinesRead(IReadOnlyList<string> lines)
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new InvalidOperationException("the consumer failed");
            }
            Events.AddRange(lines.Select(line => "line:" + line));
        }

        public void LinesDropped(int count)
        {
        }
    }

    [Fact]
    public void Reports_a_failing_consumer_and_starts_the_file_again_on_the_next_look()
    {
        Write("journal-20261119-100000-1.ndjson", "a\n");
        var consumer = new FlakyConsumer();
        var follower = new JournalFollower(_directory, TimeProvider.System, consumer);

        var next = follower.Poll(TestContext.Current.CancellationToken);
        Assert.Equal(("host-internal", RetryInterval), (follower.Status.Error!.Code, next));

        next = follower.Poll(TestContext.Current.CancellationToken);

        Assert.Null(follower.Status.Error);
        Assert.Equal(PollInterval, next);
        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "open:journal-20261119-100000-1.ndjson", "line:a"], consumer.Events);
    }

    [Fact]
    public void Stays_on_the_current_journal_when_the_newest_file_disappears_and_an_older_one_is_left()
    {
        Write("journal-20261119-100000-1.ndjson", "old\n");
        Write("journal-20261119-120000-2.ndjson", "new\n");
        var (follower, recorder) = Create();
        follower.Poll(TestContext.Current.CancellationToken);

        File.Delete(PathOf("journal-20261119-120000-2.ndjson"));
        follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-20261119-120000-2.ndjson", "line:new"], recorder.Events);
    }

    [Fact]
    public void Counts_lines_that_were_too_long_to_keep()
    {
        Write("journal-20261119-100000-1.ndjson", new string('x', 64) + "\nok\n");
        var recorder = new Recorder();
        var follower = new JournalFollower(_directory, TimeProvider.System, recorder, maxLineBytes: 16);

        follower.Poll(TestContext.Current.CancellationToken);

        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:ok"], recorder.Events);
        Assert.Equal(1, recorder.Dropped);
    }

    [Fact]
    public async Task Run_polls_every_hundred_milliseconds_until_cancelled()
    {
        Write("journal-20261119-100000-1.ndjson", "a\n");
        var time = new FakeTimeProvider();
        var (follower, recorder) = Create(time: time);
        using var cancellation = new CancellationTokenSource();

        var run = follower.RunAsync(cancellation.Token);
        Assert.Equal(["open:journal-20261119-100000-1.ndjson", "line:a"], recorder.Events); // the first poll happens at once

        Append("journal-20261119-100000-1.ndjson", "b\n");
        time.Advance(PollInterval);
        await WaitForAsync(() => recorder.Events.Count == 3);
        Assert.Equal("line:b", recorder.Events[2]);

        await cancellation.CancelAsync();
        await run; // a normal end, not an exception
    }

    [Fact]
    public async Task Run_retries_a_missing_folder_every_two_seconds()
    {
        var missing = Path.Combine(_directory, "later");
        var time = new FakeTimeProvider();
        var (follower, recorder) = Create(missing, time);
        using var cancellation = new CancellationTokenSource();
        var run = follower.RunAsync(cancellation.Token);
        Assert.Equal("journal-folder-missing", follower.Status.Error!.Code);

        Directory.CreateDirectory(missing);
        File.WriteAllText(Path.Combine(missing, "journal-20261119-100000-1.ndjson"), "a\n");
        time.Advance(PollInterval); // too early: the retry interval is two seconds
        Assert.Empty(recorder.Events);
        time.Advance(RetryInterval);
        await WaitForAsync(() => recorder.Events.Count == 2);

        await cancellation.CancelAsync();
        await run;
    }

    [Fact]
    public async Task Stops_cleanly_when_cancelled_before_it_starts()
    {
        var (follower, _) = Create();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await follower.RunAsync(cancellation.Token);
    }

    [Fact]
    public void Rejects_missing_arguments_and_a_zero_line_limit()
    {
        Assert.Throws<ArgumentException>(() => new JournalFollower("", TimeProvider.System, new Recorder()));
        Assert.Throws<ArgumentNullException>(() => new JournalFollower(_directory, null!, new Recorder()));
        Assert.Throws<ArgumentNullException>(() => new JournalFollower(_directory, TimeProvider.System, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JournalFollower(_directory, TimeProvider.System, new Recorder(), maxLineBytes: 0));
    }

    /// <summary>The follower reads on a thread-pool thread after a fake-time tick, so wait (briefly) for its effect.</summary>
    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the follower.");
            await Task.Delay(10);
        }
    }
}
