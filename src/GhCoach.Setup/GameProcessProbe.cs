using System.ComponentModel;
using System.Diagnostics;

namespace GhCoach.Setup;

/// <summary>Tells whether the game is running, because Windows won't let us change files it has open.</summary>
public interface IGameProcessProbe
{
    bool IsRunning(string gameDirectory);
}

public sealed class GameProcessProbe : IGameProcessProbe
{
    /// <summary>
    /// A running program's exe can't be opened for writing, whatever path or session it was started from, so that is the main test. The
    /// process list is a second opinion for a game whose exe we can't open for another reason.
    /// </summary>
    public bool IsRunning(string gameDirectory)
    {
        var exe = Path.GetFullPath(Path.Combine(gameDirectory, GameLocator.GameExe));
        return IsLockedAgainstWriting(exe) || RunsFrom(exe);
    }

    private static bool IsLockedAgainstWriting(string exe)
    {
        try
        {
            using var stream = new FileStream(exe, FileMode.Open, FileAccess.Write, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true; // a sharing violation: something has it open, which for an exe means it is running
        }
        catch (UnauthorizedAccessException)
        {
            return false; // read-only or protected, not necessarily running; the process list decides
        }
    }

    private static bool RunsFrom(string exe)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameLocator.GameExe));
        try
        {
            return processes.Any(process => HasImage(process, exe));
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }
    }

    private static bool HasImage(Process process, string exe)
    {
        try
        {
            return string.Equals(process.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false; // another program called GH that we can't look into, or one that just exited
        }
    }
}
