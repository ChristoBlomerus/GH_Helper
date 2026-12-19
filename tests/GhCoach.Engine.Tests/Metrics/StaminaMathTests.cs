using GhCoach.Engine.Metrics;

namespace GhCoach.Engine.Tests.Metrics;

/// <summary>The tables are the ones in docs/phase-1-plan.md §4.1 (G(n) from the Gloomhaven stamina maths: floor(n/2) × ceil(n/2)).</summary>
public sealed class StaminaMathTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(7, 12)]
    [InlineData(8, 16)]
    [InlineData(9, 20)]
    [InlineData(10, 25)]
    public void MaxTurns_is_the_most_card_playing_turns_a_hand_of_that_size_can_last(int cards, int turns) =>
        Assert.Equal(turns, StaminaMath.MaxTurns(cards));

    [Theory]
    [InlineData(8, 0, 16)]
    [InlineData(9, 0, 20)]
    [InlineData(10, 0, 25)]
    [InlineData(5, 3, 14)]
    [InlineData(3, 0, 2)]
    [InlineData(2, 0, 1)]
    [InlineData(1, 2, 1)]
    [InlineData(0, 3, 1)]
    [InlineData(0, 2, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 1, 0)]
    [InlineData(0, 0, 0)]
    public void TurnsLeft_counts_the_turns_the_hand_and_discard_can_still_pay_for(int hand, int discard, int turns) =>
        Assert.Equal(turns, StaminaMath.TurnsLeft(hand, discard));

    [Theory]
    [InlineData(8, 0, 12)] // resting first: the long rest costs a turn and a card, then G(h+d-1)
    [InlineData(5, 3, 12)]
    [InlineData(0, 3, 1)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 0, 0)]
    public void TurnsLeft_while_long_resting_leaves_out_the_hand_turns(int hand, int discard, int turns) =>
        Assert.Equal(turns, StaminaMath.TurnsLeft(hand, discard, longResting: true));

    [Theory]
    [InlineData(10, 0, 4)]
    [InlineData(8, 2, 4)]
    [InlineData(6, 3, 4)]
    [InlineData(4, 0, 1)]
    [InlineData(3, 0, 1)]
    [InlineData(2, 0, 0)]
    [InlineData(0, 0, 0)]
    public void LostCardCost_is_the_turns_one_card_sent_to_the_lost_pile_takes_away(int hand, int discard, int turns) =>
        Assert.Equal(turns, StaminaMath.LostCardCost(hand, discard));

    [Theory]
    [InlineData(0, 8, 2, 0)]
    [InlineData(1, 8, 2, 4)]
    [InlineData(2, 8, 2, 8)] // the second card leaves one fewer in the discard pile to be lost: floor(8/2) again
    [InlineData(3, 8, 2, 11)] // the third comes from the hand: floor(7/2)
    [InlineData(1, 0, 0, 0)]
    public void TurnsLostTo_adds_up_the_cards_lost_one_after_another_each_leaving_one_fewer(int lost, int hand, int discard, int turns) =>
        Assert.Equal(turns, StaminaMath.TurnsLostTo(lost, hand, discard));

    [Theory]
    [InlineData(8, 0, 22)] // 16 turns, and 6 long rests between them, each leading to another turn
    [InlineData(10, 0, 33)] // 25 turns and 8 rests
    [InlineData(3, 0, 3)] // turn, rest, turn
    [InlineData(2, 0, 1)] // one turn; the rest after it would leave one card, so it is not worth a round
    [InlineData(1, 2, 2)] // rest, then the turn it paid for
    [InlineData(0, 3, 2)]
    [InlineData(0, 2, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(0, 0, 0)]
    public void RoundsLeft_counts_the_rounds_up_to_the_last_turn_including_the_long_rests_between_turns(int hand, int discard, int rounds) =>
        Assert.Equal(rounds, StaminaMath.RoundsLeft(hand, discard));

    [Theory]
    [InlineData(8, 0, 18)] // the rest in progress is a round, then 7 cards pay for 12 turns and 5 rests
    [InlineData(0, 3, 2)]
    [InlineData(0, 2, 0)]
    [InlineData(1, 0, 0)]
    public void RoundsLeft_while_long_resting_counts_the_rest_in_progress(int hand, int discard, int rounds) =>
        Assert.Equal(rounds, StaminaMath.RoundsLeft(hand, discard, longResting: true));

    [Fact]
    public void The_plan_pays_for_exactly_the_turns_TurnsLeft_says_and_takes_a_round_for_each_rest()
    {
        for (var hand = 0; hand <= 14; hand++)
        {
            for (var discard = 0; discard <= 14; discard++)
            {
                foreach (var resting in new[] { false, true })
                {
                    var plan = StaminaMath.PlanFor(hand, discard, resting);

                    Assert.True(plan.Turns == StaminaMath.TurnsLeft(hand, discard, resting), $"hand {hand}, discard {discard}, resting {resting}: {plan.Turns} turns.");
                    Assert.Equal(plan.Turns + plan.Rests, plan.Rounds);
                    Assert.Equal(plan.Turns == 0, plan.Rounds == 0);
                    Assert.True(plan.Rests <= plan.Turns + (resting ? 1 : 0), $"hand {hand}, discard {discard}: {plan.Rests} rests for {plan.Turns} turns.");
                }
            }
        }
    }

    [Fact]
    public void Rejects_negative_card_counts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.RoundsLeft(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.PlanFor(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.MaxTurns(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.TurnsLeft(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.TurnsLeft(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => StaminaMath.LostCardCost(-1, 0));
    }
}
