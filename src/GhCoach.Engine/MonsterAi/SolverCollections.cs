namespace GhCoach.Engine.MonsterAi;

/// <summary>Small collection helpers the solver is written in terms of (gloom's <c>minima</c>, <c>invert_key_values</c>, <c>dijkstra_algorithm</c>).</summary>
internal static class SolverCollections
{
    /// <summary>The distance the solver uses for a hex that cannot be reached.</summary>
    public const int Unreachable = 999;

    /// <summary>The items whose score is the lowest, in their original order. Empty in, empty out.</summary>
    public static List<T> Minima<T, TScore>(IEnumerable<T> items, Func<T, TScore> score)
        where TScore : IComparable<TScore> =>
        Minima(items, score, Comparer<TScore>.Default);

    public static List<T> Minima<T, TScore>(IEnumerable<T> items, Func<T, TScore> score, IComparer<TScore> comparer)
    {
        var best = new List<T>();
        TScore? current = default;
        foreach (var item in items)
        {
            var evaluation = score(item);
            if (best.Count == 0)
            {
                current = evaluation;
                best.Add(item);
                continue;
            }

            var order = comparer.Compare(current!, evaluation);
            if (order < 0)
                continue;
            if (order == 0)
            {
                best.Add(item);
                continue;
            }
            current = evaluation;
            best = [item];
        }
        return best;
    }

    /// <summary>For each value any key maps to, the set of keys that map to it.</summary>
    public static Dictionary<TValue, HashSet<TKey>> InvertKeyValues<TKey, TValue>(IEnumerable<TKey> keys, Func<TKey, IEnumerable<TValue>> valuesFor)
        where TValue : notnull
    {
        var inverted = new Dictionary<TValue, HashSet<TKey>>();
        foreach (var key in keys)
        {
            foreach (var value in valuesFor(key))
            {
                if (!inverted.TryGetValue(value, out var set))
                    inverted[value] = set = [];
                set.Add(key);
            }
        }
        return inverted;
    }

    /// <summary>
    /// Cheapest path costs from <paramref name="start"/> where a path's cost is (traps hit, hexes of movement), compared in that order.
    /// Hexes that cannot be reached keep (<see cref="Unreachable"/>, <see cref="Unreachable"/>).
    /// </summary>
    public static (int Traps, int Distance)[] Dijkstra(int start, IReadOnlyList<IReadOnlyList<(int Neighbor, int Traps, int Distance)>> graph)
    {
        var scores = new (int Traps, int Distance)[graph.Count];
        Array.Fill(scores, (Unreachable, Unreachable));
        scores[start] = (0, 0);

        var frontier = new PriorityQueue<(int Traps, int Distance, int Node), (int, int, int)>();
        frontier.Enqueue((0, 0, start), (0, 0, start));

        while (frontier.TryDequeue(out var entry, out _))
        {
            if ((entry.Traps, entry.Distance) != scores[entry.Node])
                continue;

            foreach (var (neighbor, traps, distance) in graph[entry.Node])
            {
                var total = (Traps: entry.Traps + traps, Distance: entry.Distance + distance);
                if (total.CompareTo(scores[neighbor]) < 0)
                {
                    scores[neighbor] = total;
                    frontier.Enqueue((total.Traps, total.Distance, neighbor), (total.Traps, total.Distance, neighbor));
                }
            }
        }
        return scores;
    }

    /// <summary>Every way to pick <paramref name="size"/> of <paramref name="items"/>, in order (Python's <c>itertools.combinations</c>); one empty pick for size 0.</summary>
    public static IEnumerable<int[]> Combinations(int[] items, int size)
    {
        if (size == 0)
        {
            yield return [];
            yield break;
        }
        if (size > items.Length)
            yield break;

        var indices = Enumerable.Range(0, size).ToArray();
        while (true)
        {
            yield return indices.Select(i => items[i]).ToArray();

            var position = size - 1;
            while (position >= 0 && indices[position] == items.Length - size + position)
                position--;
            if (position < 0)
                yield break;
            indices[position]++;
            for (var next = position + 1; next < size; next++)
                indices[next] = indices[next - 1] + 1;
        }
    }

    /// <summary>Orders int arrays element by element, like Python tuples of the same length.</summary>
    public sealed class LexicographicComparer : IComparer<int[]>
    {
        public static readonly LexicographicComparer Instance = new();

        public int Compare(int[]? x, int[]? y)
        {
            ArgumentNullException.ThrowIfNull(x);
            ArgumentNullException.ThrowIfNull(y);
            for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                var order = x[i].CompareTo(y[i]);
                if (order != 0)
                    return order;
            }
            return x.Length.CompareTo(y.Length);
        }
    }
}
