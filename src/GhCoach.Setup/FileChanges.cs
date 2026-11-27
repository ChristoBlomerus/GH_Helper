namespace GhCoach.Setup;

/// <summary>
/// Puts files into the game folder one at a time and remembers what it did, so a failure half way can be undone exactly: files it created
/// are deleted, files it replaced or deleted are put back from a backup beside them, and folders it created are removed. Each file is
/// written beside its target and moved into place, so a target is never half written. <see cref="Commit"/> drops the backups once
/// everything, the manifest included, is in place.
/// </summary>
internal sealed class FileChanges(string gameDirectory)
{
    private const string TempSuffix = ".ghcoach-tmp";
    private const string BackupSuffix = ".ghcoach-bak";

    private readonly List<string> _createdFiles = [];
    private readonly List<string> _createdDirectories = [];
    private readonly List<string> _copied = [];
    private readonly List<(string Target, string Backup)> _backups = [];

    /// <summary>Every file copied in, relative to the game folder (whether or not it replaced one).</summary>
    public IReadOnlyList<string> Copied => _copied;

    /// <summary>The folders this run had to create, relative to the game folder.</summary>
    public IReadOnlyList<string> CreatedDirectories =>
        [.. _createdDirectories.Select(path => GamePaths.ToRelative(gameDirectory, path))];

    public void Copy(string source, string relativeTarget)
    {
        Place(relativeTarget, temp => File.Copy(source, temp, overwrite: true));
        _copied.Add(relativeTarget);
    }

    /// <summary>Creates the folder a file will go in now, so it is on the list of created folders before the list is written out.</summary>
    public void EnsureDirectoryFor(string relativeTarget) => EnsureDirectory(Path.GetDirectoryName(FullPath(relativeTarget))!);

    public void WriteText(string relativeTarget, string text) =>
        Place(relativeTarget, temp => File.WriteAllText(temp, text));

    /// <summary>
    /// Moves a file somewhere else in the game folder, keeping it (nothing is lost) and not counting it as something GhCoach installed, so an
    /// uninstall leaves it where it is. Undone by <see cref="Rollback"/> like every other change.
    /// </summary>
    public void MoveAside(string relativeSource, string relativeDestination)
    {
        var source = FullPath(relativeSource);
        Place(relativeDestination, temp => File.Copy(source, temp, overwrite: true));
        Delete(relativeSource);
    }

    /// <summary>Deletes a file, keeping a backup until <see cref="Commit"/>. A file that isn't there is fine.</summary>
    public void Delete(string relativeTarget)
    {
        var target = FullPath(relativeTarget);
        if (File.Exists(target))
            MoveToBackup(target);
    }

    /// <summary>Everything went in: the backups are no longer needed.</summary>
    public void Commit()
    {
        foreach (var (_, backup) in _backups)
            TryRun(() => File.Delete(backup));
        _backups.Clear();
    }

    /// <summary>Undoes this run: new files go, replaced and deleted files come back, created folders go if empty.</summary>
    public void Rollback()
    {
        foreach (var file in Enumerable.Reverse(_createdFiles))
            TryRun(() => File.Delete(file));
        foreach (var (target, backup) in Enumerable.Reverse(_backups))
        {
            TryRun(() => File.Delete(target));
            TryRun(() => File.Move(backup, target, overwrite: true));
        }
        foreach (var directory in Enumerable.Reverse(_createdDirectories))
            GamePaths.DeleteIfEmpty(directory);
    }

    private void Place(string relativeTarget, Action<string> write)
    {
        var target = FullPath(relativeTarget);
        EnsureDirectory(Path.GetDirectoryName(target)!);
        var temp = target + TempSuffix;
        try
        {
            File.Delete(temp); // a leftover, or a link planted at this name, is replaced rather than written through
            write(temp);
            var existed = File.Exists(target);
            if (existed)
                MoveToBackup(target);
            File.Move(temp, target, overwrite: true);
            if (!existed)
                _createdFiles.Add(target);
        }
        catch
        {
            TryRun(() => File.Delete(temp));
            throw;
        }
    }

    private void MoveToBackup(string target)
    {
        // Never replace a backup that is already there: it may be the only copy of a file a crashed install was working on.
        var backup = target + BackupSuffix;
        for (var attempt = 2; File.Exists(backup); attempt++)
            backup = $"{target}{BackupSuffix}{attempt}";
        File.Move(target, backup);
        _backups.Add((target, backup));
    }

    /// <summary>A temporary or backup file this class makes (and a crash can leave behind): not something to delete as "unlisted".</summary>
    public static bool IsWorkFile(string path) =>
        path.EndsWith(TempSuffix, StringComparison.OrdinalIgnoreCase) || path.Contains(BackupSuffix, StringComparison.OrdinalIgnoreCase);

    private string FullPath(string relative) => Path.Combine(gameDirectory, relative.Replace('/', Path.DirectorySeparatorChar));

    private void EnsureDirectory(string directory)
    {
        var missing = new Stack<string>();
        for (var current = directory; !Directory.Exists(current); current = Path.GetDirectoryName(current)!)
            missing.Push(current);
        foreach (var path in missing)
        {
            Directory.CreateDirectory(path);
            _createdDirectories.Add(path);
        }
    }

    /// <summary>Clean-up after a failure or a success: the error worth reporting is the original one, not this.</summary>
    private static void TryRun(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left as it is.
        }
    }
}
