using GhCoach.Engine.Advisor.Live;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The one rounding every figure shown goes through (docs/phase-3-plan.md §3i, Step 1).</summary>
public sealed class ShownTests
{
    [Theory]
    [InlineData(1.7468, 1.7)]
    [InlineData(1.75, 1.8)]
    [InlineData(-1.75, -1.8)]
    [InlineData(2.0, 2.0)]
    [InlineData(0.04, 0.0)]
    public void A_figure_is_rounded_to_one_decimal_away_from_zero(double figure, double shown)
    {
        Assert.Equal(shown, Shown.Of(figure), 12);
    }

    [Fact]
    public void A_figure_that_rounds_to_nothing_has_no_minus_sign()
    {
        Assert.Equal("0", Shown.Text(-0.01));
        Assert.False(double.IsNegative(Shown.Of(-0.01)));
    }

    [Fact]
    public void A_figure_reads_with_one_decimal_at_most_and_no_trailing_zero()
    {
        Assert.Equal("3", Shown.Text(3.0));
        Assert.Equal("2.4", Shown.Text(2.4499));
    }
}
