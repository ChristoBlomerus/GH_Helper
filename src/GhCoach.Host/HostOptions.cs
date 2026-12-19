using System.Globalization;

namespace GhCoach.Host;

/// <summary>What the host was asked to do (docs/phase-1-plan.md §3.1).</summary>
/// <param name="JournalDirectory">Live mode: the folder the plugin writes journals to.</param>
/// <param name="JournalFile">Replay mode: the saved journal.</param>
/// <param name="Instant">Replay mode: feed the whole file at once, write the session dumps and exit.</param>
/// <param name="PhaseDelayMs">Replay mode: how long to wait after each phase line so the overlay animates like a game.</param>
/// <param name="RulesDirectory">The game's <c>ModdingExport</c> folder.</param>
/// <param name="Ruleset"><c>campaign</c> or <c>guildmaster</c>.</param>
/// <param name="SessionsDirectory">Where finished scenarios are written.</param>
/// <param name="RecordsDirectory">Where each campaign's records are kept (docs/phase-4-review-plan.md §4l); null leaves records off, so a replay or a test never writes any.</param>
public sealed record HostOptions(
    HostMode Mode,
    string? JournalDirectory,
    string? JournalFile,
    bool Instant,
    int PhaseDelayMs,
    string RulesDirectory,
    string Ruleset,
    string SessionsDirectory,
    string? RecordsDirectory = null)
{
    public const string Usage =
        "Usage: GhCoach.Host live --journal-dir <dir> [options]\n"
        + "       GhCoach.Host replay --journal <file> [--instant | --phase-delay-ms <n>] [options]\n"
        + "Options: --rules <ModdingExport folder>  --ruleset campaign|guildmaster  --sessions-dir <folder>  --records-dir <folder>";

    private const int DefaultPhaseDelayMs = 300;
    private const int MaxPhaseDelayMs = 60_000;

    private static readonly HashSet<string> ValueOptions = ["--journal-dir", "--journal", "--phase-delay-ms", "--rules", "--ruleset", "--sessions-dir", "--records-dir"];

    /// <param name="args">The command line without the program name.</param>
    /// <param name="userProfile">The user's profile folder, where the game's export goes by default.</param>
    /// <param name="localAppData">The per-user data folder, where sessions go by default.</param>
    /// <param name="error">Why the command line was refused; null on success.</param>
    public static bool TryParse(IReadOnlyList<string> args, string userProfile, string localAppData, out HostOptions? options, out string? error)
    {
        options = null;
        var mode = args.Count > 0 ? args[0] switch { "live" => HostMode.Live, "replay" => HostMode.Replay, _ => (HostMode?)null } : null;
        if (mode is null)
        {
            error = "The first argument must be 'live' or 'replay'.";
            return false;
        }
        if (!TryReadOptions(args.Skip(1).ToList(), out var values, out var flags, out error)
            || !ValidateMode(mode.Value, values, flags, out error)
            || !TryDelay(values.GetValueOrDefault("--phase-delay-ms"), out var delayMs, out error))
            return false;
        if (values.GetValueOrDefault("--ruleset") is { } ruleset && ruleset is not ("campaign" or "guildmaster"))
        {
            error = "--ruleset must be 'campaign' or 'guildmaster'.";
            return false;
        }

        options = new HostOptions(
            mode.Value,
            values.GetValueOrDefault("--journal-dir"),
            values.GetValueOrDefault("--journal"),
            flags.Contains("--instant"),
            delayMs,
            values.GetValueOrDefault("--rules") ?? Path.Combine(userProfile, "AppData", "LocalLow", "FlamingFowlStudios", "Gloomhaven", "ModdingExport"),
            values.GetValueOrDefault("--ruleset") ?? "campaign",
            values.GetValueOrDefault("--sessions-dir") ?? Path.Combine(localAppData, "GhCoach", "sessions"),
            values.GetValueOrDefault("--records-dir"));
        return true;
    }

    private static bool TryReadOptions(List<string> rest, out Dictionary<string, string> values, out HashSet<string> flags, out string? error)
    {
        values = [];
        flags = [];
        error = null;
        for (var i = 0; i < rest.Count; i++)
        {
            var name = rest[i];
            if (name == "--instant")
            {
                flags.Add(name);
            }
            else if (ValueOptions.Contains(name) && i + 1 < rest.Count && !string.IsNullOrWhiteSpace(rest[i + 1]) && !rest[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[name] = rest[++i];
            }
            else
            {
                error = ValueOptions.Contains(name) ? $"{name} needs a value." : $"Unknown option '{name}'.";
                return false;
            }
        }
        return true;
    }

    private static bool ValidateMode(HostMode mode, Dictionary<string, string> values, HashSet<string> flags, out string? error)
    {
        error = null;
        if (mode == HostMode.Live)
        {
            if (!values.ContainsKey("--journal-dir"))
                error = "live needs --journal-dir.";
            else if (values.ContainsKey("--journal") || flags.Contains("--instant") || values.ContainsKey("--phase-delay-ms"))
                error = "--journal, --instant and --phase-delay-ms are for replay only.";
        }
        else if (!values.ContainsKey("--journal"))
        {
            error = "replay needs --journal.";
        }
        else if (values.ContainsKey("--journal-dir"))
        {
            error = "--journal-dir is for live only.";
        }
        else if (flags.Contains("--instant") && values.ContainsKey("--phase-delay-ms"))
        {
            error = "--instant and --phase-delay-ms can't be combined.";
        }
        return error is null;
    }

    private static bool TryDelay(string? text, out int delayMs, out string? error)
    {
        delayMs = DefaultPhaseDelayMs;
        error = null;
        if (text is null)
            return true;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out delayMs) || delayMs > MaxPhaseDelayMs)
            error = $"--phase-delay-ms must be a whole number from 0 to {MaxPhaseDelayMs}.";
        return error is null;
    }
}
