using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// An immutable YAML node: <see cref="YScalar"/>, <see cref="YSequence"/> or <see cref="YMapping"/>.
/// Scalars stay text; <see cref="YNodeExtensions"/> converts them on demand.
/// </summary>
public abstract class YNode
{
    private protected YNode()
    {
    }
}

/// <summary>A scalar, as written in the file (without quotes).</summary>
public sealed class YScalar(string value) : YNode
{
    public string Value { get; } = value;

    public override string ToString() => Value;
}

/// <summary>A list.</summary>
public sealed class YSequence(ImmutableArray<YNode> items) : YNode
{
    public ImmutableArray<YNode> Items { get; } = items.IsDefault ? [] : items;
}

/// <summary>
/// A map. <see cref="RawEntries"/> keeps every entry as written. <see cref="Entries"/> and the indexer resolve a repeated key:
/// repeated maps merge (one card writes <c>Abilities:</c> twice in a half), repeated lists are joined, and any other value
/// keeps its last occurrence.
/// </summary>
public sealed class YMapping : YNode
{
    /// <summary>Written only by the constructor. A plain dictionary, because the export has many small maps and freezing each one costs more than it saves.</summary>
    private readonly Dictionary<string, YNode> _lookup;

    /// <param name="rawEntries">Entries in file order, repeated keys included.</param>
    public YMapping(ImmutableArray<KeyValuePair<string, YNode>> rawEntries)
    {
        RawEntries = rawEntries.IsDefault ? [] : rawEntries;
        _lookup = new Dictionary<string, YNode>(RawEntries.Length, StringComparer.Ordinal);
        var hasRepeats = false;
        foreach (var (key, value) in RawEntries)
            hasRepeats |= !_lookup.TryAdd(key, value);

        Entries = hasRepeats ? Resolve(RawEntries) : RawEntries;
        if (hasRepeats)
        {
            foreach (var (key, value) in Entries)
                _lookup[key] = value;
        }
    }

    public static YMapping Empty { get; } = new([]);

    /// <summary>Every entry in file order, repeated keys included.</summary>
    public ImmutableArray<KeyValuePair<string, YNode>> RawEntries { get; }

    /// <summary>One entry per key, in order of first appearance, with repeated keys resolved.</summary>
    public ImmutableArray<KeyValuePair<string, YNode>> Entries { get; }

    /// <summary>The resolved value for <paramref name="key"/> (case-sensitive), or null.</summary>
    public YNode? this[string key] => _lookup.GetValueOrDefault(key);

    /// <summary>Every value written for <paramref name="key"/>, in file order.</summary>
    public ImmutableArray<YNode> All(string key) =>
        [.. RawEntries.Where(entry => string.Equals(entry.Key, key, StringComparison.Ordinal)).Select(entry => entry.Value)];

    private static ImmutableArray<KeyValuePair<string, YNode>> Resolve(ImmutableArray<KeyValuePair<string, YNode>> rawEntries) =>
        [.. rawEntries
            .GroupBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(group => KeyValuePair.Create(group.Key, Merge([.. group.Select(entry => entry.Value)])))];

    private static YNode Merge(ImmutableArray<YNode> values)
    {
        if (values.Length > 1 && values.All(value => value is YMapping))
            return new YMapping([.. values.Cast<YMapping>().SelectMany(map => map.RawEntries)]);
        if (values.Length > 1 && values.All(value => value is YSequence))
            return new YSequence([.. values.Cast<YSequence>().SelectMany(sequence => sequence.Items)]);
        return values[^1];
    }
}
