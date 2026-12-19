using System.Collections.Immutable;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor.Progress;

internal enum GoalKind
{
    /// <summary>A goal hex of a reach objective, this character's own.</summary>
    GoalHex,

    /// <summary>The one door the party goes to when nothing else is in view.</summary>
    Door,

    /// <summary>The nearest loot token, for a loot objective.</summary>
    Loot,

    /// <summary>The nearest enemy, when none in view can come to the party: each is asleep, or of a kind that never moves.</summary>
    Waiting,
}

/// <summary>
/// Where one character is heading in a room, and what getting nearer is worth (docs/phase-3-completion-plan.md §3s). A hex of the way is
/// worth <c>v / m</c>: a round of the character (<c>v</c>) over the hexes it usually moves in one (<c>m</c>).
/// </summary>
/// <param name="ClassId">The character the goals are for.</param>
/// <param name="Distance">The steps from each hex to the target, difficult terrain counting 2; <see cref="Unreached"/> where there is no way.</param>
/// <param name="Floor">Distances this small all count the same: a character waiting at a door gains nothing by closing on it.</param>
/// <param name="Move">The hexes the character usually moves in a turn (<c>m</c>).</param>
/// <param name="Round">What a round of the character is worth, in health (<c>v</c>).</param>
internal sealed record ProgressGoals(GoalKind Kind, string ClassId, ImmutableArray<int> Distance, int Floor, int Move, double Round)
{
    public const int Unreached = int.MaxValue;

    /// <summary>What opening a door before the party is there counts against the play, in hexes, so that a tie never opens it.</summary>
    private const double EarlyHexes = 0.5;

    /// <summary>Whether every other character is within its usual move of the door.</summary>
    public bool OthersAtDoor { get; init; }

    /// <summary>The loot tokens still to pick up; empty for the other kinds.</summary>
    public ImmutableHashSet<int> Tokens { get; init; } = [];

    public double PerHex => Round / Math.Max(1, Move);

    /// <summary>The hexes a move from <paramref name="from"/> to <paramref name="to"/> brings the character nearer; less than nothing when it goes away.</summary>
    public int Hexes(int from, int to)
    {
        var (before, after) = (Potential(from), Potential(to));
        return before == Unreached || after == Unreached ? 0 : before - after;
    }

    /// <summary>Whether a move from <paramref name="from"/> to <paramref name="to"/> opens the door with everyone at it.</summary>
    public bool Opens(int from, int to, BoardGrid board) => Kind == GoalKind.Door && OthersAtDoor && from != to && board.ClosedDoors.Contains(to);

    /// <summary>What a move from <paramref name="from"/> to <paramref name="to"/> is worth.</summary>
    public double Worth(int from, int to, BoardGrid board)
    {
        var worth = Hexes(from, to) * PerHex;
        // Opening the door is its own step: a round of the party's time with everyone there, and a little less than nothing before.
        if (Kind == GoalKind.Door && from != to && board.ClosedDoors.Contains(to))
            worth += OthersAtDoor ? Round : -EarlyHexes * PerHex;
        return worth;
    }

    private int Potential(int hex) => Distance[hex] == Unreached ? Unreached : Math.Max(Distance[hex], Floor);

    /// <summary>
    /// The steps from every hex to the nearest of <paramref name="targets"/>: walls and obstacles are gone round, figures are not (they move),
    /// and a closed door is a way in only when it is itself a target. Difficult terrain costs 2 to step into.
    /// </summary>
    public static ImmutableArray<int> DistancesTo(BoardGrid board, HexGrid grid, IEnumerable<int> targets)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(targets);

        var distance = new int[grid.Size];
        Array.Fill(distance, Unreached);
        var frontier = new PriorityQueue<int, int>();
        foreach (var target in targets)
        {
            distance[target] = 0;
            frontier.Enqueue(target, 0);
        }

        while (frontier.TryDequeue(out var hex, out var cost))
        {
            if (cost != distance[hex])
                continue;
            // The way is walked towards the target, so stepping from a neighbour into this hex is what costs.
            var step = board.ContentAt(hex) == BoardGrid.Difficult ? Reach.DifficultStepCost : 1;
            for (var edge = 0; edge < 6; edge++)
            {
                var next = grid.Neighbors[hex][edge];
                if (next == -1 || grid.Walls[hex][edge] || board.ContentAt(next) is BoardGrid.Wall or BoardGrid.Obstacle)
                    continue;
                if (cost + step >= distance[next])
                    continue;
                distance[next] = cost + step;
                frontier.Enqueue(next, cost + step);
            }
        }
        return [.. distance];
    }
}
