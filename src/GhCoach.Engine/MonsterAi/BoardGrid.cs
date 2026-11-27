using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// The revealed board of a <c>map</c> line as the hex arrays the solver and the advisor work on.
/// The game's tiles are in "odd-r" offset coordinates (odd rows shifted half a hex right). The solver's grid has odd columns shifted the
/// same way, so the game's row <c>y</c> becomes the solver's column and the game's <c>x</c> its row; that keeps every neighbour relation.
/// Contents use the solver's letters: space floor, <c>X</c> wall (also a closed door and every hex not revealed), <c>O</c> obstacle,
/// <c>T</c> trap, <c>H</c> hazardous terrain, <c>D</c> difficult terrain.
/// </summary>
public sealed class BoardGrid
{
    public const char Floor = ' ';
    public const char Wall = 'X';
    public const char Obstacle = 'O';
    public const char Trap = 'T';
    public const char Hazard = 'H';
    public const char Difficult = 'D';

    private static readonly HashSet<string> DamagingProps = new(StringComparer.Ordinal) { "Trap", "TerrainHotCoals", "TerrainThorns" };
    private static readonly HashSet<string> DifficultProps = new(StringComparer.Ordinal) { "TerrainWater", "TerrainRubble" };

    private readonly char[] _contents;
    private readonly bool[][] _walls;

    private BoardGrid(int rows, int columns, char[] contents, bool[][] walls, ImmutableHashSet<int> closedDoors, bool summonsReturnToOwner)
    {
        Rows = rows;
        Columns = columns;
        _contents = contents;
        _walls = walls;
        ClosedDoors = closedDoors;
        SummonsReturnToOwner = summonsReturnToOwner;
    }

    /// <summary>The map is played with the house rule that brings a summon with nobody to focus on back to its owner.</summary>
    public bool SummonsReturnToOwner { get; }

    /// <summary>Hexes per solver column: the game's tile array width.</summary>
    public int Rows { get; }

    /// <summary>Solver columns: the game's tile array height.</summary>
    public int Columns { get; }

    public int Size => Rows * Columns;

    /// <summary>Door hexes that are still closed. They count as walls; a character can still step onto one to open it.</summary>
    public ImmutableHashSet<int> ClosedDoors { get; }

    public int HexOf(int x, int y) => y * Rows + x;

    public (int X, int Y) TileOf(int hex) => (hex % Rows, hex / Rows);

    public char ContentAt(int hex) => _contents[hex];

    /// <summary>A copy of the contents, one letter per hex.</summary>
    public char[] CopyContents() => (char[])_contents.Clone();

    /// <summary>A copy of the walls: six flags per hex (edge 0 up-right, counter-clockwise), set between hexes of rooms no door joins.</summary>
    public bool[][] CopyWalls() => _walls.Select(edges => (bool[])edges.Clone()).ToArray();

    internal HexGrid ToHexGrid() => new(Columns, Rows, _walls, _contents);

    /// <param name="tiles">Tiles that must fit on the grid besides the map's own hexes (where the figures stand).</param>
    public static BoardGrid From(BoardMap map, IEnumerable<(int X, int Y)> tiles)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(tiles);

        var all = map.Hexes.Select(h => (h.X, h.Y)).Concat(tiles).ToList();
        var rows = Math.Max(map.Width, Math.Max(all.Select(t => t.X).DefaultIfEmpty(0).Max(), 0) + 1);
        var columns = Math.Max(map.Height, Math.Max(all.Select(t => t.Y).DefaultIfEmpty(0).Max(), 0) + 1);
        var size = rows * columns;

        var contents = Enumerable.Repeat(Wall, size).ToArray();
        var hexByTile = new Dictionary<(int X, int Y), BoardHex>();
        var closedDoors = ImmutableHashSet.CreateBuilder<int>();
        var propsByTile = map.Props.ToLookup(p => (p.X, p.Y), p => p.Kind);
        foreach (var hex in map.Hexes)
        {
            hexByTile[(hex.X, hex.Y)] = hex;
            contents[hex.Y * rows + hex.X] = ContentOf(hex, propsByTile[(hex.X, hex.Y)]);
            if (hex.IsDoor && !hex.IsOpenDoor)
                closedDoors.Add(hex.Y * rows + hex.X);
        }

        return new BoardGrid(rows, columns, contents, RoomWalls(rows, columns, hexByTile), closedDoors.ToImmutable(), map.ReturnsSummonsToOwner);
    }

    /// <summary>A wall wherever two revealed neighbours share no room, as in the game's <c>IsTileAdjacent</c>.</summary>
    private static bool[][] RoomWalls(int rows, int columns, Dictionary<(int X, int Y), BoardHex> hexByTile)
    {
        var size = rows * columns;
        var walls = Enumerable.Range(0, size).Select(_ => new bool[6]).ToArray();
        var neighbors = HexGrid.ComputeNeighbors(columns, rows);
        for (var hex = 0; hex < size; hex++)
        {
            if (!hexByTile.TryGetValue((hex % rows, hex / rows), out var here))
                continue;
            for (var edge = 0; edge < 6; edge++)
            {
                var neighbor = neighbors[hex][edge];
                if (neighbor == -1 || !hexByTile.TryGetValue((neighbor % rows, neighbor / rows), out var there))
                    continue;
                if (!here.SharesRoomWith(there))
                    walls[hex][edge] = true;
            }
        }
        return walls;
    }

    /// <remarks>
    /// An obstacle the map starts with is a hex nobody can walk on, with the prop. One placed during play leaves its hex walkable and blocks it
    /// instead, and for a moment after a room is revealed the blocked bit is missing, so the prop alone is enough. Scenery that covers more
    /// than one hex has the prop on one of them only, so any other blocked hex is an obstacle too.
    /// </remarks>
    private static char ContentOf(BoardHex hex, IEnumerable<string> props)
    {
        var kinds = props.ToHashSet(StringComparer.Ordinal);
        if (hex.IsDoor)
            return hex.IsOpenDoor ? Floor : Wall;
        if (kinds.Contains("Obstacle"))
            return Obstacle;
        if (!hex.IsWalkable)
            return Wall;
        if (hex.IsBlocked)
            return Obstacle;
        if (kinds.Contains("Trap"))
            return Trap;
        if (kinds.Overlaps(DamagingProps))
            return Hazard;
        return hex.IsDifficult || kinds.Overlaps(DifficultProps) ? Difficult : Floor;
    }
}
