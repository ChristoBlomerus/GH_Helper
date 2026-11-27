namespace GhCoach.Setup;

/// <summary>
/// Path rules shared by everything that touches the game folder. The manifest is data on disk, so its paths are never trusted: remove
/// only deletes entries of the kinds an install adds (an allowlist, not a list of things to avoid), and never through a link.
/// </summary>
internal static class GamePaths
{
    private const string BepInExFolder = "BepInEx";

    /// <summary>The files of the BepInEx release that sit next to the game exe.</summary>
    private static readonly HashSet<string> LoaderRootFiles = new(["winhttp.dll", "doorstop_config.ini", ".doorstop_version", "changelog.txt"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> ReservedNames = new(
        ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(0, 10).SelectMany(n => new[] { $"COM{n}", $"LPT{n}" })],
        StringComparer.OrdinalIgnoreCase);

    private static readonly char[] ForbiddenInSegment = [.. Path.GetInvalidFileNameChars(), '~'];

    /// <summary>True when <paramref name="path"/> is strictly below <paramref name="root"/> (both full paths).</summary>
    public static bool IsInside(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path);
        return relative != "."
            && relative != ".."
            && !Path.IsPathRooted(relative)
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>A drive path. Network (<c>\\server\share</c>) and device (<c>\\?\</c>) paths are refused: installing loader files there isn't ours to do.</summary>
    public static bool IsLocalPath(string fullPath) =>
        !fullPath.StartsWith(@"\\", StringComparison.Ordinal) && !fullPath.StartsWith("//", StringComparison.Ordinal);

    public static bool TryGetFullPath(string path, out string fullPath)
    {
        try
        {
            fullPath = Path.GetFullPath(path);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            fullPath = path;
            return false;
        }
    }

    /// <summary>A file an install adds: a loader file next to the exe, or anything under BepInEx except GhCoach's own folder (journals).</summary>
    public static bool IsOwnedFile(string? relative)
    {
        var segments = SafeSegments(relative);
        if (segments is null)
            return false;
        if (segments.Length == 1)
            return LoaderRootFiles.Contains(segments[0]);
        return segments[0].Equals(BepInExFolder, StringComparison.OrdinalIgnoreCase)
            && !segments[1].Equals("GhCoach", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A folder an install creates: BepInEx or anything below it.</summary>
    public static bool IsOwnedDirectory(string? relative) =>
        SafeSegments(relative) is { } segments && segments[0].Equals(BepInExFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The full path a manifest entry names, or null when it isn't an owned file or folder, climbs out of the game folder, or passes through a
    /// link (a junction or symlink that could lead anywhere).
    /// </summary>
    public static string? ResolveManifestEntry(string gameDirectory, string? entry, bool directory = false)
    {
        if (!(directory ? IsOwnedDirectory(entry) : IsOwnedFile(entry)))
            return null;
        if (!TryGetFullPath(Path.Combine(gameDirectory, entry!.Replace('/', Path.DirectorySeparatorChar)), out var full) || !IsInside(gameDirectory, full))
            return null;
        return HasLinkBelow(gameDirectory, full) ? null : full;
    }

    /// <summary>True when any existing part of the path below <paramref name="root"/> is a junction or symlink. The root itself may be one.</summary>
    public static bool HasLinkBelow(string root, string fullPath)
    {
        var current = root;
        foreach (var segment in Path.GetRelativePath(root, fullPath).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (!info.Exists)
                return false; // nothing deeper exists yet, so nothing deeper can be a link
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
                return true;
        }
        return false;
    }

    public static string ToRelative(string gameDirectory, string fullPath) =>
        Path.GetRelativePath(gameDirectory, fullPath).Replace('\\', '/');

    /// <summary>Deletes a file; a file that is already gone, or whose folder is gone, is fine.</summary>
    public static void DeleteFileIfPresent(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // The folder was removed by hand: the file is gone with it.
        }
    }

    /// <summary>Removes a folder only when nothing is in it. A folder that is busy or protected is left alone: this is clean-up, not a failure.</summary>
    public static void DeleteIfEmpty(string directory)
    {
        try
        {
            if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left in place.
        }
    }

    /// <returns>The path split into segments when every one is a plain, safe name; otherwise null.</returns>
    private static string[]? SafeSegments(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
            return null;
        var segments = relative.Split('/');
        return segments.All(IsSafeSegment) ? segments : null;
    }

    private static bool IsSafeSegment(string segment) =>
        segment.Length > 0
        && segment is not ("." or "..")
        && !segment.EndsWith('.')
        && !segment.EndsWith(' ')
        && segment.IndexOfAny(ForbiddenInSegment) < 0
        && !ReservedNames.Contains(segment.Split('.')[0].TrimEnd());
}
