using GhCoach.Engine.Advisor.SelfPlay;

namespace GhCoach.Engine.Tests.Advisor.SelfPlay;

/// <summary>The exit gate's test on the outcomes of self-play (docs/phase-3-party-plan.md §3x, decision 5).</summary>
public sealed class SelfPlayReportTests
{
    private static EpisodeRecord Episode(string room, SelfPlayKind player, int seed, bool won) =>
        new(room, player, seed, new EpisodeResult(won, 6, won ? 20 : 0, won ? 8 : 0, won ? 0 : 4, TimeSpan.FromSeconds(1)), null);

    [Theory]
    [InlineData(0, 0, 1.0)]
    [InlineData(5, 0, 0.03125)]
    [InlineData(4, 1, 0.1875)]
    [InlineData(0, 3, 1.0)]
    public void The_chance_of_as_many_pairs_going_one_way_by_luck_is_the_binomial_tail(int ahead, int behind, double expected) =>
        Assert.Equal(expected, SelfPlayReport.OneSided(ahead, behind), precision: 12);

    [Fact]
    public void Only_the_pairs_one_side_alone_won_are_counted()
    {
        var records = new[]
        {
            Episode("a", SelfPlayKind.Advisor, 1, true), Episode("a", SelfPlayKind.Greedy, 1, false),
            Episode("a", SelfPlayKind.Advisor, 2, true), Episode("a", SelfPlayKind.Greedy, 2, true),
            Episode("b", SelfPlayKind.Advisor, 1, false), Episode("b", SelfPlayKind.Greedy, 1, true),
            Episode("b", SelfPlayKind.Advisor, 2, true), Episode("b", SelfPlayKind.Greedy, 2, false),
            // An episode that broke leaves its pair out.
            Episode("b", SelfPlayKind.Advisor, 3, true), new EpisodeRecord("b", SelfPlayKind.Greedy, 3, null, "broke"),
        };

        var compared = SelfPlayReport.Compare(records, SelfPlayKind.Advisor, SelfPlayKind.Greedy);

        Assert.Equal(4, compared.Pairs);
        Assert.Equal((3, 2), (compared.Wins, compared.OtherWins));
        Assert.Equal((2, 1), (compared.OnlyWins, compared.OnlyOtherWins));
        Assert.Equal(0.5, compared.P, precision: 12);
        Assert.False(compared.Met);
    }

    [Fact]
    public void The_gate_is_met_with_more_wins_that_luck_would_not_give()
    {
        var records = Enumerable.Range(1, 6)
            .SelectMany(seed => new[] { Episode("a", SelfPlayKind.Advisor, seed, true), Episode("a", SelfPlayKind.Greedy, seed, false) });

        Assert.True(SelfPlayReport.Compare(records, SelfPlayKind.Advisor, SelfPlayKind.Greedy).Met);
    }
}
