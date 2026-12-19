using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Who stands on each hex of a turn's board, which every reach and push asks about.</summary>
public sealed class TurnStateTests
{
    [Fact]
    public void Who_stands_on_a_hex_follows_moves_and_pushes_and_the_acting_figure_comes_first_on_a_hex_it_shares()
    {
        var state = State(
            Map("......"),
            Player("KnightID", 0) with { Health = 10, MaxHealth = 10 },
            Monster("OozeID", 2) with { Health = 5, MaxHealth = 5 },
            Monster("OozeID", 3) with { Health = 5, MaxHealth = 5 });
        int At(int x) => state.Board.HexOf(x, 0);

        Assert.Equal((0, 1, 2, -1), (state.FigureAt(At(0)), state.FigureAt(At(2)), state.FigureAt(At(3)), state.FigureAt(At(4))));

        // A move through another figure shares its hex, which the acting figure then has.
        var moved = state.MovedTo(At(2));
        Assert.Equal((-1, 0), (moved.FigureAt(At(0)), moved.FigureAt(At(2))));

        var pushed = moved.Pushed(2, At(4), []);
        Assert.Equal((-1, 2, 0), (pushed.FigureAt(At(3)), pushed.FigureAt(At(4)), pushed.FigureAt(At(2))));
        Assert.Equal((2, -1), (state.FigureAt(At(3)), state.FigureAt(At(4)))); // the moment before is unchanged
    }
}
