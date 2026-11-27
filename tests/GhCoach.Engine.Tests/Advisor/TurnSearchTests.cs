using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The turn search looks past the half it is playing: a move is placed for the attack the next half makes from there, which the greedy
/// baseline, placing it for safety alone, never does (docs/phase-3-plan.md, P3-M4).
/// </summary>
public sealed class TurnSearchTests
{
    private const int WalkerId = 21;
    private const int StrikerId = 22;

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Attack 1 on top, Move 3 below.</summary>
    private static readonly AbilityCard Walker = Card(WalkerId, Half("Attack", 1), Half("Move", 3));

    /// <summary>Attack 3 on top, Move 1 below.</summary>
    private static readonly AbilityCard Striker = Card(StrikerId, Half("Attack", 3), Half("Move", 1));

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 9) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Each living ooze would hit the knight for 3 once the party's turn is over, wherever the knight stands.</summary>
    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    private static TurnOption Searched(TurnState state) => TurnSearch.Rank(state, Walker, Striker, [], ThreeEach)[0];

    private static TurnOption Greedy(TurnState state) => GreedyTurn.Rank(state, Walker, Striker, [], ThreeEach)[0];

    [Fact]
    public void A_move_is_placed_for_the_attack_the_next_half_makes_from_there()
    {
        // The ooze is four hexes away: only the Walker's Move 3 followed by the Striker's Attack 3 reaches it.
        var state = BoardSketch.State(Row, Knight(0), Ooze(4));

        var best = Searched(state);

        Assert.Equal(3.0, best.Damage, precision: 9);
        var move = Assert.Single(best.Halves, half => half.CardId == WalkerId && half.Slot == HalfSlot.Bottom);
        Assert.Contains("move to (3,0)", move.Steps);
        Assert.Equal(WalkerId, best.Halves[0].CardId);
    }

    [Fact]
    public void A_shield_that_nothing_is_expected_to_need_is_still_played_not_left_out()
    {
        // Nothing is coming, so the shield is worth nothing; it costs nothing either, and a tie must not read as "skip the shield".
        var state = BoardSketch.State(Row, Knight(0), Ooze(9));
        var shields = Card(WalkerId, Half("Shield", 2), Half("Shield", 2));
        var more = Card(StrikerId, Half("Shield", 1), Half("Shield", 1));
        static ImmutableDictionary<string, double> NothingComing(LiveBoard board) =>
            ImmutableDictionary<string, double>.Empty.Add("KnightID", 0.0);

        var options = TurnSearch.Rank(state, shields, more, [], NothingComing);

        var steps = options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("shield KnightID at (0,0)", steps);
        Assert.DoesNotContain("skip the shield", steps);
    }

    [Fact]
    public void The_greedy_baseline_stays_put_and_finds_nothing_to_hit_from_there()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(4));

        var greedy = Greedy(state);
        var searched = Searched(state);

        Assert.Equal(0.0, greedy.Damage, precision: 9);
        Assert.True(searched.Score > greedy.Score, $"search {searched.Score} against greedy {greedy.Score}");
    }

    [Fact]
    public void When_the_attack_can_go_first_the_search_finds_what_the_baseline_finds()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(1));

        var searched = Searched(state);
        var greedy = Greedy(state);

        Assert.Equal(greedy.Score, searched.Score, precision: 9);
        Assert.Equal(greedy.Damage, searched.Damage, precision: 9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(9)]
    public void The_search_is_never_worse_than_the_baseline_by_the_score_they_share(int oozeAt)
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(oozeAt));

        Assert.True(Searched(state).Score >= Greedy(state).Score - 1e-9);
    }

    [Fact]
    public void An_ooze_no_move_can_get_next_to_is_left_alone_like_the_baseline_leaves_it()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(9));

        var best = Searched(state);

        Assert.Equal(0.0, best.Damage, precision: 9);
    }

    [Fact]
    public void Every_turn_uses_each_card_once_in_a_top_slot_and_a_bottom_slot()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(4));

        var options = TurnSearch.Rank(state, Walker, Striker, [], ThreeEach);

        Assert.All(options, option =>
        {
            Assert.Equal([WalkerId, StrikerId], option.Halves.Select(half => half.CardId).Order());
            Assert.Equal([HalfSlot.Top, HalfSlot.Bottom], option.Halves.Select(half => half.Slot).Order());
        });
    }

    [Fact]
    public void Options_come_best_first()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(4));

        var options = TurnSearch.Rank(state, Walker, Striker, [], ThreeEach);

        Assert.Equal(options.OrderByDescending(option => option.Score), options);
    }

    [Fact]
    public void With_no_time_at_all_one_turn_is_still_weighed_and_the_advice_says_it_is_not_all()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(4));

        var ranked = TurnSearch.RankWithin(state, Walker, Striker, [], ThreeEach, TimeSpan.Zero);

        Assert.Equal(1, ranked.Weighed);
        Assert.False(ranked.Complete);
        Assert.True(ranked.Possible > 1);
    }

    [Fact]
    public void A_kill_after_a_move_leaves_nothing_to_hit_back()
    {
        // The Walker's move brings the knight next to the ooze, and the Striker's Attack 3 kills it: nothing is left to take damage from.
        var state = BoardSketch.State(Row, Knight(0), Ooze(4, health: 3));

        var best = Searched(state);

        Assert.Equal((3.0, 1.0, 0.0), (best.Damage, best.Kills, best.Exposure));
    }
}
