namespace GhCoach.Engine.RulesData;

/// <summary>
/// Read-only access to a <c>ModdingExport</c> folder. Paths are relative and use '/'.
/// The host provides the implementation, so the engine itself does no I/O.
/// </summary>
public interface IExportSource
{
    /// <summary>
    /// Relative paths of the files directly inside <paramref name="relativeDirectory"/>, in ordinal order;
    /// empty when the folder doesn't exist. "" is the export root.
    /// </summary>
    IReadOnlyList<string> ListFiles(string relativeDirectory);

    /// <summary>
    /// The names of the folders directly inside <paramref name="relativeDirectory"/> ("" is the export root), in ordinal order. A source that
    /// can't list folders says there are none, so only the DLC layers a selection names are read.
    /// </summary>
    IReadOnlyList<string> ListDirectories(string relativeDirectory) => [];

    string ReadAllText(string relativePath);
}
