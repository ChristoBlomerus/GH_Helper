using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>Whose turn a situation is for.</summary>
public enum ActingSide
{
    /// <summary>A monster's: the players, their summons and the allied monsters are its targets.</summary>
    Monsters,

    /// <summary>
    /// A hero summon's, whose AI is the monsters' with the sides swapped (<c>CActorStatic.cs:514-625</c>): the enemy monsters that can be targeted
    /// are its targets. One that is invisible or asleep, and a neutral monster, stand in its way as an obstacle would; the rest are on its side.
    /// </summary>
    Party,
}

/// <summary>A solver situation built from journal data, with the way back from solver hexes to the game's tiles.</summary>
/// <param name="Rows">Hexes per column of the solver grid (the game's tile array width): hex = <c>y * Rows + x</c>.</param>
public sealed record BuiltSituation(MonsterSituation Situation, int Rows, int ActorHex)
{
    public int HexOf(int x, int y) => y * Rows + x;

    public (int X, int Y) TileOf(int hex) => (hex % Rows, hex / Rows);
}

/// <summary>
/// A board read once for many situations: its <see cref="BoardGrid"/> and the hex grid the solver works on, which keeps what it works out
/// about the board (distances, sight). Situations built from it (<see cref="SituationBuilder.Build(PreparedBoard, LiveBoard, int, MonsterAction, MonsterRules, Func{BoardFigure, int})"/>)
/// share that grid, so solving a monster after another on the same board does not start from nothing. Not for use from several threads at once.
/// </summary>
public sealed class PreparedBoard
{
    internal PreparedBoard(BoardGrid grid)
    {
        Grid = grid;
        Shared = new SharedBoard(grid.ToHexGrid());
    }

    public BoardGrid Grid { get; }

    internal SharedBoard Shared { get; }

    /// <summary>Whether every figure of <paramref name="live"/> stands on the grid: the board can be used for it wherever the figures have moved to.</summary>
    public bool Fits(LiveBoard live)
    {
        ArgumentNullException.ThrowIfNull(live);
        return live.Figures.All(figure => figure.X < Grid.Rows && figure.Y < Grid.Columns);
    }
}

/// <summary>
/// Turns the plugin's <c>map</c> line and a <c>live</c> line into a <see cref="MonsterSituation"/>. The board itself, and how the game's
/// tiles become solver hexes, is <see cref="BoardGrid"/>.
/// </summary>
public static class SituationBuilder
{
    /// <summary>Reads the board once for every situation on it (one per monster, per card): <paramref name="live"/> says where the figures stand, which sets how far the grid reaches.</summary>
    public static PreparedBoard Prepare(BoardMap map, LiveBoard live)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(live);
        return new PreparedBoard(GridOf(map, live));
    }

    /// <param name="actor">Index into <paramref name="live"/>'s figures of the monster whose turn it is.</param>
    /// <param name="initiativeOf">The initiative used to break focus ties for a player or summon: lower acts first.</param>
    public static BuiltSituation Build(
        BoardMap map,
        LiveBoard live,
        int actor,
        MonsterAction action,
        MonsterRules rules,
        Func<BoardFigure, int> initiativeOf)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(live);
        return Build(GridOf(map, live), null, live, actor, action, rules, initiativeOf, ActingSide.Monsters);
    }

    /// <summary>As the other build, on a board prepared once. <paramref name="live"/> must be the board that was prepared, or one with its figures on the same tiles.</summary>
    /// <param name="side">Whose turn it is; <paramref name="initiativeOf"/> breaks the ties between the figures it may target.</param>
    public static BuiltSituation Build(
        PreparedBoard prepared,
        LiveBoard live,
        int actor,
        MonsterAction action,
        MonsterRules rules,
        Func<BoardFigure, int> initiativeOf,
        ActingSide side = ActingSide.Monsters)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        ArgumentNullException.ThrowIfNull(live);
        if (!prepared.Fits(live))
            throw new ArgumentException("A figure stands off the prepared board: prepare the board again with this live line.", nameof(live));
        return Build(prepared.Grid, prepared.Shared, live, actor, action, rules, initiativeOf, side);
    }

    private static BoardGrid GridOf(BoardMap map, LiveBoard live) => BoardGrid.From(map, live.Figures.Select(f => (f.X, f.Y)));

    private static BuiltSituation Build(
        BoardGrid board,
        SharedBoard? shared,
        LiveBoard live,
        int actor,
        MonsterAction action,
        MonsterRules rules,
        Func<BoardFigure, int> initiativeOf,
        ActingSide side)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(initiativeOf);
        if (actor < 0 || actor >= live.Figures.Length)
            throw new ArgumentOutOfRangeException(nameof(actor));

        var figures = Enumerable.Repeat(' ', board.Size).ToArray();
        var contents = board.CopyContents();
        var initiatives = new int[board.Size];
        // Whether the contents differ from the prepared board's: an obstacle put in a figure's place, or a trap used up.
        var changed = false;
        foreach (var (x, y) in live.SprungTraps)
        {
            if (x < board.Rows && y < board.Columns && contents[board.HexOf(x, y)] == BoardGrid.Trap)
            {
                contents[board.HexOf(x, y)] = BoardGrid.Floor;
                changed = true;
            }
        }
        for (var i = 0; i < live.Figures.Length; i++)
        {
            var figure = live.Figures[i];
            var hex = board.HexOf(figure.X, figure.Y);
            // Monsters probably dead are put back after the rest (TurnState.LiveWithCasualties), where a figure may since have been moved:
            // the one that is there keeps the hex. The acting figure takes its own.
            if (i != actor && figures[hex] != ' ')
                continue;
            if (i == actor)
            {
                figures[hex] = 'A';
            }
            else if (side == ActingSide.Monsters && IsTarget(figure) && figure.Has("Sleep"))
            {
                // A monster does not go for a sleeping figure (CAbilityAttack.cs:337), which is still in its way.
                contents[hex] = BoardGrid.Obstacle;
                changed = true;
            }
            else if (side == ActingSide.Party ? IsPartyTarget(figure) : IsTarget(figure))
            {
                figures[hex] = 'C';
                initiatives[hex] = initiativeOf(figure);
            }
            else if (side == ActingSide.Party && !IsTarget(figure))
            {
                contents[hex] = BoardGrid.Obstacle;
                changed = true;
            }
            else
            {
                figures[hex] = 'M';
            }
        }

        var actorFigure = live.Figures[actor];
        // What is shared is worked out on the board's own contents, which changed ones are not.
        var situation = new MonsterSituation(board.Columns, board.Rows, rules, action, figures, contents, initiatives, board.CopyWalls()) { Shared = changed ? null : shared };
        return new BuiltSituation(situation, board.Rows, board.HexOf(actorFigure.X, actorFigure.Y));
    }

    /// <summary>Players, their summons and allied monsters are the monster's targets.</summary>
    internal static bool IsTarget(BoardFigure figure) =>
        figure.Role != FigureRole.Monster || string.Equals(figure.Faction, "ally", StringComparison.OrdinalIgnoreCase);

    /// <summary>The enemy monsters a hero summon can target.</summary>
    private static bool IsPartyTarget(BoardFigure figure) =>
        figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2" && !figure.Has("Invisible") && !figure.Has("Sleep");
}
