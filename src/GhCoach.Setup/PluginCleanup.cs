using System.Globalization;
using System.Reflection;

namespace GhCoach.Setup;

/// <summary>One file to move out of the way: both paths are relative to the game folder, with forward slashes.</summary>
internal sealed record PlannedMove(string Source, string Destination);

/// <summary>What an install tidies up around the plugin.</summary>
/// <param name="Moves">Old copies of GhCoach's own files elsewhere under <c>BepInEx\plugins</c>; the game would load them instead of the new ones.</param>
/// <param name="Remove">Files in GhCoach's own folder that the bundle doesn't have (old versions' files, anything dropped in by hand).</param>
/// <param name="LeftAlone">Files that have one of GhCoach's names but aren't GhCoach's assemblies, or can't be read: reported, never touched.</param>
/// <param name="Stamp">The folder name the moved files go under, inside <c>BepInEx\GhCoach\old-plugins</c>.</param>
internal sealed record CleanupPlan(IReadOnlyList<PlannedMove> Moves, IReadOnlyList<string> Remove, IReadOnlyList<string> LeftAlone, string Stamp)
{
    public bool IsEmpty => Moves.Count == 0 && Remove.Count == 0;

    /// <summary>Every path the plan reads or writes, for the link check.</summary>
    public IEnumerable<string> Paths => Moves.SelectMany(move => new[] { move.Source, move.Destination }).Concat(Remove);
}

/// <summary>
/// Works out what to tidy before an install. GhCoach's own folder, <c>BepInEx\plugins\GhCoach</c>, is made to match the bundle: nothing else
/// has a reason to be there. <c>BepInEx\plugins</c> as a whole is shared with other mods, so only files with GhCoach's exact names, and
/// that really are GhCoach's assemblies, are moved (not deleted) out of it. Folders that are links are never entered.
/// </summary>
internal static class PluginCleanup
{
    public const string OldPluginsFolder = "BepInEx/GhCoach/old-plugins";

    private const string PluginsFolder = "BepInEx/plugins";

    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
    };

    /// <param name="bundleFileNames">The plugin files in the bundle, by file name.</param>
    /// <param name="listedStale">Files an earlier install listed in its manifest that the bundle no longer has.</param>
    public static CleanupPlan Plan(string game, IReadOnlyCollection<string> bundleFileNames, IEnumerable<string> listedStale, DateTime now)
    {
        var wanted = bundleFileNames.Select(name => $"{InstallManifest.PluginFolder}/{name}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Only files that are really there count (a manifest entry whose file is gone needs no work), and the temporary and backup files
        // of an install that crashed are left for the user: one of them can be the only copy of something.
        var remove = listedStale
            .Concat(Files(game, Path.Combine(game, "BepInEx", "plugins", "GhCoach")).Where(file => !wanted.Contains(file)))
            .Where(file => !FileChanges.IsWorkFile(file) && File.Exists(FullPath(game, file)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

        var names = bundleFileNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        var leftAlone = new List<string>();
        foreach (var file in Files(game, Path.Combine(game, "BepInEx", "plugins")))
        {
            if (file.StartsWith(InstallManifest.PluginFolder + "/", StringComparison.OrdinalIgnoreCase) || !names.Contains(Path.GetFileName(file)))
                continue;
            (IsOurAssembly(FullPath(game, file)) ? found : leftAlone).Add(file);
        }

        var stamp = FreeStamp(game, found, now.ToUniversalTime());
        var moves = found.Order(StringComparer.Ordinal).Select(file => new PlannedMove(file, Destination(stamp, file))).ToList();
        return new CleanupPlan(moves, remove, [.. leftAlone.Order(StringComparer.Ordinal)], stamp);
    }

    private static string Destination(string stamp, string source) => $"{OldPluginsFolder}/{stamp}/{source[(PluginsFolder.Length + 1)..]}";

    private static string FullPath(string game, string relative) => Path.Combine(game, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>A folder name for the moved files that nothing is in yet, so an earlier moved-aside copy is never replaced.</summary>
    private static string FreeStamp(string game, List<string> sources, DateTime utcNow)
    {
        var baseStamp = utcNow.ToString("yyyyMMdd-HHmmss'Z'", CultureInfo.InvariantCulture);
        var stamp = baseStamp;
        for (var attempt = 2; sources.Any(source => File.Exists(FullPath(game, Destination(stamp, source)))); attempt++)
            stamp = $"{baseStamp}-{attempt}";
        return stamp;
    }

    /// <summary>Every file below a folder, relative to the game folder, without entering links.</summary>
    private static IEnumerable<string> Files(string game, string folder)
    {
        if (!Directory.Exists(folder))
            return [];
        return Directory.EnumerateFiles(folder, "*", Walk).Select(path => GamePaths.ToRelative(game, path));
    }

    /// <summary>True when the file is a managed assembly whose name is its file name, as GhCoach's are. Anything unreadable is not ours.</summary>
    private static bool IsOurAssembly(string path)
    {
        try
        {
            return string.Equals(AssemblyName.GetAssemblyName(path).Name, Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
