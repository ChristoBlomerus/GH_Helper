using System.Collections.Frozen;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// English text by key. Keys are case-insensitive, as in the game: <c>$DIFFICULTY_HARD_ENEMIES$</c> finds <c>DIFFICULTY_Hard_Enemies</c>.
/// Immutable: <see cref="With"/> returns a new table.
/// </summary>
public sealed class LocalizationTable
{
    private readonly FrozenDictionary<string, string> _english;

    private LocalizationTable(FrozenDictionary<string, string> english) => _english = english;

    public static LocalizationTable Empty { get; } = new(FrozenDictionary<string, string>.Empty);

    public int Count => _english.Count;

    /// <summary>A new table with <paramref name="entries"/> added; later entries replace earlier ones with the same key.</summary>
    public LocalizationTable With(IEnumerable<KeyValuePair<string, string>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var merged = new Dictionary<string, string>(_english, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, text) in entries)
            merged[key] = text;
        return new LocalizationTable(merged.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The English text for <c>$Key$</c> or <c>Key</c>; null when the key is unknown.</summary>
    public string? Lookup(string keyOrToken) =>
        _english.TryGetValue(BareKey(keyOrToken), out var text) ? text : null;

    /// <summary>Plain English for display, or the bare key when the text is unknown.</summary>
    public string DisplayName(string keyOrToken) =>
        Lookup(keyOrToken) is { } text ? RichText.Strip(text) : BareKey(keyOrToken);

    private static string BareKey(string keyOrToken)
    {
        ArgumentNullException.ThrowIfNull(keyOrToken);
        var key = keyOrToken.Trim();
        return key.Length >= 2 && key[0] == '$' && key[^1] == '$' ? key[1..^1] : key;
    }
}
