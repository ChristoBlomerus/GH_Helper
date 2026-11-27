using System.Globalization;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>
/// How every figure is shown (docs/phase-3-plan.md §3i): rounded once, to one decimal and away from zero. The wire and the sentence both use
/// it, so what a tile shows is what its sentence says, and a difference between two figures is the difference between the two shown.
/// </summary>
public static class Shown
{
    private const int Digits = 1;

    /// <summary>The figure as shown; 0, never −0, when it rounds to nothing.</summary>
    public static double Of(double figure)
    {
        var rounded = Math.Round(figure, Digits, MidpointRounding.AwayFromZero);
        return rounded == 0 ? 0.0 : rounded;
    }

    /// <summary>A chance as a whole percentage, rounded away from zero.</summary>
    public static int Percent(double chance) => (int)Math.Round(chance * 100, MidpointRounding.AwayFromZero);

    /// <summary>The figure as shown in words: one decimal at most, no trailing zero, and the same in every culture.</summary>
    public static string Text(double figure) => Of(figure).ToString("0.#", CultureInfo.InvariantCulture);
}
