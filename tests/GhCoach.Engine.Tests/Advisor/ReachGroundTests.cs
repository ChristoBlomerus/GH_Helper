using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The traps and hazardous terrain a move of the acting figure's own goes through (docs/phase-3-completion-plan.md §3y, O1).</summary>
public sealed class ReachGroundTests
{
    private static readonly GroundRules Level6 = new(_ => false, TrapDamage: 7, HazardDamage: 4);

    private static BoardFigure Knight(int x = 0, int y = 0, int health = 8) => Player("KnightID", x, y) with { Health = health, MaxHealth = 8 };

    private static BoardMap WithTraps(string row, params BoardTrap[] traps) => Map(row) with { Traps = [.. traps] };

    private static TurnState Walker(BoardMap map, GroundRules? ground = null, int health = 8, int x = 0, int y = 0) =>
        State(map, Knight(x, y, health)).WithGround(ground ?? Level6);

    private static MoveEnd EndAt(TurnState state, ImmutableArray<MoveEnd> ends, int x, int y = 0) =>
        ends.Single(end => end.Hex == state.Board.HexOf(x, y));

    private static bool CanEndAt(TurnState state, ImmutableArray<MoveEnd> ends, int x, int y = 0) =>
        ends.Any(end => end.Hex == state.Board.HexOf(x, y));

    private static int Damage(MoveEnd end) => end.Way?.Damage ?? 0;

    [Fact]
    public void In_a_corridor_the_ends_beyond_a_trap_carry_the_damage_the_map_line_says()
    {
        var state = Walker(WithTraps("..T..", new BoardTrap(2, 0, 3, [], 0)));

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.Equal(0, Damage(EndAt(state, ends, 1)));
        Assert.Equal([3, 3, 3], [Damage(EndAt(state, ends, 2)), Damage(EndAt(state, ends, 3)), Damage(EndAt(state, ends, 4))]);
        Assert.Single(EndAt(state, ends, 2).Way!.Entered);
    }

    [Fact]
    public void A_trap_the_map_line_does_not_describe_does_the_levels_damage()
    {
        var state = Walker(Map("..T.."));

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.Equal(7, Damage(EndAt(state, ends, 3)));
    }

    [Fact]
    public void With_no_ground_rules_every_end_and_its_cost_are_what_they_were()
    {
        var state = Walker(Map("..T.H"), GroundRules.None);

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.Equal([0, 1, 2, 3, 4], ends.OrderBy(end => end.Hex).Select(end => end.Cost));
        Assert.All(ends, end => Assert.Null(end.Way));
    }

    [Fact]
    public void A_board_with_no_ground_gives_no_way_to_any_end()
    {
        var state = Walker(Map("....."));

        Assert.All(Reach.Of(state, 4, jump: false, fly: false), end => Assert.Null(end.Way));
    }

    // Row 1 is the odd row: (0,1) touches (0,0) and (1,0) above it. The straight way to (4,1) is 4 steps through the trap on (2,1),
    // the way round by row 0 is 5.
    private static readonly string[] Room = [".....", "..T..", "....."];

    private static BoardMap RoomWithTrap() => Map(Room) with { Traps = [new BoardTrap(2, 1, 3, [], 0)] };

    [Fact]
    public void A_way_round_that_fits_the_move_carries_no_damage()
    {
        var state = Walker(RoomWithTrap(), x: 0, y: 1);

        var end = EndAt(state, Reach.Of(state, 5, jump: false, fly: false), 4, 1);

        Assert.Equal(0, Damage(end));
        Assert.Null(end.Way);
    }

    [Fact]
    public void One_point_short_of_the_way_round_the_end_carries_the_trap_and_the_straight_ways_cost()
    {
        var state = Walker(RoomWithTrap(), x: 0, y: 1);

        var end = EndAt(state, Reach.Of(state, 4, jump: false, fly: false), 4, 1);

        Assert.Equal((3, 4), (Damage(end), end.Cost));
    }

