namespace GhCoach.Setup;

/// <summary>
/// Removes what the manifest says GhCoach added, and nothing else: no journals, no other mods' files, and BepInEx only when GhCoach put it
/// there and nothing else uses it (docs/phase-1-plan.md §3.4). Entries are checked against what an install can add before anything is
/// deleted, and a folder is only removed when it is empty.
/// </summary>
public sealed class ModRemover(IGameProcessProbe probe)
{
    /// <summary>What BepInEx writes into its own folder the first time the game starts; it goes with BepInEx when GhCoach added it.</summary>
    private static readonly string[] RuntimeFiles = ["LogOutput.log", "ErrorLog.log", "config/BepInEx.cfg"];

    private static readonly string[] OwnFolders = ["config", "patchers", "plugins", "monomod", "scripts", "core"];

    private readonly ModStatusReader _status = new(probe);

    public SetupResult Remove(string gameDirectory)
    {
        var before = _status.Read(gameDirectory);
        var game = before.GameDirectory;
        if (!before.GameFound)
            return new SetupResult(SetupOutcome.GameNotFound, $"{GameLocator.GameExe} was not found in {game}.");
        if (before.GameRunning)
            return new SetupResult(SetupOutcome.GameRunning, "Gloomhaven is running. Close it and try again.", before);
        if (before.ManifestError is { } error)
            return new SetupResult(SetupOutcome.Failed, ModInstaller.ManifestMessage(error).Replace("Nothing was changed", "Nothing was removed"), before);

        var manifest = InstallManifest.Read(game).Manifest;
        if (manifest is null)
            return new SetupResult(SetupOutcome.NotInstalled, "GhCoach isn't installed in this game folder.", before);

        var files = Resolve(game, manifest.Files, directory: false);
        var directories = Resolve(game, manifest.Directories, directory: true);
        if (files is null || directories is null)
            return new SetupResult(SetupOutcome.Failed, "The install manifest names a path that isn't safe to touch (it passes through a link). Nothing was removed.", before);

        var removeLoader = manifest.BepInExAdded && !OtherModsPresent(game);
        try
        {
            foreach (var (relative, full) in files.Where(entry => removeLoader || InstallManifest.IsPluginFile(entry.Relative)))
                GamePaths.DeleteFileIfPresent(full);
            RemovePluginConfig(game);
            if (removeLoader)
                RemoveLoaderLeftovers(game);

            GamePaths.DeleteFileIfPresent(InstallManifest.PathIn(game));
            GamePaths.DeleteIfEmpty(Path.Combine(game, "BepInEx", "plugins", "GhCoach")); // our own folder, even when it was there before the install
            foreach (var (_, full) in directories.OrderByDescending(entry => entry.Relative.Count(c => c == '/')))
                GamePaths.DeleteIfEmpty(full);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new SetupResult(SetupOutcome.AccessDenied, $"Removing GhCoach was interrupted: {ex.Message}", _status.Read(game));
        }
        catch (IOException ex)
        {
            return new SetupResult(SetupOutcome.Failed, $"Removing GhCoach was interrupted: {ex.Message}", _status.Read(game));
        }

        var kept = manifest.BepInExAdded && !removeLoader;
        return new SetupResult(
            SetupOutcome.Removed,
            kept ? "GhCoach was removed. BepInEx was kept because other plugins use it." : "GhCoach was removed.",
            _status.Read(game));
    }

    /// <returns>Each entry with its full path, or null when any of them isn't safe to touch.</returns>
    private static List<(string Relative, string Full)>? Resolve(string game, IReadOnlyList<string> entries, bool directory)
    {
        var resolved = new List<(string, string)>(entries.Count);
        foreach (var entry in entries)
        {
            if (GamePaths.ResolveManifestEntry(game, entry, directory) is not { } full)
                return null;
            resolved.Add((entry, full));
        }
        return resolved;
    }

    /// <summary>The plugin's own settings file goes with the plugin (the one file by that exact name; other mods' configs are never touched).</summary>
    private static void RemovePluginConfig(string game)
    {
        var full = PluginConfigPath(game);
        if (!GamePaths.HasLinkBelow(game, full))
            GamePaths.DeleteFileIfPresent(full);
    }

    private static string PluginConfigPath(string game) =>
        Path.Combine(game, InstallManifest.PluginConfigFile.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// Files BepInEx made by running (its log, its config, its cache) and the empty folders it leaves. Only called when GhCoach added BepInEx
    /// and nothing else uses it, so none of this belongs to anyone else.
    /// </summary>
    private static void RemoveLoaderLeftovers(string game)
    {
        var bepinex = Path.Combine(game, "BepInEx");
        foreach (var file in RuntimeFiles)
        {
            var full = Path.Combine(bepinex, file.Replace('/', Path.DirectorySeparatorChar));
            if (!GamePaths.HasLinkBelow(game, full))
                GamePaths.DeleteFileIfPresent(full);
        }
        var cache = Path.Combine(bepinex, "cache");
        if (Directory.Exists(cache) && !GamePaths.HasLinkBelow(game, cache))
            Directory.Delete(cache, recursive: true);
        foreach (var folder in OwnFolders)
            GamePaths.DeleteIfEmpty(Path.Combine(bepinex, folder));
    }

    /// <summary>Anything in BepInEx's folders that isn't GhCoach's or BepInEx's own default config: another mod is using it.</summary>
    private static bool OtherModsPresent(string game)
    {
        var bepinex = Path.Combine(game, "BepInEx");
        return Entries(Path.Combine(bepinex, "plugins")).Any(path => !Path.GetFileName(path).Equals("GhCoach", StringComparison.OrdinalIgnoreCase))
            || Entries(Path.Combine(bepinex, "patchers")).Any()
            || Entries(Path.Combine(bepinex, "monomod")).Any()
            || Entries(Path.Combine(bepinex, "scripts")).Any()
            || Entries(Path.Combine(bepinex, "config")).Any(path => !IsLoaderOrPluginConfig(path));
    }

    private static bool IsLoaderOrPluginConfig(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("BepInEx.cfg", StringComparison.OrdinalIgnoreCase)
            || name.Equals(Path.GetFileName(InstallManifest.PluginConfigFile), StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Entries(string directory) =>
        Directory.Exists(directory) ? Directory.EnumerateFileSystemEntries(directory) : [];
}
