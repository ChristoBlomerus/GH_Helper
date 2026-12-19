using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.LiveAdvisorTests;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The second answer to "what should I do next?" (docs/phase-3-party-plan.md §3v): when there is one, and what it holds.</summary>
public sealed class PartyFollowUpTests
{
    private const string Choosing = "SelectAbilityCardsOrLongRest";

    private static LiveAnswer Ask(params string[] lines) =>
        LiveAdvisor.Ask(JournalReader.Read([Corridor, .. lines]).Events, AllCards, TimeSpan.FromSeconds(5), NoReply);

    [Fact]
    public void At_a_card_choice_with_every_hand_listed_a_plan_follows_for_each_character_in_the_order_they_act()
    {
        var answer = Ask(Live(Choosing, Listed("KnightID", 0, hand: "[11,12,13]"), Listed("BowID", 2, hand: "[21,22]")));

        var plan = answer.FollowUp?.Run(cancel: TestContext.Current.CancellationToken);

        Assert.NotNull(plan);
        Assert.Equal(AdviceMode.Selection, plan.Mode);
        // The bow's cards lead at 20 or 60, the knight's at 30 or later.
        Assert.Equal(["BowID", "KnightID"], plan.Characters.Select(seat => seat.ClassId).Order());
        Assert.All(plan.Characters, seat => Assert.NotEmpty(seat.Play.Steps));
        Assert.True(plan.Value >= plan.OwnValue, $"{plan.Value} against {plan.OwnValue}");
        Assert.NotEmpty(plan.Summary);
    }

    [Fact]
    public void A_plan_writes_a_characters_steps_as_their_own_advice_does_for_the_same_cards()
    {
        // The bow leads first and kills the ooze, so in the round played forward the knight has nothing left to hit.
        var answer = Ask(Live(Choosing, Listed("KnightID", 0, hand: "[11,12,13]"), Listed("BowID", 2, hand: "[21,22]")));

        var plan = answer.FollowUp?.Run(cancel: TestContext.Current.CancellationToken);

        Assert.NotNull(plan);
        Assert.All(plan.Characters, seat =>
        {
            var own = answer.Characters.Single(character => character.ClassId == seat.ClassId).Plays.Single(play => play.Title == seat.Play.Title);
            Assert.Equal(own.Steps, seat.Play.Steps);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void There_is_no_plan_for_one_character_or_when_another_players_cards_are_hidden(bool hidden)
    {
        var knight = Listed("KnightID", 0, hand: "[11,12,13]");
        var answer = Ask(hidden ? Live(Choosing, knight, Counted("BowID", 2)) : Live(Choosing, knight));

        Assert.Null(answer.FollowUp);
    }

    [Fact]
    public void An_ally_whose_cards_are_listed_but_who_has_not_chosen_gets_a_seat_marked_ally_with_cards_to_suggest()
    {
        var answer = Ask(Live(Choosing, Listed("KnightID", 0, hand: "[11,12,13]"), AnAlly(Listed("BowID", 2, hand: "[21,22]"))));

        // F10 advises yours only; the plan has a seat for the ally too.
        Assert.Equal(["KnightID"], answer.Characters.Select(character => character.ClassId));
        var plan = answer.FollowUp?.Run(cancel: TestContext.Current.CancellationToken);

        Assert.NotNull(plan);
        var bow = plan.Characters.Single(seat => seat.ClassId == "BowID");
        var knight = plan.Characters.Single(seat => seat.ClassId == "KnightID");
        Assert.Equal((true, false), (bow.Ally, bow.Fixed));
        Assert.Equal((false, false), (knight.Ally, knight.Fixed));
        Assert.Equal([21, 22], bow.Cards.Order());
    }

    [Fact]
    public void An_ally_that_has_chosen_keeps_its_cards_and_the_card_it_chose_first_leads()
    {
        // The snipe (60) was chosen first, though the volley (20) would act sooner: the choice stands.
        var answer = Ask(Live(Choosing, Listed("KnightID", 0, hand: "[11,12,13]"), AnAlly(Listed("BowID", 2, round: "[22,21]"))));

        var plan = answer.FollowUp?.Run(cancel: TestContext.Current.CancellationToken);

        Assert.NotNull(plan);
        var bow = plan.Characters.Single(seat => seat.ClassId == "BowID");
        Assert.Equal((true, true, false), (bow.Ally, bow.Fixed, bow.Changed));
        Assert.Equal([21, 22], bow.Cards.Order());
        Assert.NotNull(bow.Play.Lead);
        Assert.Equal(22, bow.Play.Lead.CardId);
        Assert.False(plan.Characters.Single(seat => seat.ClassId == "KnightID").Ally);
    }

    [Fact]
    public void An_ally_with_no_cards_to_choose_from_leaves_the_plan_with_one_character_and_so_none()
    {
        var answer = Ask(Live(Choosing, Listed("KnightID", 0, hand: "[11,12,13]"), AnAlly(Listed("BowID", 2))));

        Assert.NotNull(answer.FollowUp);
        Assert.Null(answer.FollowUp.Run(cancel: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void On_your_turn_with_an_ally_still_to_act_your_turns_are_weighed_with_theirs()
    {
        // The knight leads at 30 and the bow at 60, so the bow is still to act.
        var answer = Ask(
            AbilityStart("KnightID", "g-knight"),
            Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Listed("BowID", 2, round: "[22,21]")));

        var plan = answer.FollowUp?.Run(cancel: TestContext.Current.CancellationToken);

        Assert.NotNull(plan);
        Assert.Equal(AdviceMode.Turn, plan.Mode);
        var seat = Assert.Single(plan.Characters);
        Assert.Equal("KnightID", seat.ClassId);
        Assert.NotEmpty(seat.Play.Steps);
        Assert.Contains("allies", plan.Summary);
    }

    [Fact]
    public void With_no_ally_left_to_act_there_is_no_second_answer()
    {
        var answer = Ask(
            AbilityStart("KnightID", "g-knight"),
            Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Listed("BowID", 2, hand: "[13]")));

        Assert.Null(answer.FollowUp);
    }
}
