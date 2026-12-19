using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The board a half leaves behind, taking its most likely outcome, for the half after it to be played on (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class HypotheticalBoardTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    private static PlayValue Value(int endHex, AttackHit[]? hits = null, Gain[]? heals = null) => new([.. hits ?? []], [.. heals ?? []], [], endHex, []);

    [Fact]
    public void The_acting_figure_stands_where_the_play_ended()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5, 5));

        var next = HypotheticalBoard.Next(state, Value(endHex: 2));

        Assert.Equal(2, next.ActorHex);
        Assert.Equal((2, 0), (next.Actor.X, next.Actor.Y));
    }

    [Fact]
    public void A_target_hit_loses_the_damage_it_was_expected_to_take_rounded()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 5));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.4, 0.0)]));

        Assert.Equal(3, next.Live.Figures[1].Health);
    }

    [Fact]
    public void A_shield_given_a_summon_goes_with_it_on_the_board()
    {
        var state = BoardSketch.State(Row, Knight(), BoardSketch.Summon("WolfID", 1) with { Health = 4 }, Ooze(5, 5));

        var next = HypotheticalBoard.Next(state, new PlayValue([], [], [new Gain(0, 2), new Gain(1, 1)], 0, []));

        Assert.Equal(1, next.Live.Figures[1].Shield);
        Assert.Equal(0, next.Live.Figures[0].Shield); // a character's is priced where it is taken, and changes nothing the monsters do
        Assert.NotEqual(GreedyTurn.ExposureCache.KeyOf(state.Live), GreedyTurn.ExposureCache.KeyOf(next.Live));
    }

    [Fact]
    public void A_sleeping_monster_a_play_targets_wakes()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 5) with { Conditions = ["Sleep"] }, Ooze(2, 5) with { Conditions = ["Sleep"] });

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 0.0)]));

        Assert.False(next.Live.Figures[1].Has("Sleep"));
        Assert.True(next.Live.Figures[2].Has("Sleep"));
    }

    [Fact]
    public void Boards_that_differ_only_in_a_monsters_sleep_are_asked_about_apart()
    {
        var asleep = BoardSketch.State(Row, Knight(), Ooze(1, 5) with { Conditions = ["Sleep"] }).Live;
        var awake = asleep with { Figures = asleep.Figures.SetItem(1, asleep.Figures[1] with { Conditions = [] }) };

        Assert.NotEqual(GreedyTurn.ExposureCache.KeyOf(asleep), GreedyTurn.ExposureCache.KeyOf(awake));
    }

    [Fact]
    public void A_target_that_is_more_likely_dead_than_not_is_gone_and_the_actors_place_in_the_list_holds()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2), Ooze(2, 5));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 0.75)]));

        Assert.Equal(["KnightID", "OozeID"], next.Live.Figures.Select(figure => figure.ClassId));
        Assert.Equal(5, next.Live.Figures[1].Health);
        Assert.Equal(0, next.ActorIndex);
    }

    [Fact]
    public void A_monster_taken_off_the_board_as_probably_dead_is_remembered_with_the_chance_and_where_it_stands()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 0.75)]));

        var (key, casualty) = Assert.Single(next.Casualties);
        Assert.Equal("OozeID@1,0", key);
        Assert.Equal((0.75, true), (casualty.Chance, casualty.OffBoard));
        Assert.Equal((1, 0), (casualty.Standing.X, casualty.Standing.Y));
        Assert.True(casualty.Standing.Health >= 1);
    }

    [Fact]
    public void A_monster_left_on_the_board_that_may_still_die_is_remembered_with_the_chance()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 5));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 0.4)]));

        var casualty = Assert.Single(next.Casualties).Value;
        Assert.Equal((0.4, false), (casualty.Chance, casualty.OffBoard));
        Assert.Equal(3, next.Live.Figures[1].Health);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void A_kill_that_is_certain_or_impossible_leaves_nothing_to_weigh(double killChance)
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, killChance)]));

        Assert.Empty(next.Casualties);
    }

    [Fact]
    public void A_monster_hit_in_two_halves_keeps_the_larger_chance_of_being_dead()
    {
        var first = HypotheticalBoard.Next(BoardSketch.State(Row, Knight(), Ooze(1, 6)), Value(0, hits: [new AttackHit(1, 2.0, 0.3)]));

        var second = HypotheticalBoard.Next(first, Value(0, hits: [new AttackHit(1, 2.0, 0.6)]));

        Assert.Equal(0.6, Assert.Single(second.Casualties).Value.Chance, precision: 9);
    }

    [Fact]
    public void A_monster_certainly_killed_by_a_later_half_is_no_longer_in_doubt()
    {
        var first = HypotheticalBoard.Next(BoardSketch.State(Row, Knight(), Ooze(1, 4)), Value(0, hits: [new AttackHit(1, 2.0, 0.3)]));

        var second = HypotheticalBoard.Next(first, Value(0, hits: [new AttackHit(1, 4.0, 1.0)]));

        Assert.Empty(second.Casualties);
        Assert.DoesNotContain(second.Live.Figures, figure => figure.ClassId == "OozeID");
    }

    [Fact]
    public void The_casualties_go_with_the_state_when_the_actor_moves_or_another_figure_acts()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2));
        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 0.75)]));

        var moved = HypotheticalBoard.Next(next, Value(3));

        Assert.Single(moved.Casualties);
    }

    [Fact]
    public void A_target_that_is_as_likely_to_live_as_to_die_is_left_with_a_sliver_of_health()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 3));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 1.6, 0.5)]));

        Assert.Equal(1, next.Live.Figures[1].Health);
    }

    [Fact]
    public void A_target_whose_health_is_not_known_is_left_as_it_was()
    {
        var unknown = BoardSketch.Monster("OozeID", 1);
        var state = BoardSketch.State(Row, Knight(), unknown);

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 3.0, 0.0)]));

        Assert.Equal(0, next.Live.Figures[1].Health);
        Assert.Equal(2, next.Live.Figures.Length);
    }

    [Fact]
    public void A_heal_adds_to_the_health_of_whom_it_reached()
    {
        var hurt = BoardSketch.Player("TankID", 1) with { Health = 4, MaxHealth = 8 };
        var state = BoardSketch.State(Row, Knight(), hurt);

        var next = HypotheticalBoard.Next(state, Value(0, heals: [new Gain(1, 3)]));

        Assert.Equal(7, next.Live.Figures[1].Health);
    }

    [Fact]
    public void The_state_it_was_made_from_is_left_as_it_was()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2));

        _ = HypotheticalBoard.Next(state, Value(3, hits: [new AttackHit(1, 2.0, 1.0)]));

        Assert.Equal(0, state.ActorHex);
        Assert.Equal(2, state.Live.Figures.Length);
    }

    [Fact]
    public void Both_halves_of_a_turn_are_planned_on_the_board_the_first_left()
    {
        // The first half kills the ooze next to the knight; the second half then has no one to hit.
        var state = BoardSketch.State(Row, Knight(), Ooze(1, 2));

        var next = HypotheticalBoard.Next(state, Value(0, hits: [new AttackHit(1, 2.0, 1.0)]));

        var plays = LegalPlays.Of(next, [BoardSketch.Effect("Attack", 2)]);
        Assert.All(plays, play => Assert.All(play.Steps.OfType<TargetStep>(), step => Assert.Empty(step.Targets)));
    }
}
