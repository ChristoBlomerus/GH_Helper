using System.Collections.Concurrent;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// Appends lines to a journal on a background thread. <see cref="TryWrite"/> never blocks: when the queue is full the line
/// is dropped and counted, so a slow disk can't stall the game.
/// </summary>
public sealed class JournalWriter : IDisposable
{
    private readonly BlockingCollection<string> _queue;
    private readonly TextWriter _sink;
    private readonly Thread _thread;
    private readonly TimeSpan _shutdownTimeout;
    private int _dropped;
    private int _failed;
    private int _disposed;

    /// <param name="shutdownTimeout">How long <see cref="Dispose"/> waits for queued lines to be written; default 2 seconds.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is less than 1.</exception>
    public JournalWriter(TextWriter sink, int capacity = 10_000, TimeSpan? shutdownTimeout = null)
    {
        if (sink is null)
            throw new ArgumentNullException(nameof(sink));
        if (capacity < 1)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        _shutdownTimeout = shutdownTimeout ?? TimeSpan.FromSeconds(2);
        _sink = sink;
        _queue = new BlockingCollection<string>(capacity);
        _thread = new Thread(Run) { IsBackground = true, Name = "GhCoach journal" };
        _thread.Start();
    }

    /// <summary>Lines dropped because the queue was full.</summary>
    public int Dropped => Volatile.Read(ref _dropped);

    /// <summary>Lines the sink failed to write (full disk, denied access, …).</summary>
    public int Failed => Volatile.Read(ref _failed);

    /// <summary>Opens <paramref name="path"/> for appending, creating its folder.</summary>
    public static JournalWriter ForFile(string path, int capacity = 10_000)
    {
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
            Directory.CreateDirectory(folder);
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        try
        {
            return new JournalWriter(new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true }, capacity);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <returns>False when the line was dropped: the queue was full, or the writer is disposed.</returns>
    public bool TryWrite(string line)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return false;
        try
        {
            if (_queue.TryAdd(line))
                return true;
        }
        catch (InvalidOperationException)
        {
            return false; // completed by a concurrent Dispose
        }
        Interlocked.Increment(ref _dropped);
        return false;
    }

    private void Run()
    {
        var brokenLine = false;
        foreach (var line in _queue.GetConsumingEnumerable())
        {
            try
            {
                if (brokenLine)
                    _sink.WriteLine(); // a failed write may have left half a line: end it so this one stays whole
                brokenLine = false;
                _sink.WriteLine(line);
            }
            catch (Exception)
            {
                // Keep running whatever went wrong: later lines may still succeed, and a dead thread would drop everything silently.
                brokenLine = true;
                Interlocked.Increment(ref _failed);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _queue.CompleteAdding();
        // A stalled sink (network share, full disk) must not hang game shutdown: give up, and leave the sink to the process exit.
        if (!_thread.Join(_shutdownTimeout))
            return;
        try
        {
            _sink.Flush();
        }
        catch (Exception)
        {
            Interlocked.Increment(ref _failed);
        }
        finally
        {
            _sink.Dispose();
            _queue.Dispose();
        }
    }
}