    [Fact]
    public void Two_traps_in_a_line_add_up_and_one_already_gone_off_does_not_count()
    {
        var map = WithTraps(".TT..", new BoardTrap(1, 0, 3, [], 0), new BoardTrap(2, 0, 2, [], 0));
        var state = Walker(map);
        var oneGone = state.WithSprung([state.Board.HexOf(1, 0)]);

        Assert.Equal(5, Damage(EndAt(state, Reach.Of(state, 4, jump: false, fly: false), 3)));
        Assert.Equal(2, Damage(EndAt(oneGone, Reach.Of(oneGone, 4, jump: false, fly: false), 3)));
    }

    [Fact]
    public void A_flight_sets_off_nothing()
    {
        var state = Walker(Map("..T.."));

        Assert.All(Reach.Of(state, 4, jump: false, fly: true), end => Assert.Null(end.Way));
    }

    [Fact]
    public void A_jump_sets_off_only_the_trap_it_lands_on()
    {
        var state = Walker(WithTraps("..T..", new BoardTrap(2, 0, 3, [], 0)));

        var ends = Reach.Of(state, 3, jump: true, fly: false);

        Assert.Equal(3, Damage(EndAt(state, ends, 2)));
        Assert.Equal(0, Damage(EndAt(state, ends, 3)));
        Assert.Equal(0, Damage(EndAt(state, ends, 1)));
    }

    [Fact]
    public void A_figure_that_flies_by_its_stat_card_is_never_charged()
    {
        var flies = new GroundRules(figure => figure.ClassId == "KnightID", 7, 4);
        var state = Walker(Map("..T.."), flies);

        Assert.All(Reach.Of(state, 4, jump: false, fly: false), end => Assert.Null(end.Way));
    }

    [Fact]
    public void Hazardous_terrain_does_the_hazard_damage_at_each_entry_and_stays()
    {
        var state = Walker(Map(".HH.."), health: 20);

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.Equal([4, 8, 8], [Damage(EndAt(state, ends, 1)), Damage(EndAt(state, ends, 2)), Damage(EndAt(state, ends, 3))]);
    }

    [Fact]
    public void A_figure_that_ignores_hazardous_terrain_takes_none_of_it()
    {
        var state = Walker(Map(".HH..")).WithIgnoresHazards(true);

        Assert.All(Reach.Of(state, 4, jump: false, fly: false), end => Assert.Null(end.Way));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void A_trap_that_would_take_all_the_health_is_an_end_but_not_a_way_past(int health, bool passes)
    {
        var state = Walker(WithTraps("..T..", new BoardTrap(2, 0, 3, [], 0)), health: health);

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.True(CanEndAt(state, ends, 2));
        Assert.Equal(passes, CanEndAt(state, ends, 3));
    }

    [Fact]
    public void The_second_of_two_traps_that_together_take_all_the_health_is_where_the_move_ends()
    {
        var map = WithTraps(".TT..", new BoardTrap(1, 0, 2, [], 0), new BoardTrap(2, 0, 2, [], 0));
        var state = Walker(map, health: 3);

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.True(CanEndAt(state, ends, 2));
        Assert.False(CanEndAt(state, ends, 3));
    }

    [Theory]
    [InlineData("Immobilize", false)]
    [InlineData("Stun", false)]
    [InlineData("Sleep", false)]
    [InlineData("Poison", true)]
    public void A_trap_that_stops_the_figure_ends_the_move_and_one_that_poisons_does_not(string condition, bool passes)
    {
        var state = Walker(WithTraps("..T..", new BoardTrap(2, 0, 1, [condition], 0)));

        var ends = Reach.Of(state, 4, jump: false, fly: false);

        Assert.True(CanEndAt(state, ends, 2));
        Assert.Equal(passes, CanEndAt(state, ends, 3));
    }

    [Fact]
    public void A_health_the_line_does_not_give_is_never_run_out()
    {
        var state = Walker(WithTraps("..T..", new BoardTrap(2, 0, 30, [], 0)), health: 0);

        Assert.True(CanEndAt(state, Reach.Of(state, 4, jump: false, fly: false), 4));
    }

    [Fact]
    public void Staying_put_is_always_an_end_with_no_ground()
    {
        var state = Walker(Map("T..."), x: 0);

        var stay = EndAt(state, Reach.Of(state, 3, jump: false, fly: false), 0);

        Assert.Equal(0, stay.Cost);
        Assert.Null(stay.Way);
    }
}
