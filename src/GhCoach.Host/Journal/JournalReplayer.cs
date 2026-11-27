namespace GhCoach.Host.Journal;

/// <summary>
/// Feeds a saved journal to a consumer exactly as the follower feeds a live one: the same bytes-to-lines splitter, the same calls.
/// With a delay it waits after each phase line so the overlay moves like a game being played; with none it goes as fast as it can.
/// </summary>
public sealed class JournalReplayer
{
    private const int ReadBufferBytes = 64 * 1024;
    private const string PhaseMarker = "\"kind\":\"phase\"";

    private readonly string _file;
    private readonly TimeSpan _phaseDelay;
    private readonly IJournalConsumer _consumer;
    private readonly TimeProvider _time;
    private readonly int _maxLineBytes;

    /// <param name="phaseDelay">How long to wait after each phase line; zero replays instantly.</param>
    public JournalReplayer(string file, TimeSpan phaseDelay, IJournalConsumer consumer, TimeProvider time, int maxLineBytes = LineSplitter.DefaultMaxLineBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentOutOfRangeException.ThrowIfLessThan(phaseDelay, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(consumer);
        ArgumentNullException.ThrowIfNull(time);
        _file = file;
        _phaseDelay = phaseDelay;
        _consumer = consumer;
        _time = time;
        _maxLineBytes = maxLineBytes;
    }

    /// <exception cref="FileNotFoundException">The journal doesn't exist.</exception>
    /// <exception cref="OperationCanceledException">Cancelled before the end of the file.</exception>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, ReadBufferBytes, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var splitter = new LineSplitter(_maxLineBytes);
        var buffer = new byte[ReadBufferBytes];
        var reportedDropped = 0;

        _consumer.FileOpened(Path.GetFileName(_file));
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await DeliverAsync(splitter.Append(buffer.AsSpan(0, read)), cancellationToken);
            if (splitter.OversizedLines > reportedDropped)
            {
                _consumer.LinesDropped(splitter.OversizedLines - reportedDropped);
                reportedDropped = splitter.OversizedLines;
            }
        }

        // A saved file is finished, so a last line without a newline is a whole line (a hand-edited or crash-cut journal).
        if (splitter.Flush() is { } tail)
            await DeliverAsync([tail], cancellationToken);
    }

    private async Task DeliverAsync(IReadOnlyList<string> lines, CancellationToken cancellationToken)
    {
        if (_phaseDelay == TimeSpan.Zero)
        {
            if (lines.Count > 0)
                _consumer.LinesRead(lines);
            return;
        }

        foreach (var line in lines)
        {
            _consumer.LinesRead([line]);
            if (line.Contains(PhaseMarker, StringComparison.Ordinal))
                await Task.Delay(_phaseDelay, _time, cancellationToken);
        }
    }
}
