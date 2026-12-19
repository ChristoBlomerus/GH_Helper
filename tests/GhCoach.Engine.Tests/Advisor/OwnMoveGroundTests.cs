using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// What a move of the acting figure's own does to it on the ground it goes through: the state it leaves, what the play is worth and the
/// words for it (docs/phase-3-completion-plan.md §3y, O2 to O4).
/// </summary>
public sealed class OwnMoveGroundTests
{
    private static readonly GroundRules Level6 = new(_ => false, TrapDamage: 7, HazardDamage: 4);

    // 1 round of a card costs 0.9 with these cards.
    private static readonly StaminaPrice Costs09 = new(Hand: 1, Discard: 2, TurnValue: 0.45, RoundsNeeded: 5);

    private static BoardMap Row(string row, params BoardTrap[] traps) => Map(row) with { Traps = [.. traps] };

    private static BoardFigure Knight(int health) => Player("KnightID", 0) with { Health = health, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 20) => Monster("OozeID", x) with { Health = health, MaxHealth = 20 };

    private static TurnState Start(BoardMap map, int health, params BoardFigure[] others) =>
        State(map, [Knight(health), .. others]).WithGround(Level6);

    private static MoveEnd EndAt(TurnState state, int amount, int x) =>
        Reach.Of(state, amount, jump: false, fly: false).Single(end => end.Hex == state.Board.HexOf(x, 0));

    private static ImmutableArray<CardEffect> MoveThenAttack(int move) => [Effect("Move", move), Effect("Attack", 2)];

