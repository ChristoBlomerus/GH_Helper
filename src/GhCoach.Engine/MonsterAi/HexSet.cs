using System.Collections;

namespace GhCoach.Engine.MonsterAi;

/// <summary>An immutable set of hexes with value equality, so it can be a dictionary key (the solver groups targets by set).</summary>
public sealed class HexSet : IReadOnlyCollection<int>, IEquatable<HexSet>
{
    public static readonly HexSet Empty = new([]);

    private readonly int[] _sorted;
    private readonly int _hash;

    private HexSet(int[] sorted)
    {
        _sorted = sorted;
        var hash = new HashCode();
        foreach (var hex in sorted)
            hash.Add(hex);
        _hash = hash.ToHashCode();
    }

    public static HexSet Of(IEnumerable<int> hexes)
    {
        ArgumentNullException.ThrowIfNull(hexes);
        var sorted = hexes.Distinct().ToArray();
        Array.Sort(sorted);
        return sorted.Length == 0 ? Empty : new HexSet(sorted);
    }

    public static HexSet Of(params int[] hexes) => Of((IEnumerable<int>)hexes);

    public int Count => _sorted.Length;

    public bool Contains(int hex) => Array.BinarySearch(_sorted, hex) >= 0;

    public HexSet Union(HexSet other) => Of(_sorted.Concat(other._sorted));

    public HexSet Intersect(IEnumerable<int> other) => Of(other.Where(Contains));

    public HexSet Except(int hex) => Of(_sorted.Where(h => h != hex));

    public bool Equals(HexSet? other) => other is not null && _hash == other._hash && _sorted.AsSpan().SequenceEqual(other._sorted);

    public override bool Equals(object? obj) => Equals(obj as HexSet);

    public override int GetHashCode() => _hash;

    public override string ToString() => "{" + string.Join(", ", _sorted) + "}";

    public IEnumerator<int> GetEnumerator() => ((IEnumerable<int>)_sorted).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
