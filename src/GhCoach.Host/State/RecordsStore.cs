using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GhCoach.Host.State;

/// <summary>
/// The records of every campaign, one file for each in <c>&lt;records-dir&gt;\&lt;campaign&gt;.json</c> (docs/phase-4-review-plan.md §4l, L1). A
/// campaign is told apart by the game's random run key, which names no one. Every file is read once and then kept, because this host is the only
/// writer, and is written aside and moved into place as a session file is. A failure is logged and never stops the host: losing a record must not
/// lose the live overlay. Without a folder the store is off: it holds nothing and writes nothing.
/// </summary>
/// <param name="directory">Where the files go; null turns records off.</param>
public sealed class RecordsStore(string? directory, TextWriter log)
{
    private const int MoveAttempts = 3;
    private const int MoveRetryDelay = 25;
    private const int NameLength = 40;
    private const int HashBytes = 4;

    private readonly object _gate = new();
    private readonly Dictionary<string, RecordsFile> _loaded = new(StringComparer.Ordinal);

    public bool IsOn => directory is not null;

    /// <returns>The campaign's records; none yet when the file is missing, unreadable or the store is off.</returns>
    public RecordsFile Load(string campaign)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaign);
        lock (_gate)
            return LoadLocked(campaign);
    }

    /// <summary>Keeps the attempt, replacing the one with its ID, and marks the attempt it carries on as resumed so it counts for nothing twice.</summary>
    public void Save(string campaign, RecordAttempt attempt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaign);
        ArgumentNullException.ThrowIfNull(attempt);
        Change(campaign, file => Resumed(file, attempt.Continues).Attempts.Where(kept => kept.Id != attempt.Id).Append(attempt));
    }

    /// <summary>Drops the attempts (a scenario the players resigned from counts for nothing); an ID it has no attempt for is ignored.</summary>
    public void Remove(string campaign, IReadOnlyCollection<string> ids)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(campaign);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
            return;
        Change(campaign, file => file.Attempts.Where(kept => !ids.Contains(kept.Id)));
    }

    private static RecordsFile Resumed(RecordsFile file, string? continues) =>
        continues is null
            ? file
            : file with { Attempts = [.. file.Attempts.Select(old => old.Id == continues && old.Result is null ? old with { Result = RecordAttempt.Resumed } : old)] };

    private void Change(string campaign, Func<RecordsFile, IEnumerable<RecordAttempt>> change)
    {
        if (directory is null)
            return;
        lock (_gate)
        {
            var file = LoadLocked(campaign);
            var changed = file with { Attempts = [.. change(file)] };
            if (TryWrite(campaign, changed))
                _loaded[campaign] = changed;
        }
    }

    private RecordsFile LoadLocked(string campaign)
    {
        if (directory is null)
            return RecordsFile.Empty(campaign);
        if (_loaded.TryGetValue(campaign, out var known))
            return known;

        var path = PathOf(directory, campaign);
        var file = RecordsFile.Empty(campaign);
        if (File.Exists(path))
            file = TryRead(path, campaign) ?? file;
        _loaded[campaign] = file;
        return file;
    }

    private RecordsFile? TryRead(string path, string campaign)
    {
        try
        {
            var read = JsonSerializer.Deserialize(File.ReadAllText(path), RecordsJson.Default.RecordsFile);
            if (read is { V: RecordsFile.Version, Attempts: not null } && read.Campaign == campaign)
                return read;
            log.WriteLine($"The records file {Path.GetFileName(path)} is not for this campaign or this version; starting its records again.");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            log.WriteLine($"Couldn't read the records file {Path.GetFileName(path)}: {ex.GetType().Name}: {ex.Message}");
        }
        KeepAside(path);
        return null;
    }

    /// <summary>A file that cannot be read is kept under another name instead of being written over, so what is in it is not lost.</summary>
    private void KeepAside(string path)
    {
        try
        {
            File.Move(path, path + ".unreadable", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.WriteLine($"Couldn't set the records file {Path.GetFileName(path)} aside: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private bool TryWrite(string campaign, RecordsFile file)
    {
        var target = PathOf(directory!, campaign);
        var temporary = target + ".tmp";
        try
        {
            Directory.CreateDirectory(directory!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(file, RecordsJson.Default.RecordsFile));
            MoveIntoPlace(temporary, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            log.WriteLine($"Couldn't write the records file {Path.GetFileName(target)}: {ex.GetType().Name}: {ex.Message}");
            TryDelete(temporary);
            return false;
        }
    }

    /// <summary>The campaign key as a file name: its letters and digits, then a short hash so two keys that look alike do not share a file.</summary>
    internal static string FileNameOf(string campaign)
    {
        var readable = new string([.. campaign.Where(char.IsAsciiLetterOrDigit).Take(NameLength)]);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(campaign)), 0, HashBytes).ToLowerInvariant();
        return (readable.Length == 0 ? "campaign" : readable) + "-" + hash + ".json";
    }

    private static string PathOf(string directory, string campaign) => Path.Combine(directory, FileNameOf(campaign));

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
            // Nothing more to do: a stray .tmp file is harmless and is overwritten by the next save.
        }
    }
}