    private static Play Ending(TurnState state, ImmutableArray<CardEffect> half, int x) =>
        LegalPlays.Of(state, half).First(play => play.EndHex == state.Board.HexOf(x, 0) && play.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty));

    private static PlayValue ValueOf(TurnState state, ImmutableArray<CardEffect> half, Play play) => PlayValues.Of(state, half, play, []);

    private static double Worth(TurnState state, PlayValue value) => GreedyTurn.Benefit(state, value, null, ImmutableDictionary<string, double>.Empty);

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    // ---- O2: the state a walk leaves ----

    [Fact]
    public void A_walk_through_a_trap_uses_it_up_lowers_the_health_and_leaves_the_figure_on_the_end()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), health: 8);

        var after = state.Walked(EndAt(state, 4, 3));

        Assert.Equal(5, after.Actor.Health);
        Assert.Equal(state.Board.HexOf(3, 0), after.ActorHex);
        Assert.Contains((2, 0), after.Live.SprungTraps);
    }

    [Fact]
    public void A_walk_that_would_take_all_the_health_leaves_it_as_it_was()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), health: 3);

        var after = state.Walked(EndAt(state, 4, 2));

        Assert.Equal(3, after.Actor.Health);
        Assert.Contains((2, 0), after.Live.SprungTraps);
    }

    [Fact]
    public void What_a_trap_puts_on_the_figure_stays_on_it()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 1, ["Poison"], 0)), health: 8);

        Assert.True(state.Walked(EndAt(state, 4, 3)).Actor.Has("Poison"));
    }

    [Fact]
    public void A_walk_that_enters_no_ground_changes_only_where_the_figure_stands()
    {
        var state = Start(Row("....."), health: 8);

        var after = state.Walked(EndAt(state, 4, 3));

        Assert.Equal((8, state.Board.HexOf(3, 0)), (after.Actor.Health, after.ActorHex));
        Assert.Empty(after.Live.SprungTraps);
    }

    [Fact]
    public void Two_moves_in_one_half_over_the_same_trap_set_it_off_once()
    {
        var state = Start(Row(".T....", new BoardTrap(1, 0, 3, [], 0)), health: 8);
        ImmutableArray<CardEffect> half = [Effect("Move", 3), Effect("Move", 3)];

        var play = LegalPlays.Of(state, half).First(candidate =>
            candidate.Steps.OfType<MoveStep>().Select(step => step.To).SequenceEqual([state.Board.HexOf(2, 0), state.Board.HexOf(0, 0)]));
        var value = ValueOf(state, half, play);

        Assert.Equal(3.0, value.GroundTaken, 9);
        Assert.Single(value.WalkSprung);
    }

    [Fact]
    public void After_a_trap_that_immobilizes_the_next_move_of_the_half_can_only_stay()
    {
        var state = Start(Row("..T...", new BoardTrap(2, 0, 1, ["Immobilize"], 0)), health: 8);
        ImmutableArray<CardEffect> half = [Effect("Move", 4), Effect("Move", 4)];

        var onTheTrap = LegalPlays.Of(state, half).Where(play => play.Steps.OfType<MoveStep>().First().To == state.Board.HexOf(2, 0)).ToList();

        Assert.NotEmpty(onTheTrap);
        Assert.All(onTheTrap, play => Assert.Equal(state.Board.HexOf(2, 0), play.EndHex));
    }

    [Fact]
    public void A_heal_after_a_trap_counts_the_health_the_trap_took()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 2, [], 0)), health: 7);
        ImmutableArray<CardEffect> half = [Effect("Move", 3), Effect("Heal", 2)];

        var play = LegalPlays.Of(state, half).First(candidate =>
            candidate.EndHex == state.Board.HexOf(3, 0) && candidate.Steps.OfType<TargetStep>().Any(step => step is { Type: "Heal", Targets.IsEmpty: false }));

        Assert.Equal(2.0, ValueOf(state, half, play).Healing, 9);
    }

    // ---- O3: the price ----

    [Fact]
    public void A_move_onto_a_trap_and_an_attack_is_worth_exactly_the_traps_damage_less_than_the_same_play_without_one()
    {
        var withTrap = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), 8, Ooze(3));
        var without = Start(Row("....."), 8, Ooze(3));
        var half = MoveThenAttack(2);

        var trapped = ValueOf(withTrap, half, Ending(withTrap, half, 2));
        var clear = ValueOf(without, half, Ending(without, half, 2));

        Assert.Equal(3.0, trapped.GroundTaken, 9);
        Assert.Equal(Worth(without, clear) - 3.0, Worth(withTrap, trapped), 9);
    }

    [Fact]
    public void On_3_health_a_trap_of_3_costs_a_card_and_no_health()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), 3, Ooze(3));
        var half = MoveThenAttack(2);

        var value = ValueOf(state, half, Ending(state, half, 2));

        Assert.Equal((0.0, 1), (value.GroundTaken, value.GroundCards));
    }

    [Fact]
    public void A_turn_that_pays_a_card_for_a_trap_is_scored_the_price_lower_and_loses_the_card()
    {
        var map = Row("..T..", new BoardTrap(2, 0, 3, [], 0));
        var free = Start(map, 3, Ooze(3));
        var priced = free.WithStamina(Costs09);
        var move = new AbilityCard(1, "KnightID", "$card$", "1", 10, CardPile.Discard, CardPile.Discard, Both(2, 2), Half("Move", 1));
        var filler = new AbilityCard(2, "KnightID", "$card$", "1", 20, CardPile.Discard, CardPile.Discard, Half("Move", 1), Half("Move", 1));

        TurnOption Crossing(TurnState state) =>
            GreedyTurn.Rank(state, move, filler, [], Nothing).First(turn => turn.GroundCards == 1 && turn.Damage > 0);

        Assert.Equal(Crossing(free).Score - 0.9, Crossing(priced).Score, 9);
        Assert.Equal(1, Crossing(priced).CardsLost);
        Assert.Equal(0.9, Crossing(priced).StaminaCost, 9);
    }

    [Fact]
    public void A_retaliate_after_a_trap_exhausts_a_character_the_trap_left_with_less_than_it_takes()
    {
        var retaliating = new MonsterDefences(_ => new MonsterDefence(0, [new Retaliation(3, 1)]));
        var map = Row("..T..", new BoardTrap(2, 0, 2, [], 0));
        var card = new AbilityCard(1, "KnightID", "$card$", "1", 10, CardPile.Discard, CardPile.Discard, Both(2, 9), Half("Move", 1));
        var filler = new AbilityCard(2, "KnightID", "$card$", "1", 20, CardPile.Discard, CardPile.Discard, Half("Move", 1), Half("Move", 1));

        TurnOption Crossing(BoardMap board) =>
            GreedyTurn.Rank(Start(board, 4, Ooze(3)).WithDefences(retaliating).WithStamina(Costs09), card, filler, [], Nothing)
                .First(turn => turn.Damage > 0);

        Assert.Equal(1.0, Crossing(map).ExhaustChance, 9);
        Assert.Equal(0.0, Crossing(Row(".....")).ExhaustChance, 9);
    }

    [Fact]
    public void A_summon_that_a_trap_kills_deals_nothing_after_the_move()
    {
        var map = Row("..T..", new BoardTrap(2, 0, 3, [], 0));
        var state = State(map, Summon("BearID", 0) with { Health = 2, MaxHealth = 6 }, Ooze(3)).WithGround(Level6);
        var half = MoveThenAttack(2);

        var value = ValueOf(state, half, Ending(state, half, 2));

        Assert.Equal(0.0, value.Damage, 9);
        Assert.Equal(2.0, value.GroundTaken, 9);
        Assert.Equal(0, value.GroundCards);
    }

    [Fact]
    public void A_trap_that_poisons_puts_poison_on_the_actor_and_the_board_it_leaves_shows_it()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 1, ["Poison"], 0)), 8, Ooze(3));
        var half = MoveThenAttack(2);

        var value = ValueOf(state, half, Ending(state, half, 2));
        var after = HypotheticalBoard.Next(state, value);

        Assert.Contains(value.Inflicted, put => put.OnParty && put.Figure == state.ActorIndex && put.Condition == "Poison");
        Assert.True(after.Actor.Has("Poison"));
    }

    [Fact]
    public void The_board_a_play_leaves_has_the_lowered_health_and_the_trap_gone()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), 8, Ooze(3));
        var half = MoveThenAttack(2);

        var after = HypotheticalBoard.Next(state, ValueOf(state, half, Ending(state, half, 2)));

        Assert.Equal(5, after.Actor.Health);
        Assert.Contains((2, 0), after.Live.SprungTraps);
    }

    // ---- O4: the words ----

    private static string Said(TurnState state, ImmutableArray<CardEffect> half, int endX)
    {
        var play = Ending(state, half, endX);
        return string.Join(" | ", GreedyTurn.Describe(state, play, ValueOf(state, half, play)));
    }

    [Fact]
    public void A_move_through_a_trap_says_what_it_does()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 3, [], 0)), 8, Ooze(3));

        Assert.Contains("move to (2,0) through a trap (3)", Said(state, MoveThenAttack(2), 2), StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_through_two_traps_and_through_hazardous_terrain_says_so()
    {
        var two = Start(Row(".TT..", new BoardTrap(1, 0, 3, [], 0), new BoardTrap(2, 0, 3, [], 0)), 8, Ooze(3));
        var hazard = Start(Row("..H.."), 8, Ooze(3));

        Assert.Contains("through 2 traps (6)", Said(two, MoveThenAttack(2), 2), StringComparison.Ordinal);
        Assert.Contains("through hazardous terrain (4)", Said(hazard, MoveThenAttack(2), 2), StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_that_would_take_all_the_health_says_it_costs_a_card()
    {
        var state = Start(Row("..T..", new BoardTrap(2, 0, 7, [], 0)), 7, Ooze(3));

        Assert.Contains("move to (2,0) through a trap (7), which costs a card: it would take all your health", Said(state, MoveThenAttack(2), 2), StringComparison.Ordinal);
    }

    [Fact]
    public void A_move_over_plain_floor_says_nothing_more()
    {
        var state = Start(Row("....."), 8, Ooze(3));

        var said = Said(state, MoveThenAttack(2), 2);

        Assert.Contains("move to (2,0) | ", said, StringComparison.Ordinal);
        Assert.DoesNotContain("through", said, StringComparison.Ordinal);
    }

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    /// <summary>A half that moves and then attacks.</summary>
    private static CardHalf Both(int move, int attack) =>
        new([new Ability("M", "Move", move, YMapping.Empty), new Ability("A", "Attack", attack, YMapping.Empty)], 0, [], YMapping.Empty);
}
