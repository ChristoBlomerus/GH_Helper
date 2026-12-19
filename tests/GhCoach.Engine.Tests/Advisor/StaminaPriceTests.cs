using GhCoach.Engine.Advisor;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What a card sent to the lost pile costs a character (docs/phase-3-plan.md §3i, item 16 and decision 12).</summary>
public sealed class StaminaPriceTests
{
    private const double RoundValue = 2.0;

    [Fact]
    public void A_lost_card_costs_nothing_when_the_cards_last_for_more_rounds_than_the_scenario_needs()
    {
        // 8 in hand and 2 discarded last for many rounds, and one lost card shortens that by a few; the scenario needs 3.
        var price = new StaminaPrice(Hand: 8, Discard: 2, RoundValue, RoundsNeeded: 3);

        Assert.Equal(0, price.Of(1));
    }

    [Fact]
    public void A_lost_card_costs_each_round_it_takes_that_the_scenario_would_have_used()
    {
        // 1 in hand and 2 discarded last 2 rounds (rest, then the turn it pays for). Lost from the discard pile, they last none.
        var price = new StaminaPrice(Hand: 1, Discard: 2, RoundValue, RoundsNeeded: 5);

        Assert.Equal(2 * RoundValue, price.Of(1), 9);
    }

    [Fact]
    public void Only_the_rounds_the_scenario_would_have_used_count_when_the_need_is_less_than_the_cards_last_for()
    {
        // The same cards, and a scenario that needs one more round: the second round the card takes is not missed.
        var price = new StaminaPrice(Hand: 1, Discard: 2, RoundValue, RoundsNeeded: 1);

        Assert.Equal(RoundValue, price.Of(1), 9);
    }

    [Fact]
    public void A_shortfall_the_character_already_has_is_not_charged_to_the_card()
    {
        // 1 in hand and 3 discarded last 4 rounds, and 2 after one lost card; the scenario needs 10, so it is short by 6 either way.
        var price = new StaminaPrice(Hand: 1, Discard: 3, RoundValue, RoundsNeeded: 10);

        Assert.Equal(2 * RoundValue, price.Of(1), 9);
    }

    [Fact]
    public void Cards_lost_one_after_another_cost_the_rounds_each_takes_away()
    {
        // 1 in hand and 3 discarded last 4 rounds; two lost cards leave 1 and 1, which last none.
        var price = new StaminaPrice(Hand: 1, Discard: 3, RoundValue, RoundsNeeded: 5);

        Assert.Equal(4 * RoundValue, price.Of(2), 9);
    }

    [Fact]
    public void A_lost_card_comes_from_the_hand_when_the_discard_pile_has_none_left_to_lose()
    {
        // 3 in hand and none discarded last 3 rounds (turn, rest, turn); lost from the hand they leave 2, which last 1.
        var price = new StaminaPrice(Hand: 3, Discard: 0, RoundValue, RoundsNeeded: 5);

        Assert.Equal(2 * RoundValue, price.Of(1), 9);
    }

    [Fact]
    public void The_rounds_left_never_go_below_none()
    {
        var price = new StaminaPrice(Hand: 1, Discard: 0, RoundValue, RoundsNeeded: 5);

        Assert.Equal(0, price.Of(3));
    }

    [Fact]
    public void Nothing_lost_or_no_value_for_a_round_costs_nothing()
    {
        Assert.Equal(0, new StaminaPrice(3, 0, RoundValue, 5).Of(0));
        Assert.Equal(0, new StaminaPrice(3, 0, 0, 5).Of(1));
        Assert.Equal(0, StaminaPrice.Free.Of(2));
    }

    [Fact]
    public void The_price_of_one_card_is_the_price_of_a_loss_of_one()
    {
        var price = new StaminaPrice(Hand: 1, Discard: 2, RoundValue, RoundsNeeded: 5);

        Assert.Equal(price.Of(1), price.OfOne);
    }
}
