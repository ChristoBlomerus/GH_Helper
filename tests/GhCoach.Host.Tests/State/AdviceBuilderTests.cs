using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Host.Protocol;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The advisor's answer as the overlay receives it (docs/phase-3-plan.md, P3-M6): named, rounded, and nothing added or dropped.</summary>
public sealed class AdviceBuilderTests
{
    private static LivePlay Play(string title, double damage, double kills, double taken, int stamina, double score) =>
        new(title, ["Strike top: Attack 3 on the ooze", "Step bottom: Move 2"], damage, kills, 0.123, taken, stamina, score, "Trades the most health: 3 damage, 1 kill, 0 still to take.") { NextRound = 1.23456 };

    private static string Name(string classId) => classId == "KnightID" ? "Knight" : classId;

    [Fact]
    public void Everything_in_the_answer_reaches_the_message_named_and_rounded_to_one_decimal()
    {
        var answer = new LiveAnswer(
            3,
            "ActionSelection",
            [
                new LiveCharacter("KnightID", AdviceMode.Turn, [Play("Strike top, then Step bottom", 3.14159, 0.99999, 1.005, 2, 2.13579)], null, 12, 12, true, ["Poison"]),
                LiveCharacter.Without("BowID", AdviceMode.Selection, "BowID's hand is not listed."),
            ],
            "The game has not said who is acting.",
            true,
            1234);

        var body = AdviceBuilder.Build(answer, Name);

        Assert.Equal((3, "ActionSelection", true, "The game has not said who is acting.", 1234L), (body.Round, body.Phase, body.Provisional, body.Note, body.Millis));
        var knight = body.Characters[0];
        Assert.Equal(("KnightID", "Knight", "turn", null, 12, 12, true), (knight.ClassId, knight.Name, knight.Mode, knight.Unavailable, knight.Weighed, knight.Possible, knight.Complete));
        Assert.Equal(["Poison"], knight.NotPriced);
        var play = Assert.Single(knight.Plays);
        Assert.Equal("Strike top, then Step bottom", play.Title);
        Assert.Equal(["Strike top: Attack 3 on the ooze", "Step bottom: Move 2"], play.Steps);
        Assert.Equal((3.1, 1.0, 0.1, 1.0, 1.2, 2, 2.1), (play.Damage, play.Kills, play.Healing, play.DamageTaken, play.NextRound, play.StaminaTurns, play.Score));
        Assert.Equal("Trades the most health: 3 damage, 1 kill, 0 still to take.", play.Why);
    }

    [Fact]
    public void A_plays_halves_lead_and_rest_reach_the_message_for_the_overlay_to_draw()
    {
        var play = Play("Strike top, then Step bottom", 3, 1, 1, 0, 2) with
        {
            Cards = [new PlayCard(11, "top", 1, false, false, null), new PlayCard(12, "bottom", 2, true, true, "Ring of Haste")],
            Lead = new PlayLead(12, 30),
            Rest = "short",
        };
        var answer = new LiveAnswer(3, "ActionSelection", [new LiveCharacter("KnightID", AdviceMode.Turn, [play], null, 1, 1, true, [])], null, false, 1);

        var sent = AdviceBuilder.Build(answer, Name).Characters[0].Plays[0];

        Assert.Equal(
            [new AdviceCard(11, "top", 1, false, false, null), new AdviceCard(12, "bottom", 2, true, true, "Ring of Haste")],
            sent.Cards);
        Assert.Equal(new AdviceLead(12, 30), sent.Lead);
        Assert.Equal("short", sent.Rest);
    }

    [Fact]
    public void A_play_with_no_halves_sends_an_empty_list_and_no_lead_or_rest()
    {
        var answer = new LiveAnswer(3, "ActionSelection", [new LiveCharacter("KnightID", AdviceMode.Turn, [Play("Strike", 1, 0, 0, 0, 0)], null, 1, 1, true, [])], null, false, 1);

        var sent = AdviceBuilder.Build(answer, Name).Characters[0].Plays[0];

        Assert.Empty(sent.Cards!);
        Assert.Null(sent.Lead);
        Assert.Null(sent.Rest);
    }

    [Fact]
    public void A_plan_seat_sends_its_cards_lead_and_rest_too()
    {
        var seat = new LivePlanSeat("KnightID", Play("Strike", 1, 0, 0, 0, 0) with { Cards = [new PlayCard(11, "top", 1, false, false, null)], Lead = new PlayLead(11, 20) }, true);
        var plan = new LivePlan(AdviceMode.Selection, [seat], 5, 4, "A summary.", false, 100);

        var sent = Assert.Single(AdviceBuilder.Build(plan, Name).Characters);

        Assert.Equal([new AdviceCard(11, "top", 1, false, false, null)], sent.Cards);
        Assert.Equal(new AdviceLead(11, 20), sent.Lead);
        Assert.Null(sent.Rest);
        Assert.Equal((false, false), (sent.Ally, sent.Fixed));
    }

    [Fact]
    public void An_allys_plan_seat_says_so_and_whether_its_cards_were_chosen_already()
    {
        var play = Play("Strike", 1, 0, 0, 0, 0);
        var plan = new LivePlan(
            AdviceMode.Selection,
            [new LivePlanSeat("KnightID", play, false) { Ally = true, Fixed = true }, new LivePlanSeat("BowID", play, true) { Ally = true }],
            5,
            4,
            "A summary.",
            false,
            100);

        var sent = AdviceBuilder.Build(plan, Name).Characters;

        Assert.Equal([(true, true), (true, false)], sent.Select(seat => (seat.Ally, seat.Fixed)));
    }

    /// <summary>The tile rounds what it is sent: sent as 1.75, a raw 1.7468 would read 1.8 there and 1.7 in the sentence (docs/phase-3-plan.md §3i).</summary>
    [Fact]
    public void A_figure_is_rounded_once_so_that_the_tile_shows_what_the_sentence_says()
    {
        var answer = new LiveAnswer(3, "ActionSelection", [new LiveCharacter("KnightID", AdviceMode.Turn, [Play("Strike", 1.7468, 0, 1.7468, 0, 0)], null, 1, 1, true, [])], null, false, 1);

        var play = AdviceBuilder.Build(answer, Name).Characters[0].Plays[0];

        Assert.Equal((1.7, 1.7), (play.Damage, play.DamageTaken));
    }

    [Fact]
    public void A_character_with_no_plays_keeps_its_reason_and_its_mode()
    {
        var answer = new LiveAnswer(1, "SelectAbilityCardsOrLongRest", [LiveCharacter.Without("BowID", AdviceMode.Selection, "BowID's hand is not listed.")], null, false, 5);

        var bow = Assert.Single(AdviceBuilder.Build(answer, Name).Characters);

        Assert.Equal(("BowID", "BowID", "selection", "BowID's hand is not listed."), (bow.ClassId, bow.Name, bow.Mode, bow.Unavailable));
        Assert.Empty(bow.Plays);
    }

    [Fact]
    public void An_answer_with_no_characters_still_carries_its_note()
    {
        var answer = new LiveAnswer(2, "ActionSelection", ImmutableArray<LiveCharacter>.Empty, "A OozeID is acting. Your turn comes when it has acted.", false, 1);

        var body = AdviceBuilder.Build(answer, Name);

        Assert.Empty(body.Characters);
        Assert.Equal("A OozeID is acting. Your turn comes when it has acted.", body.Note);
    }
}
