using GhCoach.Engine.Advisor;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// An area pattern is placed again and again on one board as the search moves figures about (<c>AreaAttacks</c>), which keeps the hexes each
/// placement covers. What is caught must follow whoever has moved, and the range asked for.
/// </summary>
public sealed class AreaPlacementsReuseTests
{
    private const string Pair = "AreaEffect: \"0,0,R|2,0,R\"\nAttack: 2\n";

    private static string[] Caught(TurnState state, int range) =>
    [
        .. LegalPlays.Of(state, [BoardSketch.Effect("Attack", 2, range: range, rawYaml: Pair)])
            .Select(play => string.Join(",", play.Steps.OfType<TargetStep>().SelectMany(step => step.Targets)))
            .Distinct()
            .Order(),
    ];

    private static TurnState Row() =>
        BoardSketch.State(BoardSketch.Map("........"), BoardSketch.Player("Axe", 0), BoardSketch.Monster("Ooze", 3), BoardSketch.Monster("Ooze", 4));

    [Fact]
    public void A_wider_range_from_the_same_hex_reaches_more()
    {
        var state = Row();

        Assert.Equal(["", "1"], Caught(state, 2));
        Assert.Equal(["", "1", "1,2"], Caught(state, 3));
        Assert.Equal(["", "1"], Caught(state, 2));
    }

    [Fact]
    public void An_attacker_that_has_moved_places_it_from_where_it_stands()
    {
        var state = Row();
        Assert.Equal(["", "1"], Caught(state, 2));

        Assert.Equal(["", "2"], Caught(state.MovedTo(state.Board.HexOf(7, 0)), 2));
    }

    [Fact]
    public void A_monster_that_has_moved_is_caught_where_it_stands()
    {
        var state = Row();
        Assert.Equal(["", "1"], Caught(state, 2));

        var closer = state.Live with { Figures = state.Live.Figures.SetItem(2, state.Live.Figures[2] with { X = 2 }) };

        Assert.Equal(["", "1,2", "2"], Caught(state.WithLive(closer, 0), 2));
    }
}
