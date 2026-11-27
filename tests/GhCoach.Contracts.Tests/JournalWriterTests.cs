using GhCoach.Contracts;

namespace GhCoach.Contracts.Tests;

/// <summary>A bounded background writer: the game thread only enqueues and never waits on the disk.</summary>
public sealed class JournalWriterTests
{
    [Fact]
    public void Writes_lines_in_order_and_flushes_on_dispose()
    {
        var sink = new StringWriter();

        using (var writer = new JournalWriter(sink, capacity: 100))
        {
            Assert.True(writer.TryWrite("one"));
            Assert.True(writer.TryWrite("two"));
            Assert.True(writer.TryWrite("three"));
        }

        Assert.Equal(new[] { "one", "two", "three" }, sink.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Drops_lines_instead_of_blocking_when_the_queue_is_full()
    {
        using var gate = new ManualResetEventSlim();
        var sink = new BlockingWriter(gate);
        var writer = new JournalWriter(sink, capacity: 2);

        var accepted = Enumerable.Range(0, 10).Count(i => writer.TryWrite($"line {i}"));
        Assert.True(writer.Dropped >= 7);
        Assert.Equal(10, accepted + writer.Dropped);

        gate.Set();
        writer.Dispose();
        Assert.Equal(accepted, sink.Lines);
    }

    [Fact]
    public void Ignores_writes_after_dispose()
    {
        var writer = new JournalWriter(new StringWriter(), capacity: 10);
        writer.Dispose();

        Assert.False(writer.TryWrite("late"));
    }

    [Fact]
    public void Dispose_can_be_called_twice()
    {
        var writer = new JournalWriter(new StringWriter(), capacity: 10);

        writer.Dispose();
        writer.Dispose();
    }

    [Fact]
    public void Keeps_going_when_the_sink_throws()
    {
        var sink = new ThrowingOnceWriter();
        using (var writer = new JournalWriter(sink, capacity: 10))
        {
            writer.TryWrite("first");
            writer.TryWrite("second");
        }

        Assert.Equal(new[] { "second" }, sink.Written);
    }

    [Fact]
    public void Keeps_going_when_the_sink_throws_any_exception_and_reports_the_fault()
    {
        var sink = new ThrowingOnceWriter(new UnauthorizedAccessException("denied"));
        JournalWriter writer;
        using (writer = new JournalWriter(sink, capacity: 10))
        {
            writer.TryWrite("first");
            writer.TryWrite("second");
        }

        Assert.Contains("second", sink.Written);
        Assert.Equal(1, writer.Failed);
    }

    [Fact]
    public void Dispose_does_not_hang_on_a_stalled_sink()
    {
        using var gate = new ManualResetEventSlim();
        var writer = new JournalWriter(new BlockingWriter(gate), capacity: 10, shutdownTimeout: TimeSpan.FromMilliseconds(200));
        writer.TryWrite("stuck");
        var watch = System.Diagnostics.Stopwatch.StartNew();

        writer.Dispose();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        gate.Set();
    }

    [Fact]
    public void Creates_the_folder_and_appends_to_the_file()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ghcoach-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "nested", "journal.ndjson");
        try
        {
            using (var writer = JournalWriter.ForFile(path))
                writer.TryWrite("{\"a\":1}");
            using (var writer = JournalWriter.ForFile(path))
                writer.TryWrite("{\"a\":2}");

            Assert.Equal(new[] { "{\"a\":1}", "{\"a\":2}" }, File.ReadAllLines(path));
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Rejects_a_bad_capacity() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new JournalWriter(new StringWriter(), capacity: 0));

    private sealed class BlockingWriter(ManualResetEventSlim gate) : StringWriter
    {
        private int _lines;

        public int Lines => Volatile.Read(ref _lines);

        public override void WriteLine(string? value)
        {
            gate.Wait();
            Interlocked.Increment(ref _lines);
        }
    }

    private sealed class ThrowingOnceWriter(Exception? failure = null) : TextWriter
    {
        private bool _thrown;

        public List<string> Written { get; } = [];

        public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

        public override void WriteLine(string? value)
        {
            if (!_thrown)
            {
                _thrown = true;
                throw failure ?? new IOException("disk full");
            }
            if (!string.IsNullOrEmpty(value))
                Written.Add(value);
        }
    }
}
