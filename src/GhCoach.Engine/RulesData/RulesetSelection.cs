using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData;

/// <summary>The game's two modes. Each has its own folder of monsters, scenarios and quests.</summary>
public enum GameMode
{
    Campaign,
    Guildmaster,
}

/// <summary>Which export layers to load: <c>Global</c>, <c>Shared</c> and the mode, each followed by the same layer of every owned DLC.</summary>
public sealed record RulesetSelection
{
    private RulesetSelection(GameMode mode, ImmutableArray<string> dlcs)
    {
        Mode = mode;
        Dlcs = dlcs;
    }

    public GameMode Mode { get; }

    /// <summary>DLC folder names such as <c>DLC_JoTL</c>, in load order.</summary>
    public ImmutableArray<string> Dlcs { get; }

    /// <exception cref="ArgumentException">A DLC name is empty, or contains a path separator or "..".</exception>
    public static RulesetSelection For(GameMode mode, params string[] dlcs)
    {
        ArgumentNullException.ThrowIfNull(dlcs);
        foreach (var dlc in dlcs)
        {
            if (!IsPlainFolderName(dlc))
                throw new ArgumentException($"'{dlc}' is not a plain DLC folder name.", nameof(dlcs));
        }
        return new RulesetSelection(mode, [.. dlcs]);
    }

    /// <summary>The prefix of a DLC folder in the export root: <c>DLC_JoTL</c>, <c>DLC_Solo</c>.</summary>
    public const string DlcPrefix = "DLC_";

    /// <summary>
    /// Every DLC folder the export has, in ordinal order, so a DLC added to the game is read without a change here. The export holds only
    /// the DLCs the game installed; an unowned one has no folder.
    /// </summary>
    /// <exception cref="ArgumentException">A DLC folder's name is not a plain folder name.</exception>
    public static RulesetSelection ForAllDlcs(GameMode mode, IExportSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return For(mode, [.. source.ListDirectories(string.Empty).Where(name => name.StartsWith(DlcPrefix, StringComparison.Ordinal)).Order(StringComparer.Ordinal)]);
    }

    /// <summary>
    /// Layer folders in the game's load order (<c>YMLLoading</c>): every <c>Global</c>, then every <c>Shared</c>, then every mode folder,
    /// base first and DLCs in order within each. The order decides which file wins when two define the same ID.
    /// </summary>
    public IEnumerable<string> LayerRoots()
    {
        foreach (var layer in (string[])["Global", "Shared", Mode.ToString()])
        {
            yield return layer;
            foreach (var dlc in Dlcs)
                yield return $"{dlc}/{layer}";
        }
    }

    private static bool IsPlainFolderName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && !name.Contains('/', StringComparison.Ordinal)
        && !name.Contains('\\', StringComparison.Ordinal)
        && !name.Contains("..", StringComparison.Ordinal);
}
