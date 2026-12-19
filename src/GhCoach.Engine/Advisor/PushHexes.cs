using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor;

/// <summary>A hex a push or a pull can end a figure on, and the way it takes there: each hex entered in order, the end last.</summary>
internal sealed record PushEnd(int Hex, ImmutableArray<int> Way);

/// <summary>
/// Where a push or a pull can end (docs/phase-3-plan.md §3j, C2), as the game works it out (<c>CAbilityPush.cs:874-944</c>,
/// <c>CAbilityPull.cs:822-879</c>). Each step goes to a neighbour one farther from the one who pushes (one nearer for a pull), counted around
/// walls only. Walls and closed doors stop it, and so do obstacles unless the figure flies. It passes figures of its own side but can't
/// end on one, and can't pass any other. It may stop after any step.
/// </summary>
/// <remarks>The player picks the way, so of the ways to a hex the one with the most trap and hazard damage is kept.</remarks>
internal static class PushHexes
{
    private const string Immovable = "Immovable";

    /// <summary>A way so far: the hexes entered, and what the traps and hazards on them do to the figure.</summary>
    private readonly record struct Way(int Hurt, ImmutableArray<int> Hexes);

    /// <summary>
    /// Every hex the figure at <paramref name="figure"/> can be moved to by one on <paramref name="from"/>, nearest to it first and then by
    /// hex; none when it is immune or Immovable. A flyer passes obstacles; what traps and hazards do is <see cref="TurnState.GroundAt"/>.
    /// </summary>
    public static ImmutableArray<PushEnd> Of(TurnState state, int figure, int from, ForcedMove move)
    {
        var pushed = state.Live.Figures[figure];
        var flies = state.Ground.Flies(pushed);
        var immunity = move.Pulls ? "Pull" : "Push";
        var distances = state.Grid.ProximityDistances(from);
        var start = state.HexOf(figure);
        if (pushed.Has(Immovable) || state.ConditionRules.IsImmune(pushed, immunity) || distances[start] == SolverCollections.Unreachable)
            return [];

        var onward = move.Pulls ? -1 : 1;
        var ends = ImmutableArray.CreateBuilder<PushEnd>();
        var layer = new SortedDictionary<int, Way> { [start] = new Way(0, []) };
        for (var step = 1; step <= move.Distance && layer.Count > 0; step++)
        {
            var next = new SortedDictionary<int, Way>();
            foreach (var (hex, way) in layer)
            {
                foreach (var to in Steps(state, hex, distances, distances[hex] + onward, flies))
                {
                    var there = state.FigureAt(to);
                    if (there >= 0 && !SameSide(pushed, state.Live.Figures[there]))
                        continue;
                    var longer = new Way(way.Hurt + (state.GroundAt(figure, to)?.Damage ?? 0), way.Hexes.Add(to));
                    if (!next.TryGetValue(to, out var known) || longer.Hurt > known.Hurt)
                        next[to] = longer;
                }
            }
            ends.AddRange(next.Where(pair => state.FigureAt(pair.Key) < 0).Select(pair => new PushEnd(pair.Key, pair.Value.Hexes)));
            layer = next;
        }
        return ends.ToImmutable();
    }

    /// <summary>The neighbours of <paramref name="hex"/>, with no wall between, that are <paramref name="distance"/> from the one who moves it.</summary>
    private static IEnumerable<int> Steps(TurnState state, int hex, int[] distances, int distance, bool flies)
    {
        for (var edge = 0; edge < 6; edge++)
        {
            var next = state.Grid.Neighbors[hex][edge];
            if (next == -1 || state.Grid.Walls[hex][edge] || distances[next] != distance)
                continue;
            var content = state.Board.ContentAt(next);
            if (content != BoardGrid.Wall && (flies || content != BoardGrid.Obstacle))
                yield return next;
        }
    }

    internal static bool SameSide(BoardFigure pushed, BoardFigure other) => other.Role == FigureRole.Monster && other.Faction == pushed.Faction;
}
