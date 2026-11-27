using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// A monster the turn may kill is counted for the part of the time it lives: the damage the monsters are still expected to do is worked out
/// with every monster the plays did not surely kill still on the board, each weighed by its chance of being alive (docs/phase-3-plan.md, P3-M4).
/// </summary>
public sealed class KillWeightedExposureTests
{
    private const int StrikerId = 31;
    private const int MoverId = 32;

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Attack 3 on top, Move 1 below: the one attack in these turns.</summary>
    private static readonly AbilityCard Striker = Card(StrikerId, Half("Attack", 3), Half("Move", 1));

    /// <summary>Nothing but moves, so the Striker's attack is the only thing that can hurt a monster (but for the default attack, which the turns chosen here do not use).</summary>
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

    /// <summary>The turn that plays the Striker's Attack 3 and the Mover's Move 1: its one attack is the Striker's.</summary>
    private static TurnOption Strike(ImmutableArray<DeckGroup> deck, Func<LiveBoard, MonsterReply> reply, params BoardFigure[] monsters) =>
        TurnSearch.Rank(BoardSketch.State(Row, [Knight(), .. monsters]), Striker, Mover, deck, reply)
            .First(option =>
                option.Halves.Any(half => half.CardId == StrikerId && half.Slot == HalfSlot.Top && !half.IsDefault)
                && option.Halves.Any(half => half.CardId == MoverId && half.Slot == HalfSlot.Bottom && !half.IsDefault));

    [Fact]
    public void A_monster_that_is_as_likely_to_live_as_to_die_is_counted_for_half_of_what_it_would_do()
    {
        var turn = Strike(CoinFlip, ThreeEachByMonster, Ooze(1));

        Assert.Equal((1.5, 0.5), (turn.Damage, turn.Kills));
        Assert.Equal(1.5, turn.Exposure, precision: 9);
        Assert.Equal(0.0, turn.Score, precision: 9);
    }

    [Fact]
    public void A_monster_that_is_probably_dead_is_still_counted_for_the_chance_it_is_not()
    {
        var turn = Strike(ThreeInFour, ThreeEachByMonster, Ooze(1));

        Assert.Equal(0.75, turn.Exposure, precision: 9);
    }

    [Fact]
    public void A_monster_surely_killed_is_not_counted_at_all()
    {
        var turn = Strike([], ThreeEachByMonster, Ooze(1));

        Assert.Equal(1.0, turn.Kills, precision: 9);
        Assert.Equal(0.0, turn.Exposure, precision: 9);
    }

    [Fact]
    public void A_monster_the_turn_does_not_touch_is_counted_in_full_beside_the_one_it_may_kill()
    {
        var turn = Strike(CoinFlip, ThreeEachByMonster, Ooze(1), Ooze(9));

        Assert.Equal(3.0 + 1.5, turn.Exposure, precision: 9);
    }

    [Fact]
    public void A_reply_that_does_not_say_which_monster_does_what_is_asked_of_the_board_the_plays_leave()
    {
        // Half a chance to kill is not more than half: the monster stays on that board, and counts in full, as before.
        Assert.Equal(3.0, Strike(CoinFlip, ThreeEachInAll, Ooze(1)).Exposure, precision: 9);
        // Three in four is: it is gone from that board.
        Assert.Equal(0.0, Strike(ThreeInFour, ThreeEachInAll, Ooze(1)).Exposure, precision: 9);
    }

    [Fact]
    public void A_likelier_kill_scores_higher_than_a_less_likely_one_by_the_difference_and_no_cliff_at_half()
    {
        var unlikely = Strike(CoinFlip, ThreeEachByMonster, Ooze(1));
        var likely = Strike(ThreeInFour, ThreeEachByMonster, Ooze(1));

        // The damage dealt grows from 1.5 to 2.25, and the exposure falls from 1.5 to 0.75: 0.75 and 0.75 either side of the 0.5 mark.
        Assert.Equal(1.5, likely.Score - unlikely.Score, precision: 9);
    }
}
