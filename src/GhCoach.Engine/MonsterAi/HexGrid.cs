using System.Collections.Concurrent;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// The hex board of one scenario situation: neighbours, walls, hex-corner positions, distances and area-of-effect patterns. Hexes are
/// numbered column by column (<c>column * height + row</c>); odd columns sit half a hex lower. Ported from gloom's
/// <c>hexagonal_grid.py</c>. Line of sight is in <c>HexGrid.Sight.cs</c>.
/// </summary>
/// <remarks>
/// Content letters (as in gloom): space = open floor, X = wall (blocks sight and movement), O = obstacle (blocks movement and targeting,
/// not sight), T = trap, H = hazardous terrain, D = difficult terrain, I = ice. Figures: A = the acting monster, M = another monster,
/// C = a character (or summon the monster can target).
/// </remarks>
internal sealed partial class HexGrid
{
    private const int PatternGridSide = 21;

    // Concurrent: the advisor weighs the pairs of a hand on several threads, and they share one grid. A race only works an answer out twice.
    private readonly ConcurrentDictionary<int, int[]> _proximity = new();
    private readonly ConcurrentDictionary<(int Start, int Range), int[]> _withinRange = new();

    public HexGrid(int width, int height, bool[][] walls, char[] contents)
    {
        Width = width;
        Height = height;
        Size = width * height;

        Walls = walls.Select(w => (bool[])w.Clone()).ToArray();
        Contents = (char[])contents.Clone();
        Vertices = BuildVertices();
        Neighbors = BuildNeighbors();
        (EffectiveWalls, ExtraWalls) = BuildWalls();
    }

    public int Width { get; }

    public int Height { get; }

    public int Size { get; }

    /// <summary>The six neighbours of each hex (edge 0 is up-right, going counter-clockwise), -1 off the board.</summary>
    public Dictionary<int, int[]> Neighbors { get; }

    /// <summary>Thin walls on each hex edge, made symmetric for both hexes of the edge.</summary>
    public bool[][] Walls { get; }

    public char[] Contents { get; }

    /// <summary>Walls plus the edges of wall hexes: what blocks sight between adjacent hexes.</summary>
    public bool[][] EffectiveWalls { get; private set; } = [];

    /// <summary>Thin walls that are not just the border of a wall hex.</summary>
    public bool[][] ExtraWalls { get; private set; } = [];

    /// <summary>Six corner positions per hex.</summary>
    public Point[] Vertices { get; }

    public bool BlocksSight(int location) => Contents[location] == 'X';

    public Point Vertex(int location, int vertex) => Vertices[location * 6 + vertex];

    private Point[] BuildVertices()
    {
        ReadOnlySpan<int> columnShift = [1, 1, 0, 0, 0, 1];
        ReadOnlySpan<int> rowShift = [1, 2, 2, 1, 0, 0];

        var vertices = new Point[Size * 6];
        for (var location = 0; location < Size; location++)
        {
            var hexRow = location % Height;
            var hexColumn = location / Height;
            for (var vertex = 0; vertex < 6; vertex++)
            {
                var vertexColumn = hexColumn + columnShift[vertex];
                var vertexRow = 2 * hexRow + rowShift[vertex] + hexColumn % 2;

                double x = 3 * (vertexColumn / 2);
                if (vertexRow % 2 == 0)
                    x += 0.5 + vertexColumn % 2;
                else
                    x += 2.0 * (vertexColumn % 2);

                vertices[location * 6 + vertex] = new Point(x, Geometry.SqrtThreeOverTwo * vertexRow);
            }
        }
        return vertices;
    }

    private Dictionary<int, int[]> BuildNeighbors() => ComputeNeighbors(Width, Height);

    /// <summary>The six neighbours of every hex of a <paramref name="width"/> x <paramref name="height"/> board (edge 0 up-right, going counter-clockwise; -1 off the board).</summary>
    public static Dictionary<int, int[]> ComputeNeighbors(int width, int height)
    {
        var size = width * height;
        var neighbors = new Dictionary<int, int[]>(size);
        for (var location = 0; location < size; location++)
        {
            var row = location % height;
            var column = location / height;

            var bottomEdge = row == 0;
            var topEdge = row == height - 1;
            var leftEdge = column == 0;
            var rightEdge = column == width - 1;
            var baseColumnValue = (column + 1) % 2;
            var baseColumn = baseColumnValue == 1;

            var result = new[] { -1, -1, -1, -1, -1, -1 };
            if (!leftEdge)
            {
                if (!bottomEdge || !baseColumn)
                    result[3] = location - height - baseColumnValue;
                if (!topEdge || baseColumn)
                    result[2] = location - height + 1 - baseColumnValue;
            }
            if (!topEdge)
                result[1] = location + 1;
            if (!rightEdge)
            {
                if (!topEdge || baseColumn)
                    result[0] = location + height + 1 - baseColumnValue;
                if (!bottomEdge || !baseColumn)
                    result[5] = location + height - baseColumnValue;
            }
            if (!bottomEdge)
                result[4] = location - 1;

            neighbors[location] = result;
        }
        return neighbors;
    }

