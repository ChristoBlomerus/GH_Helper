using System.Reflection;
using GhCoach.Host.Protocol;

namespace GhCoach.Host;

/// <summary>Which source the host follows: the live journal folder, or one saved journal replayed.</summary>
public enum HostMode
{
    Live,
    Replay,
}

/// <summary>
/// The host's conversation with the overlay: one JSON object per line on stdout, <c>hello</c> first, then <c>status</c> once a second and
/// <c>state</c> when the game changed; <c>ping</c> and <c>shutdown</c> on stdin. Closing stdin (or a <c>shutdown</c> command) ends it
/// cleanly. Everything is injected, so tests need no process.
/// </summary>
public static class HostApp
{
    /// <param name="log">Where diagnostics go (stderr); stdout carries protocol lines only.</param>
    /// <returns>The process exit code: 0 when stdin closed, a shutdown arrived, the token was cancelled or an instant replay finished; 1 when an instant replay couldn't read its journal.</returns>
    public static async Task<int> RunAsync(HostOptions options, TextReader stdin, TextWriter stdout, TextWriter log, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(stdin);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(time);

        var writer = new ProtocolWriter(stdout);
        writer.Write(new HelloMessage(ProtocolVersion.Current, "hello", Version, options.Mode == HostMode.Live ? "live" : "replay"), ProtocolJson.Default.HelloMessage);

        var session = new HostSession(options, writer, log, time);
        return options is { Mode: HostMode.Replay, Instant: true }
            ? await session.RunInstantReplayAsync(cancellationToken)
            : await session.RunInteractiveAsync(stdin, cancellationToken);
    }

    private static string Version =>
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];
}
