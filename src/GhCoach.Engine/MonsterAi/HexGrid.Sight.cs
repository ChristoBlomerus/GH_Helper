using System.Collections.Concurrent;

namespace GhCoach.Engine.MonsterAi;

/// <summary>Line of sight on the hex board: Gloomhaven's corner-to-corner rule and the full-hex rule of Frosthaven and Jaws of the Lion.</summary>
internal sealed partial class HexGrid
{
    private const int InsideBounds = 1;
    private const int OutsideBoundZero = 2;
    private const int OutsideBoundOne = 3;

    private readonly ConcurrentDictionary<(int, int, bool), bool> _sight = new();

    /// <summary>Whether <paramref name="locationA"/> and <paramref name="locationB"/> can see each other. Cached by rule, so a grid shared by situations under different rules answers each under its own; the answer is symmetric.</summary>
    public bool HasSight(int locationA, int locationB, bool vertexRule)
    {
        var key = locationA < locationB ? (locationA, locationB, vertexRule) : (locationB, locationA, vertexRule);
        if (_sight.TryGetValue(key, out var cached))
            return cached;

        var result = vertexRule ? HasVertexSight(locationA, locationB) : HasFullHexSight(locationA, locationB);
        _sight[key] = result;
        return result;
    }

    /// <summary>Hexes (row lower, column lower, row upper, column upper) that can hold something between the two hexes.</summary>
    private (int RowLower, int ColumnLower, int RowUpper, int ColumnUpper) Bounds(int locationA, int locationB)
    {
        var columnA = locationA / Height;
        var columnB = locationB / Height;
        int columnLower, columnUpper;
        if (columnA < columnB)
        {
            columnLower = Math.Max(columnA - 1, 0);
            columnUpper = Math.Min(columnB + 2, Width);
        }
        else
        {
            columnLower = Math.Max(columnB - 1, 0);
            columnUpper = Math.Min(columnA + 2, Width);
        }

        var rowA = locationA - columnA * Height;
        var rowB = locationB - columnB * Height;
        int rowLower, rowUpper;
        if (rowA < rowB)
        {
            rowLower = Math.Max(rowA - 1, 0);
            rowUpper = Math.Min(rowB + 2, Height);
        }
        else
        {
            rowLower = Math.Max(rowB - 1, 0);
            rowUpper = Math.Min(rowA + 2, Height);
        }
        return (rowLower, columnLower, rowUpper, columnUpper);
    }

    /// <summary>The segments in the bounds that stop sight: the three diagonals of every wall hex, and every thin wall.</summary>
    private IEnumerable<Segment> Occluders((int RowLower, int ColumnLower, int RowUpper, int ColumnUpper) bounds)
    {
        for (var column = bounds.ColumnLower; column < bounds.ColumnUpper; column++)
        {
            var columnLocation = column * Height;
            for (var row = bounds.RowLower; row < bounds.RowUpper; row++)
            {
                var location = columnLocation + row;
                if (BlocksSight(location))
                {
                    for (var vertex = 0; vertex < 3; vertex++)
                        yield return new Segment(Vertex(location, vertex), Vertex(location, (vertex + 3) % 6));
                }

                for (var edge = 0; edge < 3; edge++)
                {
                    if (ExtraWalls[location][edge])
                        yield return new Segment(Vertex(location, edge), Vertex(location, (edge + 1) % 6));
                }
            }
        }
    }

    private bool LineIsClear((int RowLower, int ColumnLower, int RowUpper, int ColumnUpper) bounds, Point from, Point to)
    {
        if (from == to)
            return true;
        var line = new Segment(from, to);
        return Occluders(bounds).All(occluder => !Geometry.SegmentsIntersect(line, occluder));
    }

    /// <summary>A corner is "at a wall" when a wall edge (thin or wall hex) touches it.</summary>
    private bool VertexAtWall(int location, int vertex)
    {
        if (EffectiveWalls[location][vertex])
            return true;
        if (EffectiveWalls[location][(vertex + 5) % 6])
            return true;
        // gloom reads the last hex of the board here when the neighbour is off the board (Python's index -1); nothing sits beyond the edge.
        var neighbor = Neighbors[location][vertex];
        return neighbor != -1 && EffectiveWalls[neighbor][(vertex + 4) % 6];
    }

    /// <summary>Gloomhaven: a clear line between any corner of one hex and any corner of the other, neither corner at a wall.</summary>
    private bool HasVertexSight(int locationA, int locationB)
    {
        var bounds = Bounds(locationA, locationB);
        for (var vertexA = 0; vertexA < 6; vertexA++)
        {
            if (VertexAtWall(locationA, vertexA))
                continue;
            for (var vertexB = 0; vertexB < 6; vertexB++)
            {
                if (VertexAtWall(locationB, vertexB))
                    continue;
                if (LineIsClear(bounds, Vertex(locationA, vertexA), Vertex(locationB, vertexB)))
                    return true;
            }
        }
        return false;
    }

    /// <summary>The hex edge (0-5) on which to cut both hexes to represent their volumes: the one most perpendicular to the line between them.</summary>
    private int CrossSectionEdge(int locationA, int locationB)
    {
        var direction = Geometry.Direction(new Segment(Vertex(locationA, 0), Vertex(locationB, 0)));
        var dotWithUp = direction.Y;
        if (dotWithUp > Geometry.Cos30)
            return 0;
        if (dotWithUp <= -Geometry.Cos30)
            return 3;

        var crossWithUp = direction.X;
        if (dotWithUp > 0.0)
            return crossWithUp < 0.0 ? 1 : 5;
        return crossWithUp < 0.0 ? 2 : 4;
    }

