using System;

namespace GhCoach.Contracts;

/// <summary>
/// Decides when a <see cref="MapSnapshot"/> line is worth writing: the first one, one whose map differs from the last (a room was revealed,
/// a door opened, an obstacle went), or one after the round number went back, which means a new scenario that needs its own map line
/// even when the map is the same as before. The round written in the line itself is ignored when comparing.
/// </summary>
public sealed class MapChangeTracker
{
    private string? _lastBody;
    private int _lastSeenRound;

    /// <param name="mapJson">The line <see cref="MapSnapshot.ToJson"/> produced.</param>
    /// <param name="round">The current round, read by the caller (it is not taken from the line).</param>
    public bool ShouldWrite(string mapJson, int round)
    {
        if (mapJson == null)
            throw new ArgumentNullException(nameof(mapJson));
        var start = mapJson.IndexOf(",\"width\"", StringComparison.Ordinal);
        var body = start < 0 ? mapJson : mapJson.Substring(start);
        var restarted = round < _lastSeenRound;
        _lastSeenRound = round;
        if (body == _lastBody && !restarted)
            return false;
        _lastBody = body;
        return true;
    }
}
