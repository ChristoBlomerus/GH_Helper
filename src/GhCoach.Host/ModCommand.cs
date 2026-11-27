using GhCoach.Setup;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host mod status|install|remove</c>: the installer and the app call this to put the plugin (and BepInEx when missing) into the
/// game folder, or take it out again (docs/phase-1-plan.md §3.4). Exit codes are <see cref="ExitCodes"/>; 2 is command-line misuse.
/// </summary>
internal static class ModCommand
{
    public const string Usage =
        "Usage: GhCoach.Host mod status|install|remove [--game-dir <folder>] [--bundle <folder>] [--force] [--json]\n"
        + "  --game-dir  The Gloomhaven folder (the one with GH.exe). Default: found through Steam.\n"
        + "  --bundle    install only: the folder with the plugin and BepInEx to install. Default: ..\\game-mod next to this program.\n"
        + "  --force     install only: replace plugin files GhCoach didn't put there.\n"
        + "  --json      One JSON line instead of text.";

    private const int UsageExitCode = 2;

    /// <param name="args">The command line after <c>mod</c>.</param>
    public static int Run(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr, ISteamRegistry registry, IGameProcessProbe probe, string defaultBundle)
    {
        if (!TryParse(args, out var command, out var gameDir, out var bundleDir, out var force, out var json, out var error))
        {
            stderr.WriteLine(error);
            stderr.WriteLine(Usage);
            return UsageExitCode;
        }

        try
        {
            return Execute(command, gameDir, bundleDir ?? defaultBundle, force, json, stdout, registry, probe);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Fail(stdout, SetupOutcome.AccessDenied, ex, json);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException)
        {
            return Fail(stdout, SetupOutcome.Failed, ex, json);
        }
    }

    private static int Execute(
        string command, string? gameDir, string bundleDir, bool force, bool json, TextWriter stdout, ISteamRegistry registry, IGameProcessProbe probe)
    {
        var game = gameDir ?? GameLocator.Find(registry);
        if (game is null)
        {
            Print(stdout, new SetupResult(SetupOutcome.GameNotFound, "Gloomhaven wasn't found through Steam. Pass --game-dir <folder with GH.exe>."), json);
            return ExitCodes.GameNotFound;
        }

        if (command == "status")
            return PrintStatus(stdout, new ModStatusReader(probe).Read(game), json);

        var result = command == "install"
            ? Install(probe, game, bundleDir, force)
            : new ModRemover(probe).Remove(game);
        Print(stdout, result, json);
        return result.ExitCode;
    }

    /// <summary>A failure nobody planned for still ends as a result with an exit code, not a stack trace.</summary>
    private static int Fail(TextWriter stdout, SetupOutcome outcome, Exception ex, bool json)
    {
        var result = new SetupResult(outcome, $"{ex.GetType().Name}: {ex.Message}");
        Print(stdout, result, json);
        return result.ExitCode;
    }

    private static int PrintStatus(TextWriter stdout, ModStatus status, bool json)
    {
        stdout.WriteLine(json ? status.ToJson() : status.GameFound ? Describe(status) : $"{GameLocator.GameExe} was not found in {status.GameDirectory}.");
        return status.GameFound ? ExitCodes.Ok : ExitCodes.GameNotFound;
    }

    private static SetupResult Install(IGameProcessProbe probe, string game, string bundleDir, bool force)
    {
        try
        {
            return new ModInstaller(probe).Install(game, ModBundle.Open(bundleDir), force);
        }
        catch (InvalidDataException ex)
        {
            return new SetupResult(SetupOutcome.Failed, ex.Message);
        }
    }

    private static string Describe(ModStatus status)
    {
        var plugin = status.PluginInstalled ? $"GhCoach {status.PluginVersion} is installed" : "GhCoach isn't installed";
        var loader = status.Loader switch
        {
            LoaderKind.None => "no mod loader",
            LoaderKind.BepInEx5 => $"BepInEx {status.LoaderVersion}",
            _ => status.ConflictReason ?? "another mod loader",
        };
        return $"{plugin}; {loader}{(status.GameRunning ? "; the game is running" : "")}.";
    }

    private static void Print(TextWriter stdout, SetupResult result, bool json) =>
        stdout.WriteLine(json ? result.ToJson() : result.Message);

    private static bool TryParse(
        IReadOnlyList<string> args, out string command, out string? gameDir, out string? bundleDir, out bool force, out bool json, out string? error)
    {
        command = args.Count > 0 ? args[0] : "";
        gameDir = bundleDir = error = null;
        force = json = false;
        if (command is not ("status" or "install" or "remove"))
        {
            error = "mod needs one of: status, install, remove.";
            return false;
        }
        for (var i = 1; i < args.Count; i++)
        {
            var option = args[i];
            if (option == "--json")
            {
                json = true;
            }
            else if (option == "--force" && command == "install")
            {
                force = true;
            }
            else if (option == "--game-dir" || option == "--bundle" && command == "install")
            {
                if (i + 1 >= args.Count || string.IsNullOrWhiteSpace(args[i + 1]) || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = $"{option} needs a value.";
                    return false;
                }
                if (option == "--game-dir")
                    gameDir = args[++i];
                else
                    bundleDir = args[++i];
            }
            else
            {
                error = $"Unknown option '{option}' for mod {command}.";
                return false;
            }
        }
        return true;
    }
}
