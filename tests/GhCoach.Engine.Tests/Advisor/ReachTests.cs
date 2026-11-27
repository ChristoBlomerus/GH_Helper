using GhCoach.Engine.Advisor;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Where a character's move can end (docs/phase-3-plan.md, P3-M3).</summary>
public sealed class ReachTests
{
    private static (int X, int Y)[] Ends(TurnState state, int amount, bool jump = false, bool fly = false) =>
        Tiles(state, Reach.Of(state, amount, jump, fly).Select(end => end.Hex));

    [Fact]
    public void A_move_reaches_every_hex_within_its_amount_and_staying_put_is_one_of_them()
    {
        var state = State(Map("........"), Player("Axe", 0));

        var ends = Reach.Of(state, 3, jump: false, fly: false);

        Assert.Equal([(0, 0), (1, 0), (2, 0), (3, 0)], Tiles(state, ends.Select(end => end.Hex)));
        Assert.Equal([0, 1, 2, 3], ends.OrderBy(end => end.Cost).Select(end => end.Cost));
    }

    [Fact]
    public void Difficult_terrain_costs_two()
    {
        var state = State(Map("..D..."), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0), (2, 0)], Ends(state, 3));
        Assert.Equal(3, Reach.Of(state, 3, false, false).Single(end => end.Hex == state.Board.HexOf(2, 0)).Cost);
    }

    [Fact]
    public void An_ally_can_be_walked_through_but_not_stood_on_and_an_enemy_blocks_the_way()
    {
        var state = State(Map("......"), Player("Axe", 0), Player("Ally", 1), Monster("Ooze", 3));

        Assert.Equal([(0, 0), (2, 0)], Ends(state, 4));
    }

    [Fact]
    public void An_obstacle_stops_a_walk_but_a_jump_goes_over_it_and_cannot_land_on_it()
    {
        var state = State(Map("..O..."), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0)], Ends(state, 3));
        Assert.Equal([(0, 0), (1, 0), (3, 0)], Ends(state, 3, jump: true));
    }

    [Fact]
    public void A_jump_goes_over_figures_and_traps()
    {
        var state = State(Map("..T..."), Player("Axe", 0), Monster("Ooze", 1));

        Assert.Equal([(0, 0)], Ends(state, 3));
        Assert.Equal([(0, 0), (2, 0), (3, 0)], Ends(state, 3, jump: true));
    }

    [Fact]
    public void A_jump_pays_for_difficult_terrain_where_it_lands_and_a_flight_never_does()
    {
        var state = State(Map("...D.."), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0), (2, 0)], Ends(state, 3, jump: true));
        Assert.Equal([(0, 0), (1, 0), (2, 0), (3, 0)], Ends(state, 3, fly: true));
    }

    [Fact]
    public void A_flying_figure_may_end_on_an_obstacle_but_not_on_another_figure()
    {
        var state = State(Map("..O..."), Player("Axe", 0), Monster("Ooze", 3));

        Assert.Equal([(0, 0), (1, 0), (2, 0)], Ends(state, 3, fly: true));
    }

    [Fact]
    public void A_wall_between_two_rooms_stops_every_kind_of_move()
    {
        var state = State(Map("..111"), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0)], Ends(state, 4));
        Assert.Equal([(0, 0), (1, 0)], Ends(state, 4, jump: true));
        Assert.Equal([(0, 0), (1, 0)], Ends(state, 4, fly: true));
    }

    [Fact]
    public void A_closed_door_can_be_stepped_on_to_open_it_but_not_walked_past()
    {
        var state = State(Map("..+11"), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0), (2, 0)], Ends(state, 4));
    }

    [Fact]
    public void An_open_door_joins_the_two_rooms()
    {
        var state = State(Map("../11"), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0), (2, 0), (3, 0), (4, 0)], Ends(state, 4));
    }

    [Fact]
    public void A_walk_may_step_into_a_trap_or_hazardous_terrain()
    {
        var state = State(Map(".TH..."), Player("Axe", 0));

        Assert.Equal([(0, 0), (1, 0), (2, 0), (3, 0)], Ends(state, 3));
    }

    [Theory]
    [InlineData("Immobilize")]
    [InlineData("Stun")]
    public void A_figure_that_cannot_move_only_stays_where_it_is(string condition)
    {
        var state = State(Map("......"), Player("Axe", 0, 0, condition));

        Assert.Equal([(0, 0)], Ends(state, 3, jump: true));
    }

    [Fact]
    public void Moves_go_around_the_board_in_every_direction()
    {
        var state = State(Map(".....", ".....", "....."), Player("Axe", 2, 1));

        Assert.Equal(7, Reach.Of(state, 1, false, false).Length); // the hex itself and its six neighbours
    }
}
