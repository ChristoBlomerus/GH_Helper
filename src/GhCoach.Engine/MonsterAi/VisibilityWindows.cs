namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// An occluder seen from one hex towards another, as the line it casts on the unit square of "which point of the first hex sees which
/// point of the second": its height at x = 0, at x = 1, and the slope between them.
/// </summary>
internal readonly record struct OccluderMapping(double AtZero, double AtOne, double Slope);

internal readonly record struct IndexedOccluder(OccluderMapping Mapping, int Index);

/// <summary>An occluder with both ends inside the square: a blocked band between two lines.</summary>
internal readonly record struct InternalOccluder(OccluderMapping First, OccluderMapping Second, int FirstIndex, int SecondIndex);

internal readonly record struct VisibilityWindow(double X, double Bottom, double Top, int TopMappingIndex);

/// <summary>Everything the window search needs for one pair of hexes.</summary>
internal sealed record OccluderMappingSet(
    List<OccluderMapping> All,
    List<IndexedOccluder> Below,
    List<IndexedOccluder> Above,
    List<InternalOccluder> Internal);

/// <summary>
/// The full-hex line-of-sight search of Frosthaven (and Jaws of the Lion): every occluder blocks a region of the unit square; the hexes
/// see each other when some region stays open. Ported from the second half of gloom's <c>utils.py</c> (the drawing code for the best
/// sight line is not needed to decide visibility and is left out).
/// </summary>
internal static class VisibilityWindows
{
    private const double Epsilon = Geometry.Epsilon;

    private static double Lerp(double a, double b, double factor) => a + (b - a) * factor;

    private static (double Value, double Slope) ValueAt(OccluderMapping occluder, double at) =>
        (Lerp(occluder.AtZero, occluder.AtOne, at), occluder.Slope);

    private static bool Less((double Value, double Slope) a, (double Value, double Slope) b) =>
        Math.Abs(a.Value - b.Value) < Epsilon ? a.Slope < b.Slope : a.Value < b.Value;

    private static bool Greater((double Value, double Slope) a, (double Value, double Slope) b) =>
        Math.Abs(a.Value - b.Value) < Epsilon ? a.Slope > b.Slope : a.Value > b.Value;

    /// <summary>The x positions worth testing: the left edge and every crossing of two occluder lines inside the square.</summary>
    public static IEnumerable<double> Intersections(IReadOnlyList<OccluderMapping> mappings)
    {
        yield return 0.0;
        for (var index = 0; index < mappings.Count; index++)
        {
            var a = mappings[index];
            for (var other = 0; other < index; other++)
            {
                var b = mappings[other];
                var divisor = a.Slope - b.Slope;
                if (divisor == 0.0)
                    continue;
                var t = (b.AtZero - a.AtZero) / divisor;
                if (Epsilon < t && t < 1.0 - Epsilon)
                    yield return t;
            }
        }
    }

    /// <summary>The open vertical stretches of the square at <paramref name="x"/>. At least one means the hexes see each other.</summary>
    public static List<VisibilityWindow> At(double x, OccluderMappingSet set)
    {
        double bottom = 0.0, top = 1.0, bottomSlope = 0.0, topSlope = 0.0;
        var topIndex = 1;

        foreach (var below in set.Below)
        {
            var (value, slope) = ValueAt(below.Mapping, x);
            if (Greater((value, slope), (bottom, bottomSlope)))
            {
                bottom = value;
                bottomSlope = slope;
            }
        }

        foreach (var above in set.Above)
        {
            var (value, slope) = ValueAt(above.Mapping, x);
            if (Less((value, slope), (top, topSlope)))
            {
                top = value;
                topSlope = slope;
                topIndex = above.Index;
            }
        }

        if (Greater((bottom, bottomSlope + Epsilon), (top, topSlope)))
            return [];

        if (set.Internal.Count == 0)
            return [new VisibilityWindow(x, bottom, top, topIndex)];

        var internals = InternalValues(x, (bottom, bottomSlope), (top, topSlope), set.Internal);
        return WindowsAround(x, internals, bottom, bottomSlope, top, topSlope, topIndex);
    }

    private readonly record struct InternalValue(double LowValue, double LowSlope, int LowIndex, double HighValue, double HighSlope, int HighIndex);

    private static List<InternalValue> InternalValues(
        double x,
        (double Value, double Slope) bottom,
        (double Value, double Slope) top,
        List<InternalOccluder> occluders)
    {
        var values = new List<InternalValue>();
        foreach (var occluder in occluders)
        {
            var (valueA, slopeA) = ValueAt(occluder.First, x);
            var (valueB, slopeB) = ValueAt(occluder.Second, x);
            var indexA = occluder.FirstIndex;
            var indexB = occluder.SecondIndex;
            if (Greater((valueA, slopeA), (valueB, slopeB)))
            {
                (valueA, slopeA, indexA, valueB, slopeB, indexB) = (valueB, slopeB, indexB, valueA, slopeA, indexA);
            }

            if (Greater((valueA, slopeA), top))
                continue;
            if (Less((valueB, slopeB), bottom))
                continue;

            values.Add(new InternalValue(valueA, slopeA, indexA, valueB, slopeB, indexB));
        }

        // A stable insertion sort: gloom's comparator never returns "equal", which in Python's sort keeps ties in their original order.
        for (var i = 1; i < values.Count; i++)
        {
            var item = values[i];
            var j = i - 1;
            while (j >= 0 && Less((item.LowValue, item.LowSlope), (values[j].LowValue, values[j].LowSlope)))
            {
                values[j + 1] = values[j];
                j--;
            }
            values[j + 1] = item;
        }
        return values;
    }

    private static List<VisibilityWindow> WindowsAround(
        double x,
        List<InternalValue> internals,
        double bottom,
        double bottomSlope,
        double top,
        double topSlope,
        int topIndex)
    {
        var windows = new List<VisibilityWindow>();
        foreach (var value in internals)
        {
            if (Greater((value.LowValue, value.LowSlope - Epsilon), (bottom, bottomSlope)))
            {
                windows.Add(new VisibilityWindow(x, bottom, value.LowValue, value.LowIndex));
                if (Greater((value.HighValue, value.HighSlope + Epsilon), (top, topSlope)))
                    return windows;
                bottom = value.HighValue;
                bottomSlope = value.HighSlope;
                continue;
            }

            if (Greater((value.HighValue, value.HighSlope + Epsilon), (top, topSlope)))
                return windows;

            if (Greater((value.HighValue, value.HighSlope), (bottom, bottomSlope)))
            {
                bottom = value.HighValue;
                bottomSlope = value.HighSlope;
            }
        }

        // The loop ran to the end without a break (Python's for/else): the stretch above the last band is open too.
        windows.Add(new VisibilityWindow(x, bottom, top, topIndex));
        return windows;
    }
}
