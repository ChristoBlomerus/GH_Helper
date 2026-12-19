using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>An export held in memory: relative path ('/'-separated) → file text.</summary>
internal sealed class InMemoryExportSource(IReadOnlyDictionary<string, string> files) : IExportSource
{
    public IReadOnlyList<string> ListFiles(string relativeDirectory)
    {
        var prefix = relativeDirectory.Length == 0 ? string.Empty : relativeDirectory.TrimEnd('/') + "/";
        return [.. files.Keys
            .Where(path => path.StartsWith(prefix, StringComparison.Ordinal) && !path[prefix.Length..].Contains('/', StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
    }

    public IReadOnlyList<string> ListDirectories(string relativeDirectory)
    {
        var prefix = relativeDirectory.Length == 0 ? string.Empty : relativeDirectory.TrimEnd('/') + "/";
        return [.. files.Keys
            .Where(path => path.StartsWith(prefix, StringComparison.Ordinal) && path[prefix.Length..].Contains('/', StringComparison.Ordinal))
            .Select(path => path[prefix.Length..][..path[prefix.Length..].IndexOf('/', StringComparison.Ordinal)])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    public string ReadAllText(string relativePath) =>
        files.TryGetValue(relativePath, out var text)
            ? text
            : throw new FileNotFoundException("No such file in the in-memory export.", relativePath);
}
