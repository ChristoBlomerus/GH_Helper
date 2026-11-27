using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

public sealed class CardValuesTests
{
    private static AbilityCard Charge => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge));

    private static AbilityCard Bulwark => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardBulwark));

    private static DeckGroup Card(int add, int count = 1) =>
        new(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, add), Rolling: false), count);

    /// <summary>A deck of one +2 and one +0: an attack of 2 averages 3.</summary>
    private static readonly ImmutableArray<DeckGroup> TwoCardDeck = [Card(2), Card(0)];

    [Fact]
    public void An_attack_is_worth_its_expected_damage_from_the_cards_left_in_the_deck()
    {
        var value = CardValues.Of(Charge, TwoCardDeck, hand: 8, discard: 0);

        Assert.Equal(3.0, value.Top.Damage, 9);
        Assert.Equal((0.0, 0.0, 0.0, 0), (value.Top.Heal, value.Top.Shield, value.Top.Retaliate, value.Top.Move));
    }

    [Fact]
    public void Without_a_known_deck_an_attack_is_worth_its_printed_number()
    {
        var value = CardValues.Of(Charge, [], hand: 8, discard: 0);

        Assert.Equal(2.0, value.Top.Damage);
    }

    [Fact]
    public void A_merged_move_and_attack_counts_both_parts()
    {
        var bottom = CardValues.Of(Charge, TwoCardDeck, hand: 8, discard: 0).Bottom;

        Assert.Equal(3, bottom.Move);
        Assert.Equal(2.0, bottom.Damage, 9); // an attack of 1 averages 2 with that deck
    }

    [Fact]
    public void Healing_and_retaliate_are_priced_at_their_printed_numbers()
    {
        var value = CardValues.Of(Bulwark, TwoCardDeck, hand: 8, discard: 0);

        Assert.Equal(1.0, value.Top.Retaliate);
        Assert.Equal(3.0, value.Bottom.Heal);
        Assert.Equal(0.0, value.Bottom.Damage);
    }

    [Fact]
    public void What_it_cannot_price_is_listed_not_dropped()
    {
        var yaml = Samples.Lf(Samples.AbilityCardCharge).Replace(
            "            TAttack:\n                Attack:\n                    Amount: 2\n",
            "            TAttack:\n                Stun:\n                    Amount: 1\n", StringComparison.Ordinal);

        var top = CardValues.Of(AbilityCardParser.Parse(Samples.Root(yaml)), TwoCardDeck, hand: 8, discard: 0).Top;

        Assert.Equal(["Stun"], top.Unpriced);
        Assert.Equal(0.0, top.Damage);
    }

    [Fact]
    public void A_half_that_loses_the_card_costs_the_turns_one_lost_card_takes_away()
    {
        var charge = CardValues.Of(Charge, TwoCardDeck, hand: 8, discard: 0); // top goes to the discard, bottom is lost
        var bulwark = CardValues.Of(Bulwark, TwoCardDeck, hand: 8, discard: 0); // top is permanently lost, bottom is discarded

        Assert.Equal((0, 3), (charge.Top.LostTurns, charge.Bottom.LostTurns));
        Assert.Equal((3, 0), (bulwark.Top.LostTurns, bulwark.Bottom.LostTurns));
    }

    [Fact]
    public void The_value_names_its_card()
    {
        Assert.Equal(901, CardValues.Of(Charge, TwoCardDeck, hand: 8, discard: 0).CardId);
    }
}
