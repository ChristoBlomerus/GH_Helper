using System.Collections.Immutable;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// Where a monster you are given control of for a move can end (docs/phase-3-completion-plan.md §3q): any way of up to its movement by the
/// rules it walks by. It passes its own side but not yours, can't pass walls, closed doors or obstacles (a flyer passes obstacles), pays 2
/// for difficult terrain, and is stopped by ground that kills or holds it. Of the ways to a hex, the one that sets off the most trap and
/// hazard damage is kept, since you choose it.
/// </summary>
internal static class SteeredMoves
{
    /// <summary>A way so far: the hexes entered, what the traps and hazards on them do, and whether it can go no further.</summary>
    private readonly record struct Way(int Hurt, ImmutableArray<int> Hexes, bool Stops);

    /// <summary>
    /// Every unoccupied hex the figure at <paramref name="figure"/> can be sent to, nearest first and then by hex; none when it is
    /// immobilized or stunned.
    /// </summary>
    public static ImmutableArray<PushEnd> Of(TurnState state, int figure, int movement)
    {
        var moved = state.Live.Figures[figure];
        if (movement <= 0 || moved.Has("Immobilize") || moved.Has("Stun"))
            return [];

        var flies = state.Ground.Flies(moved);
        var start = state.HexOf(figure);
        // The best way to each hex at each cost.
        var ways = Enumerable.Range(0, movement + 1).Select(_ => new SortedDictionary<int, Way>()).ToArray();
        ways[0][start] = new Way(0, [], false);
        for (var cost = 0; cost < movement; cost++)
        {
            foreach (var (hex, way) in ways[cost])
            {
                if (way.Stops)
                    continue;
                foreach (var next in Steps(state, figure, hex, flies))
                {
                    var total = cost + (!flies && state.Board.ContentAt(next) == BoardGrid.Difficult ? Reach.DifficultStepCost : 1);
                    if (total > movement)
                        continue;
                    // A trap goes off once, however often the way comes back to it.
                    var hit = state.GroundAt(figure, next);
                    if (hit is { IsTrap: true } && way.Hexes.Contains(next))
                        hit = null;
                    var hurt = way.Hurt + (hit?.Damage ?? 0);
                    var longer = new Way(hurt, way.Hexes.Add(next), hit is not null && ReachGround.Stops(hit, hurt, moved.Health));
                    if (!ways[total].TryGetValue(next, out var known) || longer.Hurt > known.Hurt)
                        ways[total][next] = longer;
                }
            }
        }

        return
        [
            .. ways.SelectMany((atCost, cost) => atCost.Select(pair => (Hex: pair.Key, Way: pair.Value, Cost: cost)))
                .Where(end => end.Hex != start && state.FigureAt(end.Hex) < 0)
                .GroupBy(end => end.Hex)
                .Select(same => same.OrderByDescending(end => end.Way.Hurt).ThenBy(end => end.Cost).First())
                .OrderBy(end => end.Cost)
                .ThenBy(end => end.Hex)
                .Select(end => new PushEnd(end.Hex, end.Way.Hexes)),
        ];
    }

    /// <summary>The neighbours of <paramref name="hex"/> the figure can walk into: no wall between, nothing on it that stops it.</summary>
    private static IEnumerable<int> Steps(TurnState state, int figure, int hex, bool flies)
    {
        var moved = state.Live.Figures[figure];
        for (var edge = 0; edge < 6; edge++)
        {
            var next = state.Grid.Neighbors[hex][edge];
            if (next == -1 || state.Grid.Walls[hex][edge])
                continue;
            var content = state.Board.ContentAt(next);
            if (content == BoardGrid.Wall || (!flies && content == BoardGrid.Obstacle))
                continue;
            var there = state.FigureAt(next);
            if (there >= 0 && there != figure && !PushHexes.SameSide(moved, state.Live.Figures[there]))
                continue;
            yield return next;
        }
    }
}
