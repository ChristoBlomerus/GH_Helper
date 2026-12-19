using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor.Progress;

/// <summary>What the plays so far have done towards where the character is heading (§3s).</summary>
/// <param name="Hexes">The hexes it is nearer by.</param>
/// <param name="Worth">What that is worth, a door opened included.</param>
/// <param name="Door">The closed door a move ended on, which opens it; -1 when none did.</param>
internal sealed record ProgressMade(int Hexes, double Worth, int Door)
{
    public static ProgressMade None { get; } = new(0, 0, -1);

    public ProgressMade Moved(ProgressGoals goals, int from, int to, BoardGrid board)
    {
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(board);
        return new(Hexes + goals.Hexes(from, to), Worth + goals.Worth(from, to, board), board.ClosedDoors.Contains(to) ? to : Door);
    }
}