    private (bool[][] Effective, bool[][] Extra) BuildWalls()
    {
        var contentsWalls = Enumerable.Range(0, Size).Select(_ => new bool[6]).ToArray();
        var effective = new bool[Size][];
        for (var location = 0; location < Size; location++)
        {
            if (Contents[location] == 'X')
            {
                Array.Fill(contentsWalls[location], true);
                effective[location] = [true, true, true, true, true, true];
            }
            else
            {
                effective[location] = (bool[])Walls[location].Clone();
            }
        }

        // Make every wall symmetric: the same wall seen from the neighbouring hex.
        for (var location = 0; location < Size; location++)
        {
            for (var edge = 0; edge < 6; edge++)
            {
                var neighbor = Neighbors[location][edge];
                if (neighbor == -1)
                    continue;
                var neighborEdge = (edge + 3) % 6;
                if (Walls[location][edge])
                    Walls[neighbor][neighborEdge] = true;
                if (effective[location][edge])
                    effective[neighbor][neighborEdge] = true;
                if (contentsWalls[location][edge])
                    contentsWalls[neighbor][neighborEdge] = true;
            }
        }

        var extra = new bool[Size][];
        for (var location = 0; location < Size; location++)
        {
            extra[location] = new bool[6];
            for (var edge = 0; edge < 6; edge++)
                extra[location][edge] = Walls[location][edge] && !contentsWalls[location][edge];
        }
        return (effective, extra);
    }

    /// <summary>Whether two hexes touch with nothing between them: neighbours, and a path of one step that no wall or wall hex stops.</summary>
    public bool IsAdjacent(int locationA, int locationB)
    {
        if (Array.IndexOf(Neighbors[locationA], locationB) < 0)
            return false;
        return ProximityDistances(locationA)[locationB] == 1;
    }

    /// <summary>Steps from <paramref name="start"/> to every hex around walls and wall hexes, ignoring everything else (how range is counted).</summary>
    public int[] ProximityDistances(int start)
    {
        if (_proximity.TryGetValue(start, out var cached))
            return cached;

        var distances = new int[Size];
        Array.Fill(distances, SolverCollections.Unreachable);
        distances[start] = 0;

        var frontier = new Queue<int>();
        frontier.Enqueue(start);
        while (frontier.Count > 0)
        {
            var current = frontier.Dequeue();
            var distance = distances[current];
            for (var edge = 0; edge < 6; edge++)
            {
                var neighbor = Neighbors[current][edge];
                if (neighbor == -1 || BlocksSight(neighbor) || Walls[current][edge])
                    continue;
                if (distance + 1 < distances[neighbor])
                {
                    frontier.Enqueue(neighbor);
                    distances[neighbor] = distance + 1;
                }
            }
        }

        _proximity[start] = distances;
        return distances;
    }

    /// <summary>Hexes within <paramref name="range"/> steps of <paramref name="start"/>, not counting the start itself.</summary>
    public int[] LocationsWithinRange(int start, int range)
    {
        if (_withinRange.TryGetValue((start, range), out var cached))
            return cached;

        int[] result;
        if (range < 1)
        {
            result = [];
        }
        else
        {
            var distances = ProximityDistances(start);
            result = Enumerable.Range(0, Size).Where(l => distances[l] > 0 && distances[l] <= range).ToArray();
        }
        _withinRange[(start, range)] = result;
        return result;
    }

    public int ApplyOffset(int center, HexOffset offset) => HexOffsets.Apply(center, offset, Height, Size);

    /// <summary>
    /// Every placement of <paramref name="relativePattern"/> (in all twelve rotations and mirrorings, with every one of its hexes pinned
    /// on each hex of <paramref name="hexes"/>) as the hexes it covers, in pattern order; hexes that fall off the board are dropped.
    /// </summary>
    public List<int[]> PatternsHittingHexes(IReadOnlyList<int> hexes, IReadOnlyList<HexOffset> relativePattern)
    {
        const int gridSize = PatternGridSide * PatternGridSide;
        const int gridCenter = (gridSize - 1) / 2;

        var seen = new HashSet<string>();
        var normalized = new List<HexOffset[]>();
        foreach (var pin in relativePattern)
        {
            for (var rotation = 0; rotation < 12; rotation++)
            {
                var placed = relativePattern
                    .Select(offset => HexOffsets.Apply(gridCenter, HexOffsets.Rotate(HexOffsets.Pin(offset, pin), rotation), PatternGridSide, gridSize))
                    .ToArray();
                if (seen.Add(string.Join(",", placed)))
                    normalized.Add(placed.Select(l => HexOffsets.Between(gridCenter, l, PatternGridSide)).ToArray());
            }
        }

        var result = new List<int[]>();
        foreach (var pattern in normalized)
        {
            foreach (var hex in hexes)
            {
                result.Add(pattern.Select(offset => ApplyOffset(hex, offset)).Where(l => l != -1).ToArray());
            }
        }
        return result;
    }
}
