using System.Collections.Immutable;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor;

/// <summary>A hex a move can end on, and the movement it takes to get there.</summary>
public sealed record MoveEnd(int Hex, int Cost);

/// <summary>
/// Where the acting figure's move can end (docs/phase-3-plan.md, P3-M3), by Gloomhaven's movement rules:
/// <list type="bullet">
/// <item>A walk passes allies but not enemies, neutral figures or obstacles; difficult terrain costs 2; traps and hazardous terrain may be
/// stepped into (they hurt, which is the search's business, not a rule against it).</item>
/// <item>A jump passes over figures, obstacles and traps, and pays for difficult terrain only where it lands.</item>
/// <item>A flight passes over everything but walls, never pays for terrain, and may end on an obstacle.</item>
/// <item>Nothing crosses a wall. A closed door may be stepped onto, which opens it, but not walked past: the room behind is not revealed.</item>
/// <item>No move ends on another figure. Staying put is always one of the ends; an immobilized or stunned figure has no other.</item>
/// </list>
/// </summary>
public static class Reach
{
    private const int DifficultStepCost = 2;

    public static ImmutableArray<MoveEnd> Of(TurnState state, int amount, bool jump, bool fly)
    {
        ArgumentNullException.ThrowIfNull(state);
        var start = state.ActorHex;
        if (amount <= 0 || state.Actor.Has("Immobilize") || state.Actor.Has("Stun"))
            return [new MoveEnd(start, 0)];

        var costs = PathCosts(state, amount, passOver: jump || fly, payTerrain: !jump && !fly);
        var ends = ImmutableArray.CreateBuilder<MoveEnd>();
        foreach (var (hex, cost) in costs)
        {
            var total = cost + (jump && hex != start && state.Board.ContentAt(hex) == BoardGrid.Difficult ? DifficultStepCost - 1 : 0);
            if (total <= amount && CanEndOn(state, hex, fly))
                ends.Add(new MoveEnd(hex, total));
        }
        return ends.ToImmutable();
    }

    /// <summary>The cheapest path to every hex within <paramref name="amount"/>; a closed door is reached but not passed.</summary>
    private static Dictionary<int, int> PathCosts(TurnState state, int amount, bool passOver, bool payTerrain)
    {
        var grid = state.Grid;
        var costs = new Dictionary<int, int> { [state.ActorHex] = 0 };
        var frontier = new PriorityQueue<int, int>();
        frontier.Enqueue(state.ActorHex, 0);
        while (frontier.TryDequeue(out var hex, out var cost))
        {
            if (cost != costs[hex] || state.Board.ClosedDoors.Contains(hex))
                continue;
            for (var edge = 0; edge < 6; edge++)
            {
                var next = grid.Neighbors[hex][edge];
                if (next == -1 || grid.Walls[hex][edge] || !CanEnter(state, next, passOver))
                    continue;
                var step = payTerrain && state.Board.ContentAt(next) == BoardGrid.Difficult ? DifficultStepCost : 1;
                var total = cost + step;
                if (total > amount || (costs.TryGetValue(next, out var known) && known <= total))
                    continue;
                costs[next] = total;
                frontier.Enqueue(next, total);
            }
        }
        return costs;
    }

    private static bool CanEnter(TurnState state, int hex, bool passOver)
    {
        var content = state.Board.ContentAt(hex);
        if (content == BoardGrid.Wall)
            return state.Board.ClosedDoors.Contains(hex);
        if (passOver)
            return true;
        if (content == BoardGrid.Obstacle)
            return false;
        var figure = state.FigureAt(hex);
        return figure < 0 || state.SideOf(figure) is Side.Self or Side.Friend;
    }

    private static bool CanEndOn(TurnState state, int hex, bool fly)
    {
        if (hex == state.ActorHex)
            return true;
        if (state.FigureAt(hex) >= 0)
            return false;
        var content = state.Board.ContentAt(hex);
        if (content == BoardGrid.Wall)
            return state.Board.ClosedDoors.Contains(hex);
        return content != BoardGrid.Obstacle || fly;
    }
}
