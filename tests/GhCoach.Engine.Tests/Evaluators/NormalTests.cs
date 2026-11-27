using GhCoach.Engine.Evaluators;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>The normal distribution's CDF, which turns a margin into a chance (docs/phase-2-m5-plan.md §3.4). .NET has no erf, so it is an approximation.</summary>
public sealed class NormalTests
{
    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(1, 0.8413447)]
    [InlineData(-1, 0.1586553)]
    [InlineData(1.96, 0.9750021)]
    [InlineData(-1.96, 0.0249979)]
    [InlineData(3, 0.9986501)]
    public void Cdf_matches_the_known_values(double x, double expected)
    {
        Assert.Equal(expected, Normal.Cdf(x), 5);
    }

    [Fact]
    public void Cdf_never_decreases()
    {
        var previous = Normal.Cdf(-8);
        for (var x = -7.9; x <= 8; x += 0.1)
        {
            var value = Normal.Cdf(x);
            Assert.True(value >= previous, $"Φ({x}) = {value} fell below {previous}");
            previous = value;
        }
    }

    [Fact]
    public void Cdf_stays_between_zero_and_one_far_out()
    {
        Assert.InRange(Normal.Cdf(-40), 0, 1e-9);
        Assert.InRange(Normal.Cdf(40), 1 - 1e-9, 1);
    }
}
