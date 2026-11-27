using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// A kill spares the party what the monster would do next round, counted for the chance the turn killed it (docs/phase-3-plan.md §3g, Step 2):
/// next round's reply is made once on the board as it stands, with every monster acting, and each monster is weighed by the chance it is
/// still alive when the turn is over.
/// </summary>
public sealed class NextRoundKillsTests
{
    private const int StrikerId = 31;
    private const int MoverId = 32;

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Attack 3 on top, Move 1 below: the one attack in these turns.</summary>
    private static readonly AbilityCard Striker = Card(StrikerId, Half("Attack", 3), Half("Move", 1));

    /// <summary>Nothing but moves, so the Striker's attack is the only thing that can hurt a monster.</summary>
    private static readonly AbilityCard Mover = Card(MoverId, Half("Move", 1), Half("Move", 1));

    private static ModifierCardKind Plain(int add) => new(new ModifierMath(ModifierOperation.Add, add), Rolling: false);

    private static ModifierCardKind Miss => new(new ModifierMath(ModifierOperation.Multiply, 0), Rolling: false);

    /// <summary>Half the draws hit for the attack and half miss: an Attack 3 does 3 or nothing.</summary>
    private static readonly ImmutableArray<DeckGroup> CoinFlip = [new(Plain(0), 1), new(Miss, 1)];

    /// <summary>Three draws in four hit.</summary>
    private static readonly ImmutableArray<DeckGroup> ThreeInFour = [new(Plain(0), 3), new(Miss, 1)];

    private static BoardFigure Knight() => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 3) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    private static IEnumerable<BoardFigure> Monsters(LiveBoard board) => board.Figures.Where(figure => figure.Role == FigureRole.Monster);

    /// <summary>Each monster on the board would hit the knight for 3, and the reply says which monster does which part.</summary>
    private static MonsterReply ThreeEachByMonster(LiveBoard board) =>
        new(ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * Monsters(board).Count()))
        {
            ByMonster = Monsters(board).ToImmutableDictionary(MonsterReply.KeyOf, _ => ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0)),
        };

    /// <summary>The same total, with no word of which monster it comes from.</summary>
    private static MonsterReply ThreeEachInAll(LiveBoard board) =>
        MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * Monsters(board).Count()));

    /// <summary>The turn that plays the Striker's Attack 3 and the Mover's Move 1, on a board where next round's reply is <paramref name="next"/> (none when null).</summary>
    private static TurnOption Strike(ImmutableArray<DeckGroup> deck, Func<LiveBoard, MonsterReply>? next, params BoardFigure[] monsters)
    {
        var state = BoardSketch.State(Row, [Knight(), .. monsters]);
        if (next is not null)
            state = state.WithAhead(new RoundAhead(next, state.Live));
        return TurnSearch.Rank(state, Striker, Mover, deck, ThreeEachByMonster)
            .First(option =>
                option.Halves.Any(half => half.CardId == StrikerId && half.Slot == HalfSlot.Top && !half.IsDefault)
                && option.Halves.Any(half => half.CardId == MoverId && half.Slot == HalfSlot.Bottom && !half.IsDefault));
    }

    [Fact]
    public void A_monster_as_likely_to_die_as_to_live_spares_half_of_what_it_would_do_next_round()
    {
        var turn = Strike(CoinFlip, ThreeEachByMonster, Ooze(1));

        Assert.Equal(0.5, turn.Kills, precision: 9);
        Assert.Equal(1.5, turn.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_probably_dead_spares_what_it_would_do_for_the_chance_it_is_dead()
    {
        var turn = Strike(ThreeInFour, ThreeEachByMonster, Ooze(1));

        Assert.Equal(2.25, turn.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_surely_killed_spares_all_it_would_do_next_round()
    {
        var turn = Strike([], ThreeEachByMonster, Ooze(1));

        Assert.Equal(1.0, turn.Kills, precision: 9);
        Assert.Equal(3.0, turn.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_the_turn_cannot_reach_spares_nothing()
    {
        var turn = Strike(CoinFlip, ThreeEachByMonster, Ooze(9));

        Assert.Equal(0.0, turn.Kills, precision: 9);
        Assert.Equal(0.0, turn.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_the_turn_does_not_touch_is_the_same_before_and_after_beside_the_one_it_may_kill()
    {
        var turn = Strike(CoinFlip, ThreeEachByMonster, Ooze(1), Ooze(9));

        Assert.Equal(1.5, turn.NextRound, precision: 9);
    }

    [Fact]
    public void A_turn_with_no_reply_for_next_round_scores_as_it_always_did()
    {
        var turn = Strike(CoinFlip, null, Ooze(1));

        Assert.Equal(0.0, turn.NextRound, precision: 9);
        Assert.Equal(0.0, turn.Score, precision: 9); // 1.5 dealt less 1.5 still to take, as KillWeightedExposureTests has it
    }

    [Fact]
    public void A_reply_that_does_not_say_which_monster_does_what_has_no_kill_to_count_next_round()
    {
        var turn = Strike([], ThreeEachInAll, Ooze(1));

        Assert.Equal(0.0, turn.NextRound, precision: 9);
    }

    [Fact]
    public void Next_round_after_a_state_is_worked_out_once_for_it()
    {
        // Every play priced from one state asks for it, and a curse's worth needs it for each (docs/phase-3-plan.md §3h).
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var ahead = new RoundAhead(ThreeEachByMonster, state.Live);

        var first = ahead.NextAfter(state);

        Assert.Same(first, ahead.NextAfter(state));
        Assert.NotSame(first, ahead.NextAfter(BoardSketch.State(Row, Knight())));
    }

    [Fact]
    public void The_score_is_the_health_traded_this_round_and_the_next()
    {
        var turn = Strike([], ThreeEachByMonster, Ooze(1));

        Assert.Equal(turn.Damage + turn.Healing - turn.Exposure + turn.NextRound, turn.Score, precision: 9);
        Assert.Equal(6.0, turn.Score, precision: 9); // 3 dealt, nothing left to take this round, 3 spared next
    }
}
