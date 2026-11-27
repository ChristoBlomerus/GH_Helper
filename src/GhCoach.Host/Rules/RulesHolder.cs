using GhCoach.Engine.RulesData;

namespace GhCoach.Host.Rules;

/// <param name="Database">The rules data when <paramref name="State"/> is <see cref="RulesState.Loaded"/>.</param>
/// <param name="Issues">How many problems the importer reported (a few are normal for the game's own export).</param>
public sealed record RulesSnapshot(RulesState State, RulesDatabase? Database, int Issues);

/// <summary>
/// Reads the rules export in the background and says how that went. Until it has finished the tiles that need names or card
/// data say "loading"; a missing export folder or a failed read is reported, never fatal (docs/phase-1-plan.md §3.1).
/// </summary>
public sealed class RulesHolder(Action? changed = null)
{
    /// <summary>The DLC folders loaded with the base game, as in the real-export tests.</summary>
    private static readonly string[] Dlcs = ["DLC_JoTL", "DLC_Solo"];

    private RulesSnapshot _current = new(RulesState.Loading, null, 0);

    /// <summary>The latest state; safe to read from any thread.</summary>
    public RulesSnapshot Current => Volatile.Read(ref _current);

    /// <summary>The usual load: the whole export of the chosen mode plus both DLCs.</summary>
    public static Func<IExportSource, RulesDatabase> DefaultLoad(string ruleset)
    {
        var mode = ruleset == "guildmaster" ? GameMode.Guildmaster : GameMode.Campaign;
        return source => ExportLoader.Load(source, RulesetSelection.For(mode, Dlcs));
    }

    /// <param name="directory">The export folder.</param>
    /// <param name="load">Reads the export; throwing means the read failed.</param>
    /// <param name="log">Where a failure's details go (stderr); the protocol only carries the state.</param>
    public async Task LoadAsync(string directory, Func<IExportSource, RulesDatabase> load, TextWriter log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(log);
        // Everything that touches the folder runs off the caller's thread: a share that doesn't answer must not hold up the host.
        var snapshot = await Task.Run(() => ReadExport(directory, load, log), cancellationToken);
        Publish(snapshot);
    }

    private static RulesSnapshot ReadExport(string directory, Func<IExportSource, RulesDatabase> load, TextWriter log)
    {
        try
        {
            if (!Directory.Exists(directory))
                return new RulesSnapshot(RulesState.Missing, null, 0);
            var database = load(new DirectoryExportSource(directory));
            return new RulesSnapshot(RulesState.Loaded, database, database.Diagnostics.Issues.Length);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.WriteLine($"Reading the rules export failed: {ex.GetType().Name}: {ex.Message}");
            return new RulesSnapshot(RulesState.Failed, null, 0);
        }
    }

    private void Publish(RulesSnapshot snapshot)
    {
        Volatile.Write(ref _current, snapshot);
        changed?.Invoke();
    }
}
