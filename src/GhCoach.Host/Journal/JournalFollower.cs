using GhCoach.Host.Protocol;

namespace GhCoach.Host.Journal;

/// <summary>What the follower is doing, for the status message.</summary>
/// <param name="File">The journal file being read, or null when none is open.</param>
/// <param name="Error">Why it can't read, or null when it can (waiting for a journal to appear is not an error).</param>
public sealed record FollowerStatus(string? File, StatusError? Error);

/// <summary>
/// Follows the plugin's journal folder (docs/phase-1-plan.md §3.1): reads the newest <c>journal-*.ndjson</c> from its start to its end
/// every 100 ms, switches to a newer file once the old one is finished, and turns a missing folder or an unreadable file into a status
/// error retried every 2 seconds. It never trusts file lengths or directory sizes, which a network share caches: it just reads until the
/// stream says there is nothing more, again and again.
/// </summary>
public sealed class JournalFollower
{
    public const string FilePattern = "journal-*.ndjson";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    private const int ReadBufferBytes = 64 * 1024;

    private readonly string _directory;
    private readonly TimeProvider _time;
    private readonly IJournalConsumer _consumer;
    private readonly int _maxLineBytes;
    private readonly byte[] _buffer = new byte[ReadBufferBytes];

    private FileStream? _stream;
    private string? _fileName;
    private LineSplitter _splitter;
    private int _reportedDropped;
    private FollowerStatus _status = new(null, null);

    public JournalFollower(string directory, TimeProvider time, IJournalConsumer consumer, int maxLineBytes = LineSplitter.DefaultMaxLineBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(consumer);
        _directory = directory;
        _time = time;
        _consumer = consumer;
        _maxLineBytes = maxLineBytes;
        _splitter = new LineSplitter(maxLineBytes); // validates the limit
    }

    /// <summary>The latest state; safe to read from another thread.</summary>
    public FollowerStatus Status => Volatile.Read(ref _status);

    /// <summary>Polls until cancelled. Cancellation is a normal end.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                var wait = Poll(cancellationToken);
                await Task.Delay(wait, _time, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Asked to stop.
        }
        finally
        {
            CloseStream();
        }
    }

    /// <summary>One look at the folder: read what is new, switch files if a newer one appeared.</summary>
    /// <returns>How long to wait before the next look.</returns>
    public TimeSpan Poll(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!Directory.Exists(_directory))
            {
                CloseStream();
                SetStatus(new StatusError("journal-folder-missing", "The journal folder doesn't exist yet."));
                return RetryInterval;
            }

            var newest = NewestJournal();
            if (_stream is not null && newest is not null && string.CompareOrdinal(newest, _fileName) > 0)
            {
                // Only a newer journal replaces the one being read; if the newest file was deleted, an older one left behind is not "new".
                ReadToEnd(cancellationToken); // finish the old journal first
                CloseStream();
            }
            if (_stream is null && newest is not null)
                Open(newest);
            if (_stream is not null)
                ReadToEnd(cancellationToken);

            SetStatus(null);
            return PollInterval;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next look opens the file again and reads it from the start, so the consumer is told to start over then.
            CloseStream();
            SetStatus(new StatusError("journal-unreadable", ex.Message));
            return RetryInterval;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The consumer failed on something in the file. Following must not end for good because of it: report it and read again.
            CloseStream();
            SetStatus(new StatusError("host-internal", ex.Message));
            return RetryInterval;
        }
    }

    private string? NewestJournal() =>
        Directory.EnumerateFiles(_directory, FilePattern)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Max(StringComparer.Ordinal); // journal-yyyyMMdd-HHmmss-<pid>: the latest launch sorts last

    private void Open(string fileName)
    {
        _stream = new FileStream(Path.Combine(_directory, fileName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1);
        _fileName = fileName;
        _splitter = new LineSplitter(_maxLineBytes);
        _reportedDropped = 0;
        _consumer.FileOpened(fileName);
    }

    private void ReadToEnd(CancellationToken cancellationToken)
    {
        int read;
        while ((read = _stream!.Read(_buffer, 0, _buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lines = _splitter.Append(_buffer.AsSpan(0, read));
            if (lines.Count > 0)
                _consumer.LinesRead(lines);
            if (_splitter.OversizedLines > _reportedDropped)
            {
                _consumer.LinesDropped(_splitter.OversizedLines - _reportedDropped);
                _reportedDropped = _splitter.OversizedLines;
            }
        }
    }

    private void CloseStream()
    {
        _stream?.Dispose();
        _stream = null;
        _fileName = null;
    }

    private void SetStatus(StatusError? error) => Volatile.Write(ref _status, new FollowerStatus(_fileName, error));
}
