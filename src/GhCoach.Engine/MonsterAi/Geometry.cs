namespace GhCoach.Engine.MonsterAi;

/// <summary>A point in the solver's hex-corner plane.</summary>
internal readonly record struct Point(double X, double Y);

/// <summary>A segment between two points.</summary>
internal readonly record struct Segment(Point A, Point B);

/// <summary>
/// The line maths of the line-of-sight tests, ported from gloom's <c>utils.py</c>. The tolerances and the order of operations are kept as
/// they are, because the answers depend on them (a sight line that only touches a wall corner counts as blocked).
/// </summary>
internal static class Geometry
{
    public const double Epsilon = 1e-12;

    /// <summary>cos(30 degrees): decides which of a hex's three cross-section axes faces the other hex.</summary>
    public static readonly double Cos30 = Math.Cos(30.0 / 180.0 * Math.PI);

    public static readonly double SqrtThreeOverTwo = Math.Sqrt(3.0) / 2.0;

    /// <summary>The segment grown by <see cref="Epsilon"/> at both ends.</summary>
    public static Segment Lengthen(Segment line)
    {
        var dx = line.B.X - line.A.X;
        var dy = line.B.Y - line.A.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        var addX = Epsilon * (dx / length);
        var addY = Epsilon * (dy / length);
        return new Segment(new Point(line.A.X - addX, line.A.Y - addY), new Point(line.B.X + addX, line.B.Y + addY));
    }

    public static Point Direction(Segment line)
    {
        var dx = line.B.X - line.A.X;
        var dy = line.B.Y - line.A.Y;
        var length = Math.Sqrt(dx * dx + dy * dy);
        return new Point(dx / length, dy / length);
    }

    public static double Cross(Point a, Point b) => a.X * b.Y - a.Y * b.X;

    public static double Distance(Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Whether two segments (each grown a hair) touch, collinear overlap included.</summary>
    public static bool SegmentsIntersect(Segment lineA, Segment lineB)
    {
        lineA = Lengthen(lineA);
        lineB = Lengthen(lineB);

        var a = lineA.A;
        var b = lineA.B;
        var c = lineB.A;
        var d = lineB.B;
        var denominator = (b.X - a.X) * (d.Y - c.Y) - (b.Y - a.Y) * (d.X - c.X);
        var numerator1 = (a.Y - c.Y) * (d.X - c.X) - (a.X - c.X) * (d.Y - c.Y);
        var numerator2 = (a.Y - c.Y) * (b.X - a.X) - (a.X - c.X) * (b.Y - a.Y);

        if (denominator == 0)
        {
            if (numerator1 == 0 && numerator2 == 0)
            {
                double u, v, x, y;
                if (a.X != b.X)
                {
                    u = Math.Min(a.X, b.X);
                    v = Math.Max(a.X, b.X);
                    x = Math.Min(c.X, d.X);
                    y = Math.Max(c.X, d.X);
                }
                else
                {
                    u = Math.Min(a.Y, b.Y);
                    v = Math.Max(a.Y, b.Y);
                    x = Math.Min(c.Y, d.Y);
                    y = Math.Max(c.Y, d.Y);
                }
                if (x <= u && u <= y)
                    return true;
                if (x <= v && v <= y)
                    return true;
                if (x >= u && u >= y)
                    return true;
            }
            return false;
        }

        var r = numerator1 / denominator;
        var s = numerator2 / denominator;
        return r is >= 0 and <= 1.0 && s is >= 0 and <= 1;
    }

    /// <summary>Where along <paramref name="target"/> (0 to 1) the line from <paramref name="line"/>'s start through its end crosses it. Never parallel.</summary>
    public static double OccluderTargetIntersection(Segment line, Segment target)
    {
        var a = line.A;
        var b = line.B;
        var c = target.A;
        var d = target.B;
        var denominator = (b.X - a.X) * (d.Y - c.Y) - (b.Y - a.Y) * (d.X - c.X);
        var numerator2 = (a.Y - c.Y) * (b.X - a.X) - (a.X - c.X) * (b.Y - a.Y);
        return numerator2 / denominator;
    }

    /// <summary>True when <paramref name="location"/> lies strictly on the inner side of <paramref name="line"/> (a corner of the line itself does not).</summary>
    public static bool WithinBound(Point location, Segment line, Point lineDirection)
    {
        if (location == line.A || location == line.B)
            return false;
        var toLocation = Direction(new Segment(line.A, location));
        return Cross(lineDirection, toLocation) < -Epsilon;
    }
}
