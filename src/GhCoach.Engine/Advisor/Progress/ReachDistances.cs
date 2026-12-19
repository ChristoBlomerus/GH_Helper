using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor.Progress;

/// <summary>
/// How far each character is from the goal of a reach objective (<c>ActorReachPosition</c>, <c>AnyActorReachPosition</c>), for the Goal tile
/// (docs/phase-4-review-plan.md §4j). It is the advisor's own walking distance (<see cref="ProgressGoals.DistancesTo"/>): walls and obstacles are
/// gone round, difficult terrain costs 2, a closed door is no way through.
/// </summary>
public static class ReachDistances
{
    /// <summary>
    /// The steps from each character on the board to the nearest goal hex that has been revealed.
    /// </summary>
    /// <returns>
    /// Null when no goal hex is revealed yet (the objective lists only those on tiles already open). A character with no way to any goal is
    /// left out; one standing on a goal is 0.
    /// </returns>
    public static ImmutableDictionary<string, int>? Of(BoardMap map, LiveBoard live, LiveObjective reach)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(reach);

        var board = BoardGrid.From(map, live.Figures.Select(figure => (figure.X, figure.Y)));
        var goals = reach.Positions
            .Where(tile => tile.X >= 0 && tile.X < board.Rows && tile.Y >= 0 && tile.Y < board.Columns)
            .Select(tile => board.HexOf(tile.X, tile.Y))
            .ToImmutableArray();
        if (goals.IsEmpty)
            return null;

        var distance = ProgressGoals.DistancesTo(board, board.ToHexGrid(), goals);
        return live.Figures
            .Where(figure => figure.Role == FigureRole.Player && figure.X >= 0 && figure.X < board.Rows && figure.Y >= 0 && figure.Y < board.Columns)
            .Select(figure => (figure.ClassId, Steps: distance[board.HexOf(figure.X, figure.Y)]))
            .Where(pair => pair.Steps != ProgressGoals.Unreached)
            .ToImmutableDictionary(pair => pair.ClassId, pair => pair.Steps, StringComparer.Ordinal);
    }
}
