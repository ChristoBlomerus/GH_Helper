namespace GhCoach.Engine.MonsterAi;

/// <summary>A displacement on the hex grid in the solver's three-axis form (x = rows, y and z = the two diagonal directions).</summary>
public readonly record struct HexOffset(int X, int Y, int Z);

/// <summary>
/// Offset arithmetic on the column-major hex grid (hex <c>n</c> is row <c>n % height</c> of column <c>n / height</c>; odd columns sit
/// half a hex lower). Ported from gloom's <c>utils.py</c>; Python's floor division is kept where operands can be negative.
/// </summary>
public static class HexOffsets
{
    /// <summary>Division that rounds toward negative infinity, like Python's <c>//</c>.</summary>
    internal static int FloorDiv(int value, int divisor) => (int)Math.Floor((double)value / divisor);

    /// <summary>The offset that leads from <paramref name="center"/> to <paramref name="location"/>... as the solver counts it (center minus location in columns).</summary>
    public static HexOffset Between(int center, int location, int gridHeight)
    {
        var locationRow = location % gridHeight;
        var locationColumn = location / gridHeight;
        var centerRow = center % gridHeight;
        var centerColumn = center / gridHeight;

        var x = locationRow - centerRow;
        var columnDelta = centerColumn - locationColumn;
        var y = centerColumn % 2 == 0 ? FloorDiv(columnDelta + 1, 2) : FloorDiv(columnDelta, 2);
        var z = columnDelta - y;
        return new HexOffset(x, y, z);
    }

    /// <summary>The hex reached by applying <paramref name="offset"/> to <paramref name="center"/>, or -1 when it leaves the grid.</summary>
    public static int Apply(int center, HexOffset offset, int gridHeight, int gridSize)
    {
        var location = center;
        var column = center / gridHeight;

        var columnDelta = offset.Y + offset.Z;

        location += offset.X - offset.Z;
        location -= columnDelta * gridHeight;
        location += FloorDiv(columnDelta + column % 2, 2);

        column -= columnDelta;

        // Off the top or bottom of the board.
        if (FloorDiv(location, gridHeight) != column)
            return -1;

        // Off the left or right of the board.
        if (location < 0 || location >= gridSize)
            return -1;

        return location;
    }

    /// <summary>Rotation 0-5 turns by 60 degrees steps; 6-11 are the mirrored versions.</summary>
    public static HexOffset Rotate(HexOffset offset, int rotation)
    {
        int[] values;
        if (rotation < 6)
        {
            values = [offset.X, offset.Y, offset.Z, 0, 0, 0];
        }
        else
        {
            rotation -= 6;
            values = [offset.X, 0, 0, 0, offset.Z, offset.Y];
        }

        var turned = new int[6];
        for (var i = 0; i < 6; i++)
            turned[i] = values[(i + rotation) % 6];

        return new HexOffset(turned[0] - turned[3], turned[1] - turned[4], turned[2] - turned[5]);
    }

    /// <summary>The offset relative to a pinned hex of the pattern.</summary>
    public static HexOffset Pin(HexOffset offset, HexOffset pin) => new(offset.X - pin.X, offset.Y - pin.Y, offset.Z - pin.Z);
}
