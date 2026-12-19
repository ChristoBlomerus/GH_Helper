using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor.Bonuses;

/// <summary>
/// What the persistent bonuses a turn leaves on the board are worth over the rounds after it (docs/phase-4-plan.md §4g, G4): what each does a
/// round, for as many rounds as its uses last at the fires a round it gets, at most two (<c>Horizon.Cap</c>) and the rounds the scenario
/// still needs.
/// </summary>
public sealed class BonusWorthTests
{
    private const string Tamer = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";
    private const string Tank = "TankID";

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    /// <summary>Two rows, for a hex with figures on three sides of it: the odd row sits half a hex to the right.</summary>
    private static readonly BoardMap Rows = BoardSketch.Map("..........", "..........");

    private static CardEffect Effect(string yaml, int card = 499) =>
        CardEffects.Stamped(CardEffects.From(AbilityParser.Parse("TActive", SongCards.Body(yaml))), card);

    private static PersistentBonus Bonus(string yaml, int card = 499) => PersistentBonuses.Of(Effect(yaml, card))!;

    private static string BloodHunger(string tracker = "[1,0,1,0,1]") => $"""
        AddActiveBonus:
            Heal: 2
            Filter: Self
        Filter: Self
        ActiveBonus:
            Duration: Persistent
            Behaviour: DuringActionAbilityOnAttackAbilityFinished
            XPTracker: {tracker}
            IsAura: True
            Filter:
                HeroSummonClasses: [{Bear}]
            AuraFilter:
                HeroSummonClasses: [{Bear}]
        """;

    private const string Epidemic = """
        AddActiveBonus:
            CanUndo: False
            Poison: True
            Range: 1
            Target: -1
            Filter: [Enemy, Ally]
        ActiveBonus:
            Duration: Persistent
            Behaviour: EndActionAbility
            ValidAbilityType: Move
        """;

    private static BoardFigure Actor(int x = 0, int y = 0) => BoardSketch.Player(Tamer, x, y) with { Health = 10, MaxHealth = 10 };

    private static BoardFigure BearAt(int x, int health = 8) => BoardSketch.Summon(Bear, x) with { Health = health, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int y = 0, params string[] conditions) =>
        BoardSketch.Monster("OozeID", x, y, "enemy", conditions) with { Health = 9, MaxHealth = 9 };

    /// <summary>A character of the party with a turn still to come: a Poison on her costs what its attacks add.</summary>
    private static BoardFigure Ally(int x, int y, params string[] conditions) =>
        BoardSketch.Player(Tank, x, y, conditions) with { Health = 8, MaxHealth = 8, CardsPlayed = [30, 31] };

    /// <summary>A second ally of another class: the forecast tells figures of one class apart by class alone, so two of the same would share its attacks.</summary>
    private static BoardFigure OtherAlly(int x, int y) =>
        BoardSketch.Player("MedicID", x, y) with { Health = 8, MaxHealth = 8, CardsPlayed = [30, 31] };

    /// <summary>The Bear attacks <paramref name="bearAttacks"/> times a round and the character once, for 4.</summary>
    private static TurnState Start(BoardMap map, int roundsNeeded, double bearAttacks, params BoardFigure[] figures)
    {
        var state = BoardSketch.State(map, figures)
            .WithStamina(new StaminaPrice(6, 0, 4.8, roundsNeeded))
            .WithAttacks(figure => figure.Role == FigureRole.HeroSummon
                ? new AttackProfile(3, 3, 4) { PerTurn = bearAttacks }
                : figure.ClassId == Tamer ? new AttackProfile(4, 4, 5) { PerTurn = 1 } : default);
        return state.WithAhead(new RoundAhead(NothingComing, state.Live));
    }

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static Coming Forecast(TurnState state, params (string ClassId, double Damage)[] toParty) =>
        Coming.WeighedBy(MonsterReply.Total(toParty.ToImmutableDictionary(entry => entry.ClassId, entry => entry.Damage)), state.Live, null);