    /// <summary>Frosthaven and Jaws of the Lion: some point of one hex sees some point of the other.</summary>
    private bool HasFullHexSight(int locationA, int locationB)
    {
        // Neighbouring hexes: sight unless walls close all of the shared edge and both adjoining corners.
        var edge = Array.IndexOf(Neighbors[locationA], locationB);
        if (edge >= 0)
        {
            if (!EffectiveWalls[locationA][edge])
                return true;
            var neighborEdge = (edge + 3) % 6;
            if (!EffectiveWalls[locationA][(edge + 1) % 6] && !EffectiveWalls[locationB][(neighborEdge + 5) % 6])
                return true;
            if (!EffectiveWalls[locationA][(edge + 5) % 6] && !EffectiveWalls[locationB][(neighborEdge + 1) % 6])
                return true;
            return false;
        }

        var set = OccluderMappings(locationA, locationB);
        if (set is null)
            return false;
        foreach (var x in VisibilityWindows.Intersections(set.All))
        {
            if (VisibilityWindows.At(x, set).Count > 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Maps each occluder between the hexes onto the unit square of "from where on hex A to where on hex B": a line cutting the square
    /// bounds the area it blocks. Null when one occluder blocks everything.
    /// </summary>
    private OccluderMappingSet? OccluderMappings(int locationA, int locationB)
    {
        var crossSection = CrossSectionEdge(locationA, locationB);

        var sourceVertex0 = Vertex(locationA, crossSection);
        var sourceVertex1 = Vertex(locationA, (crossSection + 3) % 6);
        var targetVertex0 = Vertex(locationB, crossSection);
        var targetVertex1 = Vertex(locationB, (crossSection + 3) % 6);
        var edgeSource = new Segment(sourceVertex0, sourceVertex1);
        var edgeOne = new Segment(sourceVertex1, targetVertex1);
        var edgeTarget = new Segment(targetVertex1, targetVertex0);
        var edgeZero = new Segment(targetVertex0, sourceVertex0);
        var directionSource = Geometry.Direction(edgeSource);
        var directionOne = Geometry.Direction(edgeOne);
        var directionTarget = Geometry.Direction(edgeTarget);
        var directionZero = Geometry.Direction(edgeZero);

        OccluderMapping MappingOf(Point point)
        {
            var atZero = Geometry.OccluderTargetIntersection(new Segment(sourceVertex0, point), new Segment(targetVertex0, targetVertex1));
            var atOne = Geometry.OccluderTargetIntersection(new Segment(sourceVertex1, point), new Segment(targetVertex0, targetVertex1));
            return new OccluderMapping(atZero, atOne, atOne - atZero);
        }

        int StatusOf(Point point)
        {
            if (!Geometry.WithinBound(point, edgeOne, directionOne))
                return OutsideBoundOne;
            return Geometry.WithinBound(point, edgeZero, directionZero) ? InsideBounds : OutsideBoundZero;
        }

        var all = new List<OccluderMapping> { new(0.0, 0.0, 0.0), new(1.0, 1.0, 0.0) };
        var below = new List<IndexedOccluder>();
        var above = new List<IndexedOccluder>();
        var inside = new List<InternalOccluder>();

        foreach (var line in Occluders(Bounds(locationA, locationB)))
        {
            if (!Geometry.WithinBound(line.A, edgeSource, directionSource) || !Geometry.WithinBound(line.A, edgeTarget, directionTarget))
            {
                if (!Geometry.WithinBound(line.B, edgeSource, directionSource) || !Geometry.WithinBound(line.B, edgeTarget, directionTarget))
                    continue;
            }

            var statusA = StatusOf(line.A);
            var statusB = StatusOf(line.B);

            if ((statusA == OutsideBoundZero && statusB == OutsideBoundOne) || (statusA == OutsideBoundOne && statusB == OutsideBoundZero))
                return null;

            if (statusA == InsideBounds && statusB == OutsideBoundZero)
            {
                var mapping = MappingOf(line.A);
                below.Add(new IndexedOccluder(mapping, all.Count));
                all.Add(mapping);
            }
            else if (statusA == InsideBounds && statusB == OutsideBoundOne)
            {
                var mapping = MappingOf(line.A);
                above.Add(new IndexedOccluder(mapping, all.Count));
                all.Add(mapping);
            }
            else if (statusA == OutsideBoundZero && statusB == InsideBounds)
            {
                var mapping = MappingOf(line.B);
                below.Add(new IndexedOccluder(mapping, all.Count));
                all.Add(mapping);
            }
            else if (statusA == OutsideBoundOne && statusB == InsideBounds)
            {
                var mapping = MappingOf(line.B);
                above.Add(new IndexedOccluder(mapping, all.Count));
                all.Add(mapping);
            }
            else if (statusA == InsideBounds && statusB == InsideBounds)
            {
                var first = MappingOf(line.A);
                var second = MappingOf(line.B);
                inside.Add(new InternalOccluder(first, second, all.Count, all.Count + 1));
                all.Add(first);
                all.Add(second);
            }
        }

        return new OccluderMappingSet(all, below, above, inside);
    }
}
