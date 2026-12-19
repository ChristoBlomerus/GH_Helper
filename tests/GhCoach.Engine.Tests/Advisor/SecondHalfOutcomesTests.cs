using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The second half of a turn weighed for both outcomes of a first half that may kill (docs/phase-3-completion-plan.md §3t, T1): the player sees
/// the draw before the second half, so the turn is worth what that half does if the monster dies and what it does if it lives, each for its chance.
/// </summary>
public sealed class SecondHalfOutcomesTests
{
    private const int StrikeId = 41;
    private const int FollowId = 42;

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    private static BoardFigure Knight() => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 5) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    /// <summary>What the casualties are kept under for the ooze at this column: the figure's own id, not its guid.</summary>
    private static string KeyAt(int x) => MonsterReply.KeyOf(Ooze(x));

    private static PlayValue Hitting(params AttackHit[] hits) => new([.. hits], [], [], 0, []);

    /// <summary>The state after a first half that hit the oozes at columns 1 and 2 (each for 2) with these chances of killing them.</summary>
    private static TurnState After(double atOne, double? atTwo = null)
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1), Ooze(2));
        AttackHit[] hits = atTwo is { } second ? [new AttackHit(1, 2.0, atOne), new AttackHit(2, 2.0, second)] : [new AttackHit(1, 2.0, atOne)];
        return HypotheticalBoard.Next(state, Hitting(hits));
    }

    private static bool Present(TurnState board, int x) => board.Live.Figures.Any(figure => figure.Role == FigureRole.Monster && figure.X == x);

    // ---- settling a monster's fate ----

    [Fact]
    public void A_monster_the_board_shows_dead_is_put_back_alive_where_it_stood_with_the_health_it_was_left()
    {
        var after = After(0.75);
        Assert.False(Present(after, 1));

        var alive = HypotheticalBoard.Settled(after, KeyAt(1), dead: false);

        Assert.Equal(3, alive.Live.Figures.Single(figure => figure.X == 1 && figure.Role == FigureRole.Monster).Health);
        Assert.Empty(alive.Casualties);
        Assert.Equal(0, alive.ActorIndex);
    }

    [Fact]
    public void A_monster_the_board_shows_alive_is_taken_off_it_when_settled_dead_and_the_others_keep_their_places()
    {
        var after = After(0.4);
        Assert.True(Present(after, 1));

        var dead = HypotheticalBoard.Settled(after, KeyAt(1), dead: true);

        Assert.Equal([0, 2], dead.Live.Figures.Select(figure => figure.X));
        Assert.Equal(0, dead.ActorIndex);
        Assert.False(dead.Casualties.ContainsKey(KeyAt(1)));
    }

    [Fact]
    public void Settling_a_monster_that_is_not_in_doubt_changes_nothing()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        Assert.Same(state, HypotheticalBoard.Settled(state, KeyAt(1), dead: true));
    }

    // ---- what knowing the outcome is worth ----

    [Fact]
    public void When_the_board_shows_it_dead_the_alive_board_counts_for_the_rest_of_the_chance()
    {
        var after = After(0.75);

        // Gone: the second half is worth 10 (against what is left). Alive: 4. It is alive a quarter of the time.
        var worth = SecondHalfOutcomes.Worth(after, board => Present(board, 1) ? 4.0 : 10.0);

        Assert.Equal(0.25 * (4.0 - 10.0), worth, precision: 9);
    }

    [Fact]
    public void When_the_board_shows_it_alive_the_dead_board_counts_for_its_chance()
    {
        var after = After(0.4);

        var worth = SecondHalfOutcomes.Worth(after, board => Present(board, 1) ? 4.0 : 10.0);

        Assert.Equal(0.4 * (10.0 - 4.0), worth, precision: 9);
    }

    [Theory]
    [InlineData(0.19)]
    [InlineData(0.81)]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void A_chance_outside_a_fifth_to_four_fifths_is_not_in_doubt(double chance)
    {
        var after = After(chance);

        Assert.Equal(0.0, SecondHalfOutcomes.Worth(after, _ => throw new InvalidOperationException("the second half was weighed")));
    }

    [Theory]
    [InlineData(0.2)]
    [InlineData(0.8)]
    public void A_fifth_and_four_fifths_are_in_doubt(double chance)
    {
        var after = After(chance);

        Assert.NotEqual(0.0, SecondHalfOutcomes.Worth(after, board => Present(board, 1) ? 4.0 : 10.0));
    }

    [Fact]
    public void Of_two_monsters_in_doubt_the_one_nearest_even_chances_is_settled()
    {
        var after = After(0.3, 0.45);

        // Only the monster at column 2 changes what the second half is worth, and it is the one nearest an even chance.
        var worth = SecondHalfOutcomes.Worth(after, board => Present(board, 2) ? 4.0 : 10.0);

        Assert.Equal(0.45 * (10.0 - 4.0), worth, precision: 9);
    }

    // ---- through the turn search ----

    private static ModifierCardKind Plain(int add) => new(new ModifierMath(ModifierOperation.Add, add), Rolling: false);

    private static ModifierCardKind Miss => new(new ModifierMath(ModifierOperation.Multiply, 0), Rolling: false);

    /// <summary>Half the draws hit: an Attack 3 does 3 or nothing, so it kills a monster of 3 health half the time.</summary>
    private static readonly ImmutableArray<DeckGroup> CoinFlip = [new(Plain(0), 1), new(Miss, 1)];

    /// <summary>Three draws in four hit.</summary>
    private static readonly ImmutableArray<DeckGroup> ThreeInFour = [new(Plain(0), 3), new(Miss, 1)];

    /// <summary>Every draw hits: the kill is certain.</summary>
    private static readonly ImmutableArray<DeckGroup> Always = [new(Plain(0), 1)];

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Attack 3 on top, a move below.</summary>
    private static readonly AbilityCard Strike = Card(StrikeId, Half("Attack", 3), Half("Move", 1));

    /// <summary>A move on top, Attack 3 below: with the Strike, a turn of an attack and then another.</summary>
    private static readonly AbilityCard Follow = Card(FollowId, Half("Move", 1), Half("Attack", 3));

    private static IEnumerable<BoardFigure> Monsters(LiveBoard board) => board.Figures.Where(figure => figure.Role == FigureRole.Monster);

    /// <summary>Each monster on the board would hit the knight for 3, and the reply says which does which part.</summary>
    private static MonsterReply ThreeEachByMonster(LiveBoard board) =>
        new(ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * Monsters(board).Count()))
        {
            ByMonster = Monsters(board).ToImmutableDictionary(MonsterReply.KeyOf, _ => ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0)),
        };

    /// <summary>The turn that plays the Strike's attack and then the Follow's, which is the one the two cards make with both halves attacking.</summary>
    private static TurnOption AttackThenAttack(ImmutableArray<DeckGroup> deck, bool twoOutcomes, params BoardFigure[] monsters)
    {
        var state = BoardSketch.State(Row, [Knight(), .. monsters]);
        return TurnSearch.Rank(state, Strike, Follow, deck, ThreeEachByMonster, commands: null, twoOutcomes: twoOutcomes)
            .First(option => option.Halves is [{ CardId: StrikeId, Slot: HalfSlot.Top, IsDefault: false }, { CardId: FollowId, Slot: HalfSlot.Bottom, IsDefault: false }]);
    }

    [Fact]
    public void Without_the_two_outcomes_a_turn_is_scored_as_it_was()
    {
        var turn = AttackThenAttack(CoinFlip, twoOutcomes: false, Ooze(1, 3));

        Assert.Equal(0.0, turn.Outcomes);
    }

    [Fact]
    public void A_second_half_that_needs_the_monster_alive_is_worth_less_than_the_likelier_board_says()
    {
        // Half the time the first attack kills the ooze, and then the second has nothing in reach; the board that stands has it alive.
        var plain = AttackThenAttack(CoinFlip, twoOutcomes: false, Ooze(1, 3));
        var weighed = AttackThenAttack(CoinFlip, twoOutcomes: true, Ooze(1, 3));

        Assert.True(weighed.Outcomes < 0, $"outcomes {weighed.Outcomes}");
        Assert.Equal(plain.Score + weighed.Outcomes, weighed.Score, precision: 9);
    }

    [Fact]
    public void A_second_half_that_can_finish_the_monster_is_worth_more_than_the_likelier_board_says()
    {
        // Three times in four the first attack kills the ooze, and the board shows it gone; a quarter of the time it lives and the second finishes it.
        var plain = AttackThenAttack(ThreeInFour, twoOutcomes: false, Ooze(1, 3));
        var weighed = AttackThenAttack(ThreeInFour, twoOutcomes: true, Ooze(1, 3));

        Assert.True(weighed.Outcomes > 0, $"outcomes {weighed.Outcomes}");
        Assert.Equal(plain.Score + weighed.Outcomes, weighed.Score, precision: 9);
    }

    [Fact]
    public void A_kill_that_is_certain_leaves_nothing_in_doubt()
    {
        var plain = AttackThenAttack(Always, twoOutcomes: false, Ooze(1, 3));
        var weighed = AttackThenAttack(Always, twoOutcomes: true, Ooze(1, 3));

        Assert.Equal(0.0, weighed.Outcomes);
        Assert.Equal(plain.Score, weighed.Score, precision: 9);
    }
}