    // ---- a heal after the Bear's attacks ----

    [Fact]
    public void Blood_hunger_with_the_bear_taking_3_a_round_heals_2_a_round_for_the_two_rounds_priced()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger())]));

        Assert.Equal((Bear, "Heal", 2.0, 2.0), (note.ClassId, note.Effect, note.PerRound, note.Rounds));
        Assert.Equal(4.0, note.Worth, precision: 9);
    }

    [Fact]
    public void Blood_hunger_with_the_bear_taking_nothing_is_worth_nothing()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));

        Assert.Empty(BonusWorth.Of(state, Forecast(state), [Bonus(BloodHunger())]));
    }

    [Fact]
    public void A_heal_is_worth_no_more_than_the_damage_that_reaches_the_figure()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state, (Bear, 1.5)), [Bonus(BloodHunger())]));

        Assert.Equal(1.5, note.PerRound, precision: 9);
    }

    [Fact]
    public void A_bear_that_attacks_twice_a_round_uses_its_five_uses_up_in_two_and_a_half_rounds_and_heals_what_it_takes()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 2, Actor(), BearAt(1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger())]));

        Assert.Equal((3.0, 2.0), (note.PerRound, note.Rounds));
    }

    [Theory]
    [InlineData(5, 2.0)]
    [InlineData(1, 1.0)]
    [InlineData(0, 0.0)]
    public void The_rounds_are_no_more_than_the_scenario_still_needs(int roundsNeeded, double rounds)
    {
        var state = Start(Row, roundsNeeded, bearAttacks: 1, Actor(), BearAt(1));

        var notes = BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger())]);

        Assert.Equal(rounds, notes.Sum(note => note.Rounds), precision: 9);
    }

    [Fact]
    public void A_bonus_with_one_use_works_for_one_round()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger("[1]"))]));

        Assert.Equal(1.0, note.Rounds, precision: 9);
    }

    [Fact]
    public void A_bear_that_is_not_on_the_board_is_not_healed()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor());

        Assert.Empty(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger())]));
    }

    [Fact]
    public void A_bear_with_no_attack_to_make_fires_nothing()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 0, Actor(), BearAt(1));

        Assert.Empty(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [Bonus(BloodHunger())]));
    }

    // ---- a Poison after her Moves ----

    [Fact]
    public void Epidemic_with_two_enemies_and_one_ally_next_to_her_is_worth_two_poisons_less_one_a_round()
    {
        // She stands at (2,0); the oozes at (1,0) and (3,0) and the ally at (2,1) are next to her.
        var state = Start(Rows, roundsNeeded: 5, bearAttacks: 1, Actor(2, 0), Ooze(1), Ooze(3), Ally(2, 1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state), [Bonus(Epidemic, 300)]));

        // Each enemy: the 1.5 hits Poison adds (1 next round, half of another before the round ends, as the ally has a turn). The ally: 1 attack.
        Assert.Equal((Tamer, "Poison", 2.0, 2.0), (note.ClassId, note.Effect, note.PerRound, note.Rounds));
        Assert.Equal(4.0, note.Worth, precision: 9);
    }

    [Fact]
    public void Epidemic_is_worth_less_than_nothing_when_it_poisons_more_of_her_side_than_the_enemy()
    {
        var state = Start(Rows, roundsNeeded: 5, bearAttacks: 1, Actor(2, 0), Ooze(3), Ally(2, 1), OtherAlly(1, 1));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state), [Bonus(Epidemic, 300)]));

        Assert.Equal(-0.5, note.PerRound, precision: 9);
    }

    [Fact]
    public void Epidemic_costs_nothing_for_an_ally_who_is_poisoned_already_and_gains_nothing_on_an_enemy_who_is()
    {
        var state = Start(Rows, roundsNeeded: 5, bearAttacks: 1, Actor(2, 0), Ooze(1, 0, "Poison"), Ooze(3), Ally(2, 1, "Poison"));

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state), [Bonus(Epidemic, 300)]));

        Assert.Equal(1.5, note.PerRound, precision: 9);
    }

    [Fact]
    public void Epidemic_with_nobody_next_to_her_is_worth_nothing()
    {
        var state = Start(Rows, roundsNeeded: 5, bearAttacks: 1, Actor(2, 0), Ooze(8));

        Assert.Empty(BonusWorth.Of(state, Forecast(state), [Bonus(Epidemic, 300)]));
    }

    // ---- an ability at the start or end of each turn ----

    [Theory]
    [InlineData("StartTurnAbility")]
    [InlineData("EndTurnAbility")]
    public void A_heal_each_turn_is_worth_what_reaches_the_character_up_to_the_heal(string behaviour)
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));
        var bonus = Bonus($"AddActiveBonus:\n    Heal: 3\n    Filter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: {behaviour}\n    XPTracker: [1,0,1,0,1]\n", 143);

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state, (Tamer, 2)), [bonus]));

        Assert.Equal((2.0, 2.0), (note.PerRound, note.Rounds));
    }

    [Fact]
    public void An_attack_each_turn_is_worth_its_damage_when_a_foe_is_in_range_from_where_she_ends_and_nothing_when_none_is()
    {
        var bonus = Bonus("AddActiveBonus:\n    Attack: 2\n    Range: 5\nActiveBonus:\n    Duration: Persistent\n    Behaviour: EndTurnAbility\n    XPTracker: [1,0,1,0,1]\n", 54);
        var near = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), Ooze(4));
        var far = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), Ooze(9));

        var note = Assert.Single(BonusWorth.Of(near, Forecast(near), [bonus]));
        Assert.Equal((Tamer, "Attack", 2.0, 2.0), (note.ClassId, note.Effect, note.PerRound, note.Rounds));
        Assert.Empty(BonusWorth.Of(far, Forecast(far), [bonus]));
    }

    // ---- strength on her attacks ----

    [Fact]
    public void A_buff_of_1_with_four_uses_and_an_attack_a_round_is_worth_1_a_round_for_two_rounds()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor());
        var buff = Bonus("Attack: 1\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    XPTracker: [0,1,0,1]\n", 69);

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state), [buff]));

        Assert.Equal((Tamer, "Strength", 1.0, 2.0), (note.ClassId, note.Effect, note.PerRound, note.Rounds));
    }

    [Fact]
    public void A_buff_that_only_some_targets_get_counts_for_half_the_attacks()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor());
        var buff = Bonus("Attack: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    Filter:\n        TargetType: Enemy\n        TargetAdjacentAlliesOfTarget: \"<= 0\"\n    XPTracker: [0,1,0,1]\n", 88);

        var note = Assert.Single(BonusWorth.Of(state, Forecast(state), [buff]));

        Assert.Equal(1.0, note.PerRound, precision: 9);
    }

    [Fact]
    public void A_buff_for_a_character_with_no_attack_to_make_is_worth_nothing()
    {
        var state = BoardSketch.State(Row, Actor()).WithStamina(new StaminaPrice(6, 0, 4.8, 5)).WithAttacks(_ => default);
        var buff = Bonus("Attack: 1\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    XPTracker: [0,1,0,1]\n", 69);

        Assert.Empty(BonusWorth.Of(state, Forecast(state), [buff]));
    }

    [Fact]
    public void A_bonus_the_advisor_does_not_price_has_no_note()
    {
        var state = Start(Row, roundsNeeded: 5, bearAttacks: 1, Actor(), BearAt(1));
        var move = Bonus("Move: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffMove\n    XPTracker: [1,1,1,1]\n", 245);

        Assert.Empty(BonusWorth.Of(state, Forecast(state, (Bear, 3)), [move]));
    }
}
