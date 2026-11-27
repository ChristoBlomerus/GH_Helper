namespace GhCoach.Setup;

/// <summary>Describes the game folder: is the game there and running, which loader, and is GhCoach installed.</summary>
public sealed class ModStatusReader(IGameProcessProbe probe)
{
    public ModStatus Read(string gameDirectory)
    {
        var game = GamePaths.TryGetFullPath(gameDirectory, out var full) ? full : gameDirectory;
        if (!GameLocator.IsGameDirectory(game))
            return new ModStatus(game, false, false, LoaderKind.None, null, null, false, null, false);

        var loader = LoaderDetector.Detect(game);
        var (manifest, manifestError) = InstallManifest.Read(game);
        var installed = manifest is not null && PluginFilesPresent(game, manifest);
        return new ModStatus(
            game,
            GameFound: true,
            probe.IsRunning(game),
            loader.Kind,
            loader.Version,
            loader.Conflict,
            installed,
            installed ? manifest!.PluginVersion : null,
            installed && manifest!.BepInExAdded,
            manifestError);
    }

    private static bool PluginFilesPresent(string game, InstallManifest manifest)
    {
        var plugin = manifest.PluginFiles.ToList();
        return plugin.Count > 0 && plugin.All(entry => GamePaths.ResolveManifestEntry(game, entry) is { } full && File.Exists(full));
    }
}
