using System.Text;

namespace GhCoach.Host.Journal;

/// <summary>
/// Turns the bytes read from the journal into complete lines. It splits on the byte <c>\n</c> before decoding (UTF-8 never uses
/// 0x0A inside a character), drops a trailing <c>\r</c>, skips blank lines, and keeps a partial last line until the rest arrives.
/// A line that never ends is discarded once it passes a size limit, so a damaged file can't use up memory.
/// </summary>
public sealed class LineSplitter
{
    /// <summary>The longest line accepted. The plugin's biggest lines (live snapshots) are tens of kilobytes.</summary>
    public const int DefaultMaxLineBytes = 8 * 1024 * 1024;

    private readonly int _maxLineBytes;
    private byte[] _buffer = new byte[4096];
    private int _length;
    private bool _discarding;

    public LineSplitter(int maxLineBytes = DefaultMaxLineBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLineBytes, 1);
        _maxLineBytes = maxLineBytes;
    }

    /// <summary>Lines dropped for being longer than the limit.</summary>
    public int OversizedLines { get; private set; }

    /// <returns>The lines completed by this chunk, in order, decoded as UTF-8 and without line endings.</returns>
    public IReadOnlyList<string> Append(ReadOnlySpan<byte> chunk)
    {
        var lines = new List<string>();
        while (!chunk.IsEmpty)
        {
            var newline = chunk.IndexOf((byte)'\n');
            var piece = newline < 0 ? chunk : chunk[..newline];
            Buffer(piece);
            if (newline < 0)
                break;

            Complete(lines);
            chunk = chunk[(newline + 1)..];
        }
        return lines;
    }

    /// <summary>
    /// The unfinished last line, for a source that has ended (a saved file with no newline at its end). A followed live file must not
    /// call this: its last line may simply not be finished yet.
    /// </summary>
    /// <returns>The line, or null when nothing is pending.</returns>
    public string? Flush()
    {
        var lines = new List<string>(1);
        if (!_discarding && _length > 0)
            Complete(lines);
        else
        {
            _length = 0;
            _discarding = false;
        }
        return lines.Count > 0 ? lines[0] : null;
    }

    private void Buffer(ReadOnlySpan<byte> piece)
    {
        if (_discarding)
            return;
        if (_length + piece.Length > _maxLineBytes)
        {
            _discarding = true;
            _length = 0;
            OversizedLines++;
            return;
        }
        if (_length + piece.Length > _buffer.Length)
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + piece.Length));
        piece.CopyTo(_buffer.AsSpan(_length));
        _length += piece.Length;
    }

    private void Complete(List<string> lines)
    {
        var length = _length;
        _length = 0;
        if (_discarding)
        {
            _discarding = false;
            return;
        }
        if (length > 0 && _buffer[length - 1] == (byte)'\r')
            length--;
        if (length > 0)
            lines.Add(Encoding.UTF8.GetString(_buffer, 0, length));
    }
}
