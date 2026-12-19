using System;

namespace GhCoach.Contracts;

/// <summary>
/// Keeps one kind of journal line from being written more often than a minimum interval, without losing the last change: a request made
/// inside the interval is not dropped but owed, and is written once the interval has passed (docs/phase-4-plan.md §4c, decision 4: an
/// ally's pick at most every 250 ms). The plugin asks again at each frame, so a burst of picks ends on the latest one.
/// </summary>
/// <remarks>The caller supplies the time, so the limiter is a pure state machine. Safe to call from any thread.</remarks>
public sealed class LineThrottle
{
    private readonly object _gate = new object();
    private readonly long _minIntervalMilliseconds;
    private bool _pending;
    private bool _hasWritten;
    private long _lastMilliseconds;

    /// <param name="minIntervalMilliseconds">The least time between two lines of this kind.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minIntervalMilliseconds"/> is negative.</exception>
    public LineThrottle(long minIntervalMilliseconds)
    {
        if (minIntervalMilliseconds < 0)
            throw new ArgumentOutOfRangeException(nameof(minIntervalMilliseconds));
        _minIntervalMilliseconds = minIntervalMilliseconds;
    }

    /// <summary>Something changed that deserves a line. Any number of requests before the next line make that one line.</summary>
    public void Request()
    {
        lock (_gate)
            _pending = true;
    }

    /// <summary>
    /// True when a requested line should be written now: a request is owed and the interval since the last line has passed. Taking it
    /// settles the request. A clock that went back (a clock adjustment) never holds a line up.
    /// </summary>
    public bool TryTake(long nowMilliseconds)
    {
        lock (_gate)
        {
            if (!_pending)
                return false;
            if (_hasWritten && nowMilliseconds >= _lastMilliseconds && nowMilliseconds - _lastMilliseconds < _minIntervalMilliseconds)
                return false;
            _pending = false;
            _hasWritten = true;
            _lastMilliseconds = nowMilliseconds;
            return true;
        }
    }

    /// <summary>
    /// A full line was written by other means (the phase's own live line): whatever was requested before it is in it, and the interval
    /// starts now.
    /// </summary>
    public void Written(long nowMilliseconds)
    {
        lock (_gate)
        {
            _pending = false;
            _hasWritten = true;
            _lastMilliseconds = nowMilliseconds;
        }
    }
}
