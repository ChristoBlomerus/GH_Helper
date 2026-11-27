using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Putting the halves a character played into the turns they were played in (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class RecordedTurnsTests
{
    private static RecordedHalf Half(int round, string actor, int card)
    {
        var board = new LiveBoard(round, "ActionSelection", []);
        return new RecordedHalf(round, card, null, [new RecordedAbility(actor, "Move", null)], board, board, null, false, [], [], 0);
    }

    [Fact]
    public void The_two_halves_one_character_plays_in_a_round_are_one_turn()
    {
        var turn = Assert.Single(RecordedTurns.Of([Half(2, "KnightID", 11), Half(2, "KnightID", 12)]));

        Assert.Equal((2, "KnightID"), (turn.Round, turn.Actor));
        Assert.Equal([11, 12], turn.Halves.Select(half => half.CardId));
        Assert.Equal(11, turn.Start.CardId);
    }

    [Fact]
    public void Characters_take_turns_in_the_order_they_played()
    {
        var turns = RecordedTurns.Of([Half(2, "KnightID", 11), Half(2, "KnightID", 12), Half(2, "MageID", 21), Half(2, "MageID", 22)]);

        Assert.Equal(["KnightID", "MageID"], turns.Select(turn => turn.Actor));
    }

    [Fact]
    public void The_same_character_in_the_next_round_is_a_new_turn()
    {
        var turns = RecordedTurns.Of([Half(2, "KnightID", 11), Half(3, "KnightID", 13)]);

        Assert.Equal([2, 3], turns.Select(turn => turn.Round));
    }

    [Fact]
    public void A_turn_with_only_one_half_found_is_still_a_turn()
    {
        // A half the extractor could not read (a stretch with no ability) leaves one behind; the advisor says what it has.
        var turn = Assert.Single(RecordedTurns.Of([Half(2, "KnightID", 11)]));

        Assert.Single(turn.Halves);
    }

    [Fact]
    public void No_halves_is_no_turns()
    {
        Assert.Empty(RecordedTurns.Of([]));
    }
}
