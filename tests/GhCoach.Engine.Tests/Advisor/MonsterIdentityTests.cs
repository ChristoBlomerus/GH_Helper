using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A monster is told apart by who it is, not by where it stands, since pushes move monsters (docs/phase-3-plan.md §3j, C5).</summary>
public sealed class MonsterIdentityTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    /// <summary>The state with the figure at <paramref name="figure"/> moved to (<paramref name="x"/>,0), as a push moves it.</summary>
    private static TurnState Moved(TurnState state, int figure, int x) =>
        state.WithLive(state.Live with { Figures = state.Live.Figures.SetItem(figure, state.Live.Figures[figure] with { X = x }) }, state.ActorIndex);

    [Fact]
    public void A_moved_monster_keeps_what_was_put_on_it_its_chance_of_being_dead_and_having_acted()
    {
        var ooze = BoardSketch.Monster("OozeID", 2);
        var key = MonsterReply.KeyOf(ooze);
        var state = BoardSketch.State(Row, BoardSketch.Player("KnightID", 0), ooze)
            .WithApplied(ImmutableDictionary<string, ImmutableArray<string>>.Empty.Add(key, ["Stun"]))
            .WithCasualties(ImmutableDictionary<string, Casualty>.Empty.Add(key, new Casualty(ooze, 0.3, false) { TakenBefore = 0.3 }))
            .WithActed(ImmutableHashSet.Create(StringComparer.Ordinal, key));

        var moved = Moved(state, 1, 4);

        var there = moved.Live.Figures[1];
        Assert.Equal((4, key), (there.X, MonsterReply.KeyOf(there)));
        Assert.True(moved.HasCondition(1, "Stun"));
        Assert.Equal(0.3, moved.TakenBefore(1), precision: 9);
        Assert.Contains(MonsterReply.KeyOf(there), moved.Acted);
        Assert.Equal("OozeID", MonsterReply.ClassOf(MonsterReply.KeyOf(there)));
    }

    [Fact]
    public void Two_monsters_read_on_different_tiles_are_different_monsters()
    {
        Assert.NotEqual(MonsterReply.KeyOf(BoardSketch.Monster("OozeID", 1)), MonsterReply.KeyOf(BoardSketch.Monster("OozeID", 2)));
    }

    [Fact]
    public void The_replies_remembered_for_boards_tell_apart_two_monsters_that_stood_on_the_same_hex()
    {
        // One board has the Ooze read on (1,0). The other has the one read on (2,0), moved onto (1,0): the same figures on the same tiles.
        var hero = BoardSketch.Player("KnightID", 0);
        var cache = new GreedyTurn.ExposureCache(board => MonsterReply.Total(ImmutableDictionary<string, double>.Empty) with
        {
            ByMonster = board.Figures.Where(figure => figure.Role == FigureRole.Monster)
                .ToImmutableDictionary(MonsterReply.KeyOf, _ => ImmutableDictionary<string, double>.Empty),
        });
        var first = BoardSketch.Monster("OozeID", 1);
        var second = BoardSketch.Monster("OozeID", 2) with { X = 1 };

        var one = cache.ReplyOf(new LiveBoard(1, "ActionSelection", [hero, first]));
        var other = cache.ReplyOf(new LiveBoard(1, "ActionSelection", [hero, second]));

        Assert.Equal([MonsterReply.KeyOf(first)], one.ByMonster!.Keys);
        Assert.Equal([MonsterReply.KeyOf(second)], other.ByMonster!.Keys);
    }
}
