using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>A summon moved by the monsters' AI with the sides swapped: the enemy monsters are its targets (docs/phase-3-plan.md §3j, A2).</summary>
public sealed class SummonAiTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static CardEffect Melee => BoardSketch.Effect("Attack", 2, targets: 1);

    private static CardEffect Ranged => BoardSketch.Effect("Attack", 2, range: 3, targets: 1);

    private static BoardFigure Wolf(int x, params string[] conditions) =>
        BoardSketch.Summon("WolfID", x) with { Health = 6, MaxHealth = 6, Conditions = [.. conditions] };

    private static BoardFigure Ooze(int x, int y = 0, params string[] conditions) => BoardSketch.Monster("OozeID", x, y, "enemy", conditions);

    private static BoardFigure Bat(int x) => BoardSketch.Monster("BatID", x);

    private static ImmutableArray<SummonOption> Options(TurnState state, int move, CardEffect? attack, Func<BoardFigure, int>? initiativeOf = null) =>
        SummonAi.Options(state, move, flying: false, attack, initiativeOf ?? (_ => 50));

    private static (int X, int Y)[] Ends(TurnState state, ImmutableArray<SummonOption> options) =>
        BoardSketch.Tiles(state, options.SelectMany(option => option.Ends).Distinct());

    private static string[] Targets(TurnState state, ImmutableArray<SummonOption> options) =>
        [.. options.SelectMany(option => option.Targets).Distinct().Select(target => $"{state.Live.Figures[target].ClassId}@{state.Live.Figures[target].X}")];

    [Fact]
    public void A_summon_next_to_a_monster_attacks_it_without_moving()
    {
        var state = BoardSketch.State(Row, Wolf(1), Ooze(2));

        var options = Options(state, 3, Melee);

        Assert.Equal([(1, 0)], Ends(state, options));
        Assert.Equal(["OozeID@2"], Targets(state, options));
    }

    [Fact]
    public void A_ranged_summon_steps_back_from_a_monster_next_to_it()
    {
        var state = BoardSketch.State(Row, Wolf(1), Ooze(2));

        var options = Options(state, 2, Ranged);

        Assert.Equal([(0, 0)], Ends(state, options));
        Assert.Equal(["OozeID@2"], Targets(state, options));
    }

    [Fact]
    public void Of_two_monsters_as_near_the_one_with_the_lower_initiative_is_the_focus()
    {
        var state = BoardSketch.State(Row, Wolf(3), Ooze(1), Bat(5));

        var options = Options(state, 3, Melee, figure => figure.ClassId == "BatID" ? 12 : 70);

        Assert.Equal(["BatID@5"], Targets(state, options));
        Assert.Equal([(4, 0)], Ends(state, options));
    }

    [Fact]
    public void With_no_way_to_any_monster_it_stays()
    {
        var state = BoardSketch.State(BoardSketch.Map("...111"), Wolf(1), Ooze(4));

        var options = Options(state, 3, Melee);

        Assert.Equal([(1, 0)], Ends(state, options));
        Assert.Empty(Targets(state, options));
    }

    [Fact]
    public void A_summon_walks_past_the_figures_on_its_side()
    {
        var state = BoardSketch.State(Row, Wolf(0), BoardSketch.Player("KnightID", 1), Ooze(3));

        var options = Options(state, 3, Melee);

        Assert.Equal([(2, 0)], Ends(state, options));
        Assert.Equal(["OozeID@3"], Targets(state, options));
    }

    [Theory]
    [InlineData("Invisible")]
    [InlineData("Sleep")]
    public void A_monster_it_can_not_target_is_not_walked_through_either(string condition)
    {
        var state = BoardSketch.State(Row, Wolf(0), Ooze(1, 0, condition), Ooze(3));

        var options = Options(state, 3, Melee);

        Assert.Equal([(0, 0)], Ends(state, options));
        Assert.Empty(Targets(state, options));
    }

    // ---- the house rule that brings it back to its owner ----

    /// <summary>The ooze is behind a wall, in a second room no door joins to the first, so no one can be gone for.</summary>
    private static BoardMap Walled(string houseRules) => BoardSketch.MapWithRules(houseRules, "....111");

    private const string Returns = "FrosthavenLOS, FrosthavenSummonFocus";

    private static TurnState WithOwner(BoardMap map, int wolf, int owner, int ooze) =>
        BoardSketch.State(map, Wolf(wolf), BoardSketch.Player("RangerID", owner), Ooze(ooze));

    private static ImmutableArray<SummonOption> OwnedOptions(TurnState state, int move, int? owner = 1) =>
        SummonAi.Options(state, move, flying: false, Melee, _ => 50, owner);

    [Fact]
    public void With_nobody_to_focus_on_and_the_house_rule_it_comes_back_to_its_owner()
    {
        var state = WithOwner(Walled(Returns), 0, 3, 5);

        var options = OwnedOptions(state, 3);

        Assert.Equal([(2, 0)], Ends(state, options));
        Assert.Empty(Targets(state, options));
        Assert.All(options, option => Assert.True(option.Returns));
    }

    [Theory]
    [InlineData("FrosthavenLOS", 3, 1)] // no house rule
    [InlineData(Returns, 0, 1)] // it can't move
    [InlineData(Returns, 3, null)] // its owner is not on the board
    public void Otherwise_with_nobody_to_focus_on_it_stays(string houseRules, int move, int? owner)
    {
        var state = WithOwner(Walled(houseRules), 0, 3, 5);

        var options = OwnedOptions(state, move, owner);

        Assert.Equal([(0, 0)], Ends(state, options));
        Assert.All(options, option => Assert.False(option.Returns));
    }

    [Fact]
    public void With_a_monster_to_go_for_it_does_not_come_back()
    {
        var state = WithOwner(Walled(Returns), 0, 3, 2);

        var options = OwnedOptions(state, 3);

        Assert.Equal(["OozeID@2"], Targets(state, options));
        Assert.All(options, option => Assert.False(option.Returns));
    }

    [Fact]
    public void A_summon_without_an_attack_moves_next_to_its_focus_and_attacks_no_one()
    {
        var state = BoardSketch.State(Row, Wolf(0), Ooze(4));

        var options = Options(state, 3, attack: null);

        Assert.Equal([(3, 0)], Ends(state, options));
        Assert.Empty(Targets(state, options));
    }
}
