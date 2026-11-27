using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Which two cards to take into the round (docs/phase-3-plan.md, P3-M5): every pair of the hand is scored by the best turn it allows on the
/// board as it stands, so the pair that can do the most is the one that comes first.
/// </summary>
public sealed class CardSelectionTests
{
    private const int WalkerId = 21;
    private const int StrikerId = 22;
    private const int DudId = 23;
    private const int StressRounds = 8;
    private const int SlowReplyMilliseconds = 2;

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Attack 1 on top, Move 3 below. Initiative 210.</summary>
    private static readonly AbilityCard Walker = Card(WalkerId, Half("Attack", 1), Half("Move", 3));

    /// <summary>Attack 3 on top, Move 1 below. Initiative 220.</summary>
    private static readonly AbilityCard Striker = Card(StrikerId, Half("Attack", 3), Half("Move", 1));

    /// <summary>Moves 1 on both halves, so it does nothing but let the default attack of 2 in. Initiative 230.</summary>
    private static readonly AbilityCard Dud = Card(DudId, Half("Move", 1), Half("Move", 1));

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 9, int y = 0) => BoardSketch.Monster("OozeID", x, y) with { Health = health, MaxHealth = 5 };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Each living ooze would hit the knight for 3 once the party's turn is over, wherever the knight stands.</summary>
    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    private static TurnState FarOoze() => BoardSketch.State(Row, Knight(0), Ooze(4));

    private static int[] Ids(CardPair pair) => [.. new[] { pair.First.Id, pair.Second.Id }.Order()];

    /// <summary>Six cards (fifteen pairs) of every mix of attack and move, on a board with two oozes in reach of some of them.</summary>
    private static readonly AbilityCard[] BigHand =
    [
        Walker,
        Striker,
        Dud,
        Card(24, Half("Attack", 2), Half("Move", 2)),
        Card(25, Half("Attack", 4), Half("Move", 1)),
        Card(26, Half("Attack", 1), Half("Move", 4)),
    ];

    /// <summary>A board with cold caches each time, so that threads meet while the grid works out its first answers.</summary>
    private static TurnState TwoOozes() => BoardSketch.State(BoardSketch.Map(".........."), Knight(0), Ooze(4), Ooze(7));

    /// <summary>A room of twelve by ten with three oozes, a new one each time: the hexes there are to work out distances and sight between give the threads something to meet over.</summary>
    private static TurnState Arena() =>
        BoardSketch.State(BoardSketch.Map([.. Enumerable.Repeat("............", 10)]), Knight(0), Ooze(5, y: 4), Ooze(9, y: 6), Ooze(7, y: 2));

    private static string Ranking(RankedPairs ranked) =>
        string.Join(" ", ranked.Pairs.Select(pair => $"{string.Join('+', Ids(pair))}={pair.Score:0.###}"));

    [Fact]
    public void The_ranking_is_the_same_however_many_threads_weigh_the_pairs()
    {
        var alone = CardSelection.RankWithin(TwoOozes(), BigHand, [], ThreeEach, TimeSpan.MaxValue, workers: 1);
        var together = CardSelection.RankWithin(TwoOozes(), BigHand, [], ThreeEach, TimeSpan.MaxValue, workers: 4);

        Assert.Equal(15, alone.Possible);
        Assert.Equal(Ranking(alone), Ranking(together));
        Assert.True(together.Complete);
    }

    [Fact]
    public void Threads_that_meet_on_a_grid_with_nothing_worked_out_yet_give_the_same_ranking_every_time()
    {
        var expected = Ranking(CardSelection.RankWithin(Arena(), BigHand, [], ThreeEach, TimeSpan.MaxValue, workers: 1));

        for (var round = 0; round < StressRounds; round++)
            Assert.Equal(expected, Ranking(CardSelection.RankWithin(Arena(), BigHand, [], ThreeEach, TimeSpan.MaxValue, workers: 8)));
    }

    [Fact]
    public void The_monsters_are_asked_about_a_board_once_even_when_several_threads_come_to_it()
    {
        var asked = new ConcurrentDictionary<string, int>();
        ImmutableDictionary<string, double> Counted(LiveBoard board)
        {
            Thread.Sleep(SlowReplyMilliseconds); // a forecast takes a while, so that a thread asking for the same board meets one still working on it
            asked.AddOrUpdate(string.Join('|', board.Figures.Select(figure => $"{figure.ClassId}:{figure.X}:{figure.Health}")), 1, (_, times) => times + 1);
            return ThreeEach(board);
        }

        CardSelection.RankWithin(TwoOozes(), BigHand, [], Counted, TimeSpan.MaxValue, workers: 4);

        Assert.NotEmpty(asked);
        Assert.All(asked, board => Assert.Equal(1, board.Value));
    }

    [Fact]
    public void The_pair_that_can_reach_the_enemy_ranks_first()
    {
        // The ooze is four hexes away: only the Walker's Move 3 and then the Striker's Attack 3 hit it for 3; the Dud lets the default
        // attack of 2 follow the Walker's move; the Striker with the Dud cannot get there.
        var ranked = CardSelection.RankWithin(FarOoze(), [Dud, Striker, Walker], [], ThreeEach, TimeSpan.MaxValue);

        Assert.Equal([[WalkerId, StrikerId], [WalkerId, DudId], [StrikerId, DudId]], ranked.Pairs.Select(Ids));
        Assert.Equal([0.0, -1.0, -3.0], ranked.Pairs.Select(pair => pair.Score).ToArray());
    }

    [Fact]
    public void Every_pair_of_the_hand_is_weighed_once()
    {
        var ranked = CardSelection.RankWithin(FarOoze(), [Walker, Striker, Dud], [], ThreeEach, TimeSpan.MaxValue);

        Assert.Equal((3, 3), (ranked.Weighed, ranked.Possible));
        Assert.True(ranked.Complete);
        Assert.Equal(3, ranked.Pairs.Select(pair => string.Join(",", Ids(pair))).Distinct().Count());
    }

    [Fact]
    public void The_monsters_are_asked_about_a_board_once_however_many_pairs_come_to_it()
    {
        var asked = new List<string>();
        ImmutableDictionary<string, double> Counted(LiveBoard board)
        {
            asked.Add(string.Join('|', board.Figures.Select(f => $"{f.ClassId}:{f.X},{f.Y}:{f.Health}")));
            return ThreeEach(board);
        }

        CardSelection.RankWithin(FarOoze(), [Walker, Striker, Dud], [], Counted, TimeSpan.MaxValue);

        Assert.NotEmpty(asked);
        Assert.Equal(asked.Count, asked.Distinct().Count());
    }

    [Fact]
    public void The_order_of_the_hand_does_not_change_the_ranking()
    {
        var forward = CardSelection.RankWithin(FarOoze(), [Walker, Striker, Dud], [], ThreeEach, TimeSpan.MaxValue);
        var backward = CardSelection.RankWithin(FarOoze(), [Dud, Striker, Walker], [], ThreeEach, TimeSpan.MaxValue);

        Assert.Equal(forward.Pairs.Select(Ids), backward.Pairs.Select(Ids));
    }

    [Fact]
    public void With_no_time_left_every_pair_is_still_weighed_by_the_turn_that_does_the_most_and_the_ranking_says_it_was_cut_short()
    {
        var full = CardSelection.RankWithin(FarOoze(), [Walker, Striker, Dud], [], ThreeEach, TimeSpan.MaxValue);
        var ranked = CardSelection.RankWithin(FarOoze(), [Walker, Striker, Dud], [], ThreeEach, TimeSpan.Zero);

        Assert.Equal((3, 3), (ranked.Weighed, ranked.Possible));
        Assert.Equal(3, ranked.Pairs.Length);
        Assert.True(ranked.Cut > 0);
        Assert.False(ranked.Complete);
        Assert.Equal(0, full.Cut);
        Assert.True(full.Complete);
        Assert.Equal(full.Pairs[0].First.Id, ranked.Pairs[0].First.Id);
        Assert.Equal(full.Pairs[0].Second.Id, ranked.Pairs[0].Second.Id);
    }

    [Fact]
    public void A_hand_of_one_card_has_no_pair_to_take()
    {
        var ranked = CardSelection.RankWithin(FarOoze(), [Walker], [], ThreeEach, TimeSpan.MaxValue);

        Assert.Empty(ranked.Pairs);
        Assert.Equal((0, 0), (ranked.Weighed, ranked.Possible));
    }

    [Fact]
    public void A_pair_acts_at_the_earlier_of_its_two_initiatives()
    {
        var ranked = CardSelection.RankWithin(FarOoze(), [Walker, Striker], [], ThreeEach, TimeSpan.MaxValue);

        Assert.Equal(210, Assert.Single(ranked.Pairs).Initiative);
    }
}
