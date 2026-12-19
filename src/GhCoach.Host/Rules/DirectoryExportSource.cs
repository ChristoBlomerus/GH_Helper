using GhCoach.Engine.RulesData;

namespace GhCoach.Host.Rules;

/// <summary>
/// Reads an export folder from disk or a network share. It lives in the host, not the engine,
/// because the engine itself never does I/O.
/// </summary>
public sealed class DirectoryExportSource : IExportSource
{
    private readonly string _root;

    public DirectoryExportSource(string root) => _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public IReadOnlyList<string> ListFiles(string relativeDirectory)
    {
        var directory = Resolve(relativeDirectory);
        return Directory.Exists(directory)
            ? [.. Directory.EnumerateFiles(directory).Select(ToRelative).Order(StringComparer.Ordinal)]
            : [];
    }

    public IReadOnlyList<string> ListDirectories(string relativeDirectory)
    {
        var directory = Resolve(relativeDirectory);
        return Directory.Exists(directory)
            ? [.. Directory.EnumerateDirectories(directory).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)]
            : [];
    }

    public string ReadAllText(string relativePath) => File.ReadAllText(Resolve(relativePath));

    private string Resolve(string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = _root.EndsWith(Path.DirectorySeparatorChar) ? _root : _root + Path.DirectorySeparatorChar; // a drive root already ends in one
        var inside = full.Equals(_root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        return inside ? full : throw new ArgumentException($"Path leaves the export folder: {relativePath}", nameof(relativePath));
    }

    private string ToRelative(string fullPath) =>
        Path.GetRelativePath(_root, fullPath).Replace(Path.DirectorySeparatorChar, '/');
}
