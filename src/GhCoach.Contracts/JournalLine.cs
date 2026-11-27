using System;
using System.Globalization;

namespace GhCoach.Contracts;

/// <summary>
/// Builds the journal's <c>start</c>, <c>phase</c> and <c>event</c> lines (docs/journal-format.md). Each carries <c>t</c>, the Unix time in
/// milliseconds when the plugin saw it; the host measures its lag from it. Plain string building, so the game thread does no more work
/// than before.
/// </summary>
public static class JournalLine
{
    public static string Start(string pluginVersion, long unixMilliseconds)
    {
        if (pluginVersion is null)
            throw new ArgumentNullException(nameof(pluginVersion));
        return "{\"v\":1,\"kind\":\"start\",\"plugin\":" + ObjectSnapshot.Quote(pluginVersion) + ",\"t\":" + Time(unixMilliseconds) + "}";
    }

    public static string Phase(string phase, int round, long unixMilliseconds)
    {
        if (phase is null)
            throw new ArgumentNullException(nameof(phase));
        return "{\"v\":1,\"kind\":\"phase\",\"phase\":" + ObjectSnapshot.Quote(phase)
            + ",\"round\":" + round.ToString(CultureInfo.InvariantCulture) + ",\"t\":" + Time(unixMilliseconds) + "}";
    }

    /// <summary>How the scenario ended, written once when the game starts its win or lose sequence (docs/phase-2-m5-plan.md §3.1).</summary>
    /// <param name="result"><c>win</c> or <c>lose</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="result"/> is anything else.</exception>
    public static string Result(string result, int round, long unixMilliseconds)
    {
        if (result != "win" && result != "lose")
            throw new ArgumentException("The result is win or lose.", nameof(result));
        return "{\"v\":1,\"kind\":\"result\",\"result\":" + ObjectSnapshot.Quote(result)
            + ",\"round\":" + round.ToString(CultureInfo.InvariantCulture) + ",\"t\":" + Time(unixMilliseconds) + "}";
    }

    /// <param name="dataJson">The event as the JSON object <see cref="ObjectSnapshot.ToJson"/> produced; it is written unchanged.</param>
    public static string Event(string dataJson, long unixMilliseconds)
    {
        if (dataJson is null)
            throw new ArgumentNullException(nameof(dataJson));
        return "{\"v\":1,\"kind\":\"event\",\"t\":" + Time(unixMilliseconds) + ",\"data\":" + dataJson + "}";
    }

    private static string Time(long unixMilliseconds) => unixMilliseconds.ToString(CultureInfo.InvariantCulture);
}
