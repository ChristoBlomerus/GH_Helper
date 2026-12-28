using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Metrics;

/// <summary>
/// Pace with a card that brings lost cards back (docs/phase-4-play-plan.md §4m M4). The search has to agree with <see cref="StaminaMath.TurnsLeft"/>
/// whenever the card brings nothing back, and has to find the gain when it does.
/// </summary>
public sealed class StaminaRecoveryTests
{
    /// <summary>The Spellweaver's Reviving Ether: its top takes every lost card back and is lost for good, its bottom (a move) is discarded.</summary>
    private static readonly CardRecovery RevivingEther = new(RecoveryCards.AllLost, CardPile.PermanentlyLost, CardPile.Discard);

    /// <summary>A recovery of two that sends its card to the discard pile (the Tinkerer's Chimeric Formula top).</summary>
    private static readonly CardRecovery TwoToDiscard = new(2, CardPile.Discard, CardPile.Discard);

    private static readonly CardRecovery Nothing = new(0, CardPile.Discard, CardPile.Discard);

    [Fact]
    public void A_card_that_brings_nothing_back_changes_no_count_in_hand_or_discard()
    {
        // The property that keeps the search honest: for every hand and discard from 0 to 12, with any number lost.
        for (var hand = 0; hand <= 12; hand++)
        {
            for (var discard = 0; discard <= 12; discard++)
            {
                foreach (var lost in new[] { 0, 2, 5 })
                {
                    foreach (var resting in new[] { false, true })
                    {
                        var plain = StaminaMath.TurnsLeft(hand, discard, resting);
                        if (hand >= 1)
                            Assert.Equal(plain, StaminaRecovery.TurnsWithRecovery(hand, discard, lost, RecoveryCardAt.InHand, Nothing, resting));
                        if (discard >= 1)
                        {
                            Assert.Equal(plain, StaminaRecovery.TurnsWithRecovery(hand, discard, lost, RecoveryCardAt.InDiscard, Nothing, resting));
                            Assert.Equal(plain, StaminaRecovery.TurnsWithRecovery(hand, discard, lost, RecoveryCardAt.ThisRound, Nothing, resting));
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void Playing_a_recovery_card_is_never_worse_than_playing_it_as_an_ordinary_card()
    {
        for (var hand = 0; hand <= 10; hand++)
        {
            for (var discard = 0; discard <= 10; discard++)
            {
                for (var lost = 0; lost <= 6; lost++)
                {
                    var plain = StaminaMath.TurnsLeft(hand, discard);
                    if (hand >= 1)
                        Assert.True(StaminaRecovery.TurnsWithRecovery(hand, discard, lost, RecoveryCardAt.InHand, RevivingEther) >= plain, $"hand {hand}, discard {discard}, lost {lost}");
                    if (discard >= 1)
                        Assert.True(StaminaRecovery.TurnsWithRecovery(hand, discard, lost, RecoveryCardAt.InDiscard, RevivingEther) >= plain, $"hand {hand}, discard {discard}, lost {lost}");
                }
            }
        }
    }

    [Fact]
    public void The_card_in_hand_with_lost_cards_to_bring_back_adds_turns()
    {
        // Two cards in hand, the card and one more; two lost. Play both (turn 1, the two come back), play them (turn 2), rest (one more lost),
        // play the two that are left (turn 3). Without the card: one turn.
        Assert.Equal(1, StaminaMath.TurnsLeft(2, 0));
        Assert.Equal(3, StaminaRecovery.TurnsWithRecovery(2, 0, 2, RecoveryCardAt.InHand, RevivingEther));
    }

    [Fact]
    public void Five_cards_with_four_lost_gain_a_third_of_the_scenario_back()
    {
        var plain = StaminaMath.TurnsLeft(5, 0);

        // The card and one more are turn 1; the four lost cards join the three left, then the usual count.
        Assert.Equal(6, plain);
        Assert.True(StaminaRecovery.TurnsWithRecovery(5, 0, 4, RecoveryCardAt.InHand, RevivingEther) >= 1 + StaminaMath.TurnsLeft(7, 1));
    }

    [Fact]
    public void The_card_in_the_discard_pile_comes_back_with_a_long_rest_and_then_recovers()
    {
        // Nothing in hand and three cards in the discard pile (the card and two more), two lost: the rest loses one more, the hand is the card and one
        // more, and the card brings all three lost cards back.
        var plain = StaminaMath.TurnsLeft(0, 3);
        var with = StaminaRecovery.TurnsWithRecovery(0, 3, 2, RecoveryCardAt.InDiscard, RevivingEther);

        Assert.Equal(1, plain);
        Assert.True(with > plain, $"{with} should be more than {plain}");
    }

    [Fact]
    public void A_recovery_that_returns_its_card_to_the_discard_pile_is_refused_because_it_would_last_for_ever()
    {
        Assert.Throws<ArgumentException>(() => StaminaRecovery.TurnsWithRecovery(4, 2, 2, RecoveryCardAt.ThisRound, TwoToDiscard));
    }

    [Fact]
    public void A_card_played_this_round_that_is_lost_for_good_takes_one_card_out_and_brings_the_lost_ones_back()
    {
        // Eight cards left (hand 4, discard 4 with the card in it), four lost: the card goes, the four lost cards come back to hand.
        var with = StaminaRecovery.TurnsWithRecovery(4, 4, 4, RecoveryCardAt.ThisRound, RevivingEther);

        Assert.True(with >= StaminaMath.TurnsLeft(8, 3), $"{with} should be at least {StaminaMath.TurnsLeft(8, 3)}");
    }

    [Fact]
    public void A_character_resting_now_loses_a_card_first_and_has_nothing_to_play_with_fewer_than_two()
    {
        Assert.Equal(0, StaminaRecovery.TurnsWithRecovery(0, 1, 3, RecoveryCardAt.InDiscard, RevivingEther, longResting: true));
        Assert.Equal(0, StaminaRecovery.TurnsWithRecovery(1, 0, 3, RecoveryCardAt.InHand, RevivingEther, longResting: true));
    }
}
