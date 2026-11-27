using System.Text.Json;

namespace GhCoach.Setup;

/// <summary>
/// Installs the plugin, and BepInEx when the game has no loader, into the game folder (docs/phase-1-plan.md §3.4). It refuses while the
/// game runs, when another loader is there, or when anything it would write passes through a link. Every change is backed up until the
/// manifest is written, so a failure at any point puts the folder back as it was.
/// </summary>
public sealed class ModInstaller(IGameProcessProbe probe)
{
    private readonly ModStatusReader _status = new(probe);

    /// <param name="force">Replace a plugin that is newer than the bundled one.</param>
    public SetupResult Install(string gameDirectory, ModBundle bundle, bool force = false)
    {
        var before = _status.Read(gameDirectory);
        var game = before.GameDirectory;
        if (!before.GameFound)
            return new SetupResult(SetupOutcome.GameNotFound, $"{GameLocator.GameExe} was not found in {game}.");
        if (before.GameRunning)
            return new SetupResult(SetupOutcome.GameRunning, "Gloomhaven is running. Close it and try again.", before);
        if (before.ManifestError is { } manifestError)
            return new SetupResult(SetupOutcome.Failed, ManifestMessage(manifestError), before);
        if (before.ConflictReason is { } reason)
            return new SetupResult(SetupOutcome.Conflict, reason, before);

        var changes = new FileChanges(game);
        (SetupOutcome Outcome, string Message) done;
        try
        {
            done = InstallCore(game, bundle, force, before, InstallManifest.Read(game).Manifest, changes);
        }
        catch (Exception ex)
        {
            changes.Rollback();
            var outcome = ex is UnauthorizedAccessException ? SetupOutcome.AccessDenied : SetupOutcome.Failed;
            return new SetupResult(outcome, $"The install failed and was undone: {ex.Message}", _status.Read(game));
        }
        return new SetupResult(done.Outcome, done.Message, _status.Read(game));
    }

    internal static string ManifestMessage(string error) =>
        $@"BepInEx\GhCoach\install.json can't be used ({error}). Nothing was changed. Deleting that file starts over, but BepInEx files GhCoach added will then count as yours.";

    private static (SetupOutcome Outcome, string Message) InstallCore(
        string game, ModBundle bundle, bool force, ModStatus before, InstallManifest? manifest, FileChanges changes)
    {
        var pluginFiles = bundle.PluginFiles;
        var pluginTargets = pluginFiles.Select(name => $"{InstallManifest.PluginFolder}/{name}").ToList();
        var stale = manifest?.PluginFiles.Where(file => !pluginTargets.Contains(file, StringComparer.OrdinalIgnoreCase)).ToList() ?? [];
        var cleanup = PluginCleanup.Plan(game, pluginFiles, stale, DateTime.Now);

        var addBepInEx = before.Loader == LoaderKind.None;
        var ownsLoader = manifest is { BepInExAdded: true } && before.Loader == LoaderKind.BepInEx5;
        var bepinexFiles = addBepInEx ? bundle.BepInExFiles.ToList() : ownsLoader ? MissingLoaderFiles(game, bundle, manifest!) : [];

        if (FindProblem(game, bundle, force, addBepInEx, bepinexFiles, pluginTargets, cleanup, manifest) is { } problem)
            return (SetupOutcome.Conflict, problem);
        if (bepinexFiles.Count == 0 && cleanup.IsEmpty && IsCurrent(game, bundle, before, manifest, pluginFiles))
            return (SetupOutcome.AlreadyInstalled, Describe($"GhCoach {bundle.Info.PluginVersion} is already installed.", cleanup));

        foreach (var file in bepinexFiles)
            changes.Copy(Path.Combine(bundle.BepInExDirectory, file.Replace('/', Path.DirectorySeparatorChar)), file);
        foreach (var name in pluginFiles)
            changes.Copy(Path.Combine(bundle.PluginDirectory, name), $"{InstallManifest.PluginFolder}/{name}");
        foreach (var old in cleanup.Remove)
            changes.Delete(old);
        foreach (var move in cleanup.Moves)
            changes.MoveAside(move.Source, move.Destination);

        changes.EnsureDirectoryFor(InstallManifest.RelativePath);
        var written = BuildManifest(bundle, before, manifest, addBepInEx, ownsLoader, changes);
        changes.WriteText(InstallManifest.RelativePath, JsonSerializer.Serialize(written, SetupJson.Default.InstallManifest));
        changes.Commit();
        PruneEmptyFolders(game, cleanup.Remove);

        var what = addBepInEx ? $"GhCoach {bundle.Info.PluginVersion} and BepInEx {bundle.Info.BepInExVersion}" : $"GhCoach {bundle.Info.PluginVersion}";
        return (manifest is null ? SetupOutcome.Installed : SetupOutcome.Updated, Describe($"Installed {what}.", cleanup));
    }

