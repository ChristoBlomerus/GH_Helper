using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;

namespace GhCoach.Engine.Tests.Advisor.Team;

/// <summary>
/// How a turn is scored for the team (docs/phase-4-play-plan.md §4p, part A): each turn weighed is played out with the allies after it, the
/// character's own part (its damage and its self-heal) is taken off what the round came to, and what is left is what the turn did for the
/// others. The numbers here stand in for what the playouts give.
/// </summary>
public sealed class TeamScoringTests
{
    private static readonly MomentKey Key = new(3, "AxeID", ReviewKind.Turn);

    /// <summary>A turn weighed: its own part and what the round came to with it.</summary>
    private static TeamCandidate Turn(string title, double own, double value, bool played = false) => new(title, own, value, played);

    [Fact]
    public void A_candidate_is_what_the_round_came_to_less_its_own_part()
    {
        Assert.Equal(7, Turn("kill", own: 3, value: 10).Team);
    }

    [Fact]
    public void The_turn_that_is_best_for_the_team_scores_all_of_it()
    {
        var judgement = TeamScoring.Judge(Key, [Turn("kill", 6, 10), Turn("shield", 0, 9, played: true), Turn("move", 0, 4)])!;

        Assert.Equal("shield", judgement.Played);
        Assert.Equal("shield", judgement.BestForTeam);
        Assert.Equal(judgement.Possible, judgement.Gain);
        Assert.Equal(0, judgement.Cost);
        Assert.False(judgement.Selfish);
    }

    [Fact]
    public void The_worst_turn_scores_nothing_and_the_gap_to_the_best_is_what_it_cost()
    {
        // Team: kill 4 (10 - 6), shield 9, move 4: the best for the team is the shield, the worst a tie of the other two.
        var judgement = TeamScoring.Judge(Key, [Turn("kill", 6, 10, played: true), Turn("shield", 0, 9), Turn("move", 0, 4)])!;

        Assert.Equal("shield", judgement.BestForTeam);
        Assert.Equal(0, judgement.Gain);
        Assert.Equal(5, judgement.Possible);
        Assert.Equal(5, judgement.Cost);
    }

    [Fact]
    public void A_turn_between_the_worst_and_the_best_scores_the_part_of_the_range_it_reached()
    {
        var judgement = TeamScoring.Judge(Key, [Turn("shield", 0, 10), Turn("heal", 0, 8, played: true), Turn("move", 0, 4)])!;

        Assert.Equal(4, judgement.Gain);
        Assert.Equal(6, judgement.Possible);
        Assert.Equal(2, judgement.Cost);
    }

    [Fact]
    public void A_turn_within_the_tie_of_the_best_counts_as_the_best()
    {
        var judgement = TeamScoring.Judge(Key, [Turn("shield", 0, 10), Turn("heal", 0, 9.97, played: true), Turn("move", 0, 4)])!;

        Assert.Equal(judgement.Possible, judgement.Gain);
        Assert.Equal(0, judgement.Cost);
    }

    [Fact]
    public void A_turn_with_no_difference_for_the_team_is_not_judged()
    {
        Assert.Null(TeamScoring.Judge(Key, [Turn("a", 3, 8, played: true), Turn("b", 1, 6), Turn("c", 0.04, 5.04)]));
    }

    [Fact]
    public void Fewer_than_two_turns_weighed_are_not_judged()
    {
        Assert.Null(TeamScoring.Judge(Key, [Turn("only", 3, 8, played: true)]));
    }

    [Fact]
    public void A_turn_that_took_more_for_itself_and_gave_the_team_less_is_selfish()
    {
        // The kill the ally was lined up for: 6 for the character, and the round comes to 10 either way.
        var judgement = TeamScoring.Judge(Key, [Turn("take the kill", 6, 10, played: true), Turn("leave it", 0, 10), Turn("move", 0, 3)])!;

        Assert.True(judgement.Selfish);
        Assert.Equal("leave it", judgement.BestForTeam);
        Assert.Equal(6, judgement.OwnGain);
        Assert.Equal(6, judgement.Cost);
    }

    [Fact]
    public void More_for_itself_without_costing_the_team_is_not_selfish()
    {
        // Own 6 against 0, but the team is no worse off than with the other turn: within the tie.
        var judgement = TeamScoring.Judge(Key, [Turn("kill", 6, 16, played: true), Turn("leave it", 0, 10.02), Turn("move", 0, 3)])!;

        Assert.False(judgement.Selfish);
    }

    [Fact]
    public void A_cost_to_the_team_that_is_only_a_little_is_not_selfish_however_much_it_gained()
    {
        // Journal 2026-11-20-journal-map, round 15: 0.2 for itself and 0.1 to the team were called selfish when the tie was all there was.
        var small = TeamScoring.Judge(Key, [Turn("took it", 6, 16.5, played: true), Turn("left it", 0, 10.6), Turn("move", 0, 3)])!;
        var real = TeamScoring.Judge(Key, [Turn("took it", 6, 16.5, played: true), Turn("left it", 0, 12), Turn("move", 0, 3)])!;

        Assert.False(small.Selfish);
        Assert.Equal(0.1, small.Cost, precision: 9);
        Assert.True(real.Selfish);
        Assert.Equal(1.5, real.Cost, precision: 9);
    }

    [Fact]
    public void A_cost_to_the_team_without_gaining_for_itself_is_a_poor_turn_not_a_selfish_one()
    {
        var judgement = TeamScoring.Judge(Key, [Turn("wasted", 0, 2, played: true), Turn("shield", 0, 9), Turn("move", 0, 1)])!;

        Assert.False(judgement.Selfish);
        Assert.Equal(7, judgement.Cost);
    }

    [Fact]
    public void The_aim_is_marked_when_it_was_not_matched()
    {
        var found = TeamScoring.Judge(Key, [Turn("a", 0, 9, played: true), Turn("b", 0, 5)], aimMatched: false)!;

        Assert.False(found.AimMatched);
        Assert.True(TeamScoring.Judge(Key, [Turn("a", 0, 9, played: true), Turn("b", 0, 5)])!.AimMatched);
    }

    [Fact]
    public void A_share_is_the_sum_of_the_gains_over_the_sum_of_the_ranges_not_the_average_of_the_percentages()
    {
        // 100% of a range of 1 and 0% of a range of 9: the average of the two would be 50%, the share is 1 in 10.
        var small = TeamScoring.Judge(Key, [Turn("a", 0, 5, played: true), Turn("b", 0, 4)])!;
        var large = TeamScoring.Judge(Key, [Turn("a", 0, 1, played: true), Turn("b", 0, 10)])!;

        Assert.Equal(0.1, TeamScoring.Share([small, large])!.Value, precision: 9);
    }

    [Fact]
    public void A_share_of_nothing_judged_is_not_a_figure()
    {
        Assert.Null(TeamScoring.Share([]));
    }

    [Fact]
    public void A_share_is_never_above_all_of_it()
    {
        var best = TeamScoring.Judge(Key, [Turn("a", 0, 9, played: true), Turn("b", 0, 5)])!;

        Assert.Equal(1, TeamScoring.Share([best]));
    }
}
