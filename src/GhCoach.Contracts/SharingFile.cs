using System;
using System.IO;
using System.Text.RegularExpressions;

namespace GhCoach.Contracts;

/// <summary>
/// The overlay's choice of whose cards the journal lists, which it can change while the game runs (docs/phase-4-plan.md §4c, decision 2).
/// The overlay writes <c>BepInEx\GhCoach\sharing.json</c> (<c>{"cardSharing":"all"}</c>); while the file is there it overrides the plugin's
/// own setting, and when it goes the setting rules again. The plugin asks at each phase change, so a change takes effect at the next phase
/// line. The file is read again only when its write time or length changed.
/// </summary>
/// <remarks>
/// Anything the plugin can't make sense of (a broken file, an unknown name) is no override, logged once per version of the file: an unknown
/// word must never turn sharing on. A file that can't be opened at the moment (the overlay is writing it) keeps the last answer and is
/// tried again at the next phase.
/// </remarks>
public sealed class SharingFile
{
    /// <summary>The file's name inside the plugin's own folder (<c>BepInEx\GhCoach</c>).</summary>
    public const string FileName = "sharing.json";

    private static readonly Regex Setting = new Regex("\"cardSharing\"\\s*:\\s*\"([^\"]*)\"", RegexOptions.CultureInvariant);

    private readonly string _path;
    private readonly Action<string> _log;
    private DateTime _stamp;
    private long _length = -1;
    private bool _hasRead;
    private CardSharing? _current;
    private DateTime _warnedStamp;
    private bool _hasWarned;

    /// <param name="path">The full path of <c>sharing.json</c>.</param>
    /// <param name="log">Where a problem with the file is told, in one line without the file's contents.</param>
    public SharingFile(string path, Action<string> log)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <returns>The mode the file sets now, or null when there is no file or it says nothing usable (the plugin's setting rules).</returns>
    public CardSharing? Current()
    {
        var file = new FileInfo(_path);
        var stamp = file.Exists ? file.LastWriteTimeUtc : DateTime.MinValue;
        var length = file.Exists ? file.Length : -1;
        if (_hasRead && stamp == _stamp && length == _length)
            return _current;

        if (!file.Exists)
        {
            Remember(stamp, length, null);
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(_path);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Warn(stamp, "Could not read " + FileName + " yet (" + ex.GetType().Name + "); the last choice stays until the next phase.");
            return _current;
        }

        var match = Setting.Match(text);
        if (match.Success && CardSharingNames.TryParse(match.Groups[1].Value, out var sharing))
        {
            Remember(stamp, length, sharing);
            return sharing;
        }

        Warn(stamp, FileName + " has no usable cardSharing (yours, all or none); the plugin's own setting rules.");
        Remember(stamp, length, null);
        return null;
    }

    private void Remember(DateTime stamp, long length, CardSharing? sharing)
    {
        _stamp = stamp;
        _length = length;
        _current = sharing;
        _hasRead = true;
    }

    /// <summary>Says it once for each version of the file, however often the plugin asks.</summary>
    private void Warn(DateTime stamp, string message)
    {
        if (_hasWarned && stamp == _warnedStamp)
            return;
        _hasWarned = true;
        _warnedStamp = stamp;
        _log(message);
    }
}