    /// <summary>Folders inside GhCoach's own plugin folder that the removed files leave empty go too, so the uninstall can remove the folder itself.</summary>
    private static void PruneEmptyFolders(string game, IEnumerable<string> removed)
    {
        var own = Path.GetFullPath(Path.Combine(game, "BepInEx", "plugins", "GhCoach"));
        foreach (var file in removed)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(game, file.Replace('/', Path.DirectorySeparatorChar))));
            while (folder is not null && folder.Length > own.Length && folder.StartsWith(own, StringComparison.OrdinalIgnoreCase))
            {
                GamePaths.DeleteIfEmpty(folder);
                folder = Path.GetDirectoryName(folder);
            }
        }
    }

    /// <summary>The result line, followed by what the install tidied up (and what it left alone), so nothing it did is silent.</summary>
    private static string Describe(string message, CleanupPlan cleanup)
    {
        const string PluginsPrefix = "BepInEx/plugins/";
        var notes = new List<string>();
        if (cleanup.Moves.Count > 0)
        {
            var names = string.Join(", ", cleanup.Moves.Select(move => move.Source[PluginsPrefix.Length..]));
            notes.Add($@"Moved {cleanup.Moves.Count} old copy(ies) of GhCoach files out of BepInEx\plugins to BepInEx\GhCoach\old-plugins\{cleanup.Stamp}: {names}.");
        }
        if (cleanup.Remove.Count > 0)
        {
            var names = string.Join(", ", cleanup.Remove.Select(file => file[(InstallManifest.PluginFolder.Length + 1)..]));
            notes.Add($@"Removed {cleanup.Remove.Count} file(s) the bundle doesn't have from BepInEx\plugins\GhCoach: {names}.");
        }
        if (cleanup.LeftAlone.Count > 0)
            notes.Add($"Left alone, because they couldn't be confirmed as GhCoach's even though they have its names: {string.Join(", ", cleanup.LeftAlone.Select(file => file[PluginsPrefix.Length..]))}.");
        return notes.Count == 0 ? message : $"{message} {string.Join(" ", notes)}";
    }

    /// <summary>The loader files GhCoach added earlier that have since gone missing.</summary>
    private static List<string> MissingLoaderFiles(string game, ModBundle bundle, InstallManifest manifest) =>
        [.. bundle.BepInExFiles.Where(file => manifest.Files.Contains(file, StringComparer.OrdinalIgnoreCase)
            && !File.Exists(Path.Combine(game, file.Replace('/', Path.DirectorySeparatorChar))))];

    private static string? FindProblem(
        string game, ModBundle bundle, bool force, bool addBepInEx, List<string> bepinexFiles, List<string> pluginTargets, CleanupPlan cleanup, InstallManifest? manifest)
    {
        if (addBepInEx && bepinexFiles.FirstOrDefault(file => File.Exists(Path.Combine(game, file.Replace('/', Path.DirectorySeparatorChar)))) is { } existing)
            return $"{existing} is already in the game folder and wasn't put there by GhCoach.";

        var linked = bepinexFiles.Concat(pluginTargets).Concat(cleanup.Paths).Append(InstallManifest.RelativePath).Append(PluginCleanup.OldPluginsFolder)
            .FirstOrDefault(relative => GamePaths.HasLinkBelow(game, Path.GetFullPath(Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar)))));
        if (linked is not null)
            return $"{linked} passes through a link (a junction or symlink), so GhCoach won't write there.";

        if (!force && NewerInstalled(game, bundle, manifest) is { } installed)
            return $"A newer GhCoach plugin ({installed}) is installed; the bundled one is {bundle.Info.PluginVersion}. Use --force to replace it.";
        return null;
    }

    /// <summary>The installed plugin's version when it is newer than the bundled one.</summary>
    private static Version? NewerInstalled(string game, ModBundle bundle, InstallManifest? manifest)
    {
        if (!Version.TryParse(bundle.Info.PluginVersion, out var bundled))
            return null;
        var bridge = Path.Combine(game, "BepInEx", "plugins", "GhCoach", "GhCoach.Bridge.dll");
        var installed = (File.Exists(bridge) ? LoaderDetector.ReadVersion(bridge) : null)
            ?? (Version.TryParse(manifest?.PluginVersion, out var recorded) ? recorded : null);
        return installed is not null && Normalize(installed) > Normalize(bundled) ? installed : null;
    }

    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    /// <summary>The same plugin version and the same files, byte for byte, with every file GhCoach added still there: nothing to do.</summary>
    private static bool IsCurrent(string game, ModBundle bundle, ModStatus before, InstallManifest? manifest, IReadOnlyList<string> pluginFiles)
    {
        if (manifest is null || !before.PluginInstalled || before.Loader != LoaderKind.BepInEx5 || manifest.PluginVersion != bundle.Info.PluginVersion)
            return false;
        var installed = manifest.PluginFiles.Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase);
        if (!installed.SequenceEqual(pluginFiles.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase))
            return false;
        return pluginFiles.All(name => SameContent(
            Path.Combine(bundle.PluginDirectory, name),
            Path.Combine(game, "BepInEx", "plugins", "GhCoach", name)));
    }

    private static bool SameContent(string a, string b) =>
        new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    private static InstallManifest BuildManifest(ModBundle bundle, ModStatus before, InstallManifest? old, bool addBepInEx, bool ownsLoader, FileChanges changes)
    {
        var oldFiles = ownsLoader ? old!.Files.Where(file => !InstallManifest.IsPluginFile(file)) : [];
        var files = oldFiles.Concat(changes.Copied).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        var directories = (old?.Directories ?? []).Concat(changes.CreatedDirectories).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        var bepinexVersion = addBepInEx ? bundle.Info.BepInExVersion : ownsLoader ? old!.BepInExVersion : before.LoaderVersion ?? bundle.Info.BepInExVersion;
        return new InstallManifest(InstallManifest.CurrentSchema, bundle.Info.PluginVersion, bepinexVersion, addBepInEx || ownsLoader, files, directories);
    }
}
