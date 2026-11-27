using System.Text.Json;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>
/// Writes a scenario's tiles to <c>&lt;sessions-dir&gt;\&lt;journal name&gt;-s&lt;n&gt;.json</c> (docs/phase-1-plan.md §3.1, D6). The file is
/// written aside and moved into place so a reader never sees half of it. A failure is logged and never stops the host: losing a
/// dump must not lose the live overlay.
/// </summary>
public sealed class SessionDumper(string directory, TextWriter log)
{
    private const int DumpVersion = 1;
    private const int MoveAttempts = 3;
    private const int MoveRetryDelay = 25;

    /// <param name="journalFile">The journal's file name; any folder in it is ignored.</param>
    public void Write(string journalFile, OverlayState state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(journalFile);
        ArgumentNullException.ThrowIfNull(state);

        var name = $"{Path.GetFileNameWithoutExtension(Path.GetFileName(journalFile))}-s{state.Scenario.Segment}.json";
        var target = Path.Combine(directory, name);
        var temporary = target + ".tmp";
        try
        {
            Directory.CreateDirectory(directory);
            var dump = new SessionDump(DumpVersion, Path.GetFileName(journalFile), state.Scenario, state.Tiles);
            File.WriteAllText(temporary, JsonSerializer.Serialize(dump, SessionDumpJson.Default.SessionDump));
            MoveIntoPlace(temporary, target);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Whatever went wrong (a full disk, a malformed folder name, a reader holding the file), the live overlay carries on.
            log.WriteLine($"Couldn't write the session file {name}: {ex.GetType().Name}: {ex.Message}");
            TryDelete(temporary);
        }
    }

    /// <summary>A reader that has the old file open without allowing deletes makes the replacement fail for a moment: try a few times.</summary>
    private static void MoveIntoPlace(string temporary, string target)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporary, target, overwrite: true);
                return;
            }
            catch (IOException) when (attempt < MoveAttempts)
            {
                Thread.Sleep(MoveRetryDelay);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // Nothing more to do: a stray .tmp file is harmless and is overwritten by the next dump.
        }
    }
}
