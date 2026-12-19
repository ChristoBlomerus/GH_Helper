using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// What wakes a sleeping monster (docs/phase-3-completion-plan.md §3n): damage, a condition, or an enemy that ends a move, push or pull
/// beside it. One a turn wakes also counts next round.
/// </summary>
public sealed class SleepWakingTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight() => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Sleeper(int x, string faction = "enemy") =>
        BoardSketch.Monster("OozeID", x, faction: faction, conditions: ["Sleep"]) with { Health = 5, MaxHealth = 5 };

    private static PlayValue Value(int endHex, AttackHit[]? hits = null) => new([.. hits ?? []], [], [], endHex, []);

    private static PlayValue Moving(int figure, int to) => Value(0) with { Pushed = [new PushDone(figure, to, [], 0)] };

    private static bool Asleep(TurnState state, int figure) => state.Live.Figures[figure].Has("Sleep");

    [Fact]
    public void A_move_that_ends_beside_a_sleeping_monster_wakes_it()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(2), Sleeper(5));

        var next = HypotheticalBoard.Next(state, Value(endHex: 4));

        Assert.True(Asleep(next, 1)); // two hexes away: passing it does not wake it
        Assert.False(Asleep(next, 2));
    }

    [Fact]
    public void Staying_beside_a_sleeping_monster_leaves_it_asleep()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(1));

        var next = HypotheticalBoard.Next(state, Value(endHex: 0));

        Assert.True(Asleep(next, 1));
    }

    [Fact]
    public void A_push_alone_does_not_wake_the_monster_pushed()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(2));

        var next = HypotheticalBoard.Next(state, Moving(figure: 1, to: 3));

        Assert.True(Asleep(next, 1));
    }

    [Fact]
    public void A_monster_pulled_beside_the_one_pulling_wakes()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(3));

        var next = HypotheticalBoard.Next(state, Moving(figure: 1, to: 1));

        Assert.False(Asleep(next, 1));
    }

    [Fact]
    public void A_hit_that_does_nothing_leaves_it_asleep()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(3));

        var next = HypotheticalBoard.Next(state, Value(0, [new AttackHit(1, 0.0, 0.0)]));

        Assert.True(Asleep(next, 1));
    }

    [Fact]
    public void An_ally_is_not_woken_by_your_move()
    {
        var state = BoardSketch.State(Row, Knight(), Sleeper(3, faction: "ally"));

        var next = HypotheticalBoard.Next(state, Value(endHex: 2));

        Assert.True(Asleep(next, 1));
    }

    /// <summary>Each enemy that is awake would hit the knight for 3, and the reply says which does which part.</summary>
    private static MonsterReply ThreeEachAwake(LiveBoard board)
    {
        var awake = board.Figures.Where(figure => figure.Role == FigureRole.Monster && !figure.Has("Sleep")).ToList();
        return new(ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * awake.Count))
        {
            ByMonster = awake.ToImmutableDictionary(MonsterReply.KeyOf, _ => ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0)),
        };
    }

    [Fact]
    public void A_monster_the_turn_wakes_counts_against_it_next_round()
    {
        var start = BoardSketch.State(Row, Knight(), Sleeper(5));
        var state = start.WithAhead(new RoundAhead(ThreeEachAwake, start.Live));

        var beside = HypotheticalBoard.Next(state, Value(endHex: 4));
        var apart = HypotheticalBoard.Next(state, Value(endHex: 3));

        Assert.Equal(-3.0, beside.Ahead.Worth(beside, []), precision: 9);
        Assert.Equal(0.0, apart.Ahead.Worth(apart, []), precision: 9);
    }
}
