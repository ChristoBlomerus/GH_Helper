using ValveKeyValue;

namespace GhCoach.Setup;

/// <summary>
/// Finds the Steam copy of Gloomhaven: Steam's own folder from the registry, every library in <c>libraryfolders.vdf</c>, and the game's
/// <c>appmanifest</c> for the install folder name. A folder only counts when <c>GH.exe</c> is in it (docs/phase-1-plan.md §3.4).
/// </summary>
public static class GameLocator
{
    public const string AppId = "780290";
    public const string GameExe = "GH.exe";

    private static readonly KVSerializer Vdf = KVSerializer.Create(KVSerializationFormat.KeyValues1Text);

    /// <summary>The folder holds the game's exe. A network or device path never counts, so we never reach out to one.</summary>
    public static bool IsGameDirectory(string path) =>
        GamePaths.TryGetFullPath(path, out var full) && GamePaths.IsLocalPath(full) && Directory.Exists(full) && File.Exists(Path.Combine(full, GameExe));

    /// <returns>The game folder, or null when Steam or the game can't be found.</returns>
    public static string? Find(ISteamRegistry registry)
    {
        if (registry.SteamPath is not { Length: > 0 } steam)
            return null;
        var steamRoot = Path.GetFullPath(steam);
        if (!Directory.Exists(steamRoot))
            return null;

        return Libraries(steamRoot).Select(FindIn).FirstOrDefault(game => game is not null);
    }

    private static IEnumerable<string> Libraries(string steamRoot)
    {
        yield return steamRoot;
        foreach (var path in ReadLibraryPaths(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf")))
        {
            if (!path.Equals(steamRoot, StringComparison.OrdinalIgnoreCase))
                yield return path;
        }
    }

    private static List<string> ReadLibraryPaths(string file)
    {
        var paths = new List<string>();
        if (!File.Exists(file))
            return paths;
        try
        {
            using var stream = File.OpenRead(file);
            var root = Vdf.Deserialize(stream).Root;
            foreach (var key in root.Keys)
            {
                if (root[key].TryGetValue("path", out var path) && (string?)path is { Length: > 0 } text)
                    paths.Add(Path.GetFullPath(text));
            }
        }
        catch (Exception ex) when (IsUnreadableVdf(ex))
        {
            // A damaged file only costs the extra libraries; the main one is still searched.
        }
        return paths;
    }

    private static string? FindIn(string library)
    {
        var manifest = Path.Combine(library, "steamapps", $"appmanifest_{AppId}.acf");
        if (!File.Exists(manifest))
            return null;
        try
        {
            using var stream = File.OpenRead(manifest);
            if (!Vdf.Deserialize(stream).Root.TryGetValue("installdir", out var value) || (string?)value is not { Length: > 0 } installDir)
                return null;
            var common = Path.GetFullPath(Path.Combine(library, "steamapps", "common"));
            var candidate = Path.GetFullPath(Path.Combine(common, installDir));
            return GamePaths.IsInside(common, candidate) && IsGameDirectory(candidate) ? candidate : null;
        }
        catch (Exception ex) when (IsUnreadableVdf(ex))
        {
            return null; // a damaged manifest is the same as no manifest
        }
    }

    private static bool IsUnreadableVdf(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or KeyNotFoundException or InvalidCastException
        || ex.GetType().Namespace == nameof(ValveKeyValue);
}
