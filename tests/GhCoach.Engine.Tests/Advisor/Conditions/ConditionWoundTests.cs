using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>
/// What a Wound is worth (docs/phase-3-plan.md §3h, Step 3, and §3i, item 15): 1 damage at each of the monster's turns this round and for
/// the rounds after it is priced for, capped with Poison at its health; a monster left on 1 health that is yet to act dies before it acts;
/// and a heal that takes a Wound off one of the party saves the damage of the turns it has still to start. And Strengthen on yourself, which
/// gives the turn's later attacks advantage. How long a Wound is priced for is in <see cref="ConditionHorizonTests"/>.
/// </summary>
public sealed class ConditionWoundTests
{
    private const string Tank = "TankID";
    private const string MedicClass = "MedicID";

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    /// <summary>Nine hits and a miss.</summary>
    private static readonly ImmutableArray<DeckGroup> MostlyHits =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 9),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static BoardFigure Medic(int x = 1, params string[] conditions) =>
        BoardSketch.Player(MedicClass, x, 0, conditions) with { Health = 8, MaxHealth = 8 };

    /// <summary>An ally with its cards still to play, or with none left.</summary>
    private static BoardFigure Ally(int x = 6, bool hasTurn = true, params string[] conditions) =>
        BoardSketch.Player(Tank, x, 0, conditions) with { Health = 8, MaxHealth = 8, CardsPlayed = hasTurn ? [30, 31] : [] };

    private static BoardFigure Ooze(int health = 10, params string[] conditions) =>
        BoardSketch.Monster("OozeID", 3, 0, "enemy", conditions) with { Health = health, MaxHealth = 10 };

    private static string OozeKey => MonsterReply.KeyOf(Ooze());

    private static ImmutableDictionary<string, T> Of<T>(string key, T value) => ImmutableDictionary<string, T>.Empty.Add(key, value);

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>While the ooze is on the board, it makes one attack of <paramref name="damage"/> on the tank.</summary>
    private static Func<LiveBoard, MonsterReply> Brute(double damage) => board =>
    {
        var here = board.Figures.Any(figure => figure.Role == FigureRole.Monster && MonsterReply.KeyOf(figure) == OozeKey);
        var byMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty;
        var attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty;
        return new MonsterReply(Of(Tank, here ? damage : 0.0))
        {
            ByMonster = here ? byMonster.Add(OozeKey, Of(Tank, damage)) : byMonster,
            Attacks = here ? attacks.Add(OozeKey, Of(Tank, ImmutableDictionary<int, double>.Empty.Add(1, 1.0))) : attacks,
        };
    };

    private static CardHalf Half(string type, int? amount, string yaml) =>
        new([new Ability("A", type, amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static CardHalf Move => Half("Move", 1, "Move: 1\n");

    private static AbilityCard Card(int id, CardHalf top, CardHalf? bottom = null) =>
        new(id, MedicClass, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom ?? Move);

    private static AbilityCard WoundCard => Card(61, Half("Wound", null, "Wound: True\nRange: 5\nFilter: Enemy\n"));

    private static AbilityCard Attack(int amount, string extra = "") => Card(62, Half("Attack", amount, $"Attack: {amount}\nRange: 5\n{extra}"));

    private static AbilityCard HealCard => Card(63, Half("Heal", 2, "Heal: 2\nRange: 5\nFilter: [Self, Ally]\n"));

    /// <summary>The state with next round priced against <paramref name="next"/>.</summary>
    private static TurnState Ahead(Func<LiveBoard, MonsterReply> next, params BoardFigure[] figures)
    {
        var start = BoardSketch.State(Row, figures);
        return start.WithAhead(new RoundAhead(next, start.Live));
    }

    /// <summary>The state with the ooze having had its turn, and next round priced knowing it.</summary>
    private static TurnState HavingActed(Func<LiveBoard, MonsterReply> next, params BoardFigure[] figures)
    {
        var start = BoardSketch.State(Row, figures).WithActed([OozeKey]);
        return start.WithAhead(new RoundAhead(next, start.Live, acted: start.Acted));
    }

    /// <summary>The best way to play the card's own top half.</summary>
    private static TurnOption Top(TurnState state, AbilityCard card, Func<LiveBoard, MonsterReply> reply, ImmutableArray<DeckGroup> deck = default) =>
        GreedyTurn.RankHalf(state, card, HalfSlot.Top, deck.IsDefault ? [] : deck, reply).Single(option => !option.Halves[0].IsDefault);

    private static IEnumerable<int> TargetsOf(TurnOption turn) => turn.Halves[0].Play.Steps.OfType<TargetStep>().SelectMany(step => step.Targets);

    // ---- what it puts on figures ----

    [Fact]
    public void A_wound_ability_picks_its_target_like_any_condition()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze());

        var offered = LegalPlays.Of(state, CardEffects.Of(WoundCard.Top)).Select(play => Assert.IsType<TargetStep>(Assert.Single(play.Steps))).ToList();

        Assert.Equal([1], offered[0].Targets);
        Assert.Equal(["Wound"], offered[0].Inflicts);
    }

    [Fact]
    public void A_wound_on_an_attack_is_counted()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze());
        var half = CardEffects.Of(Attack(2, "Condition: Wound\n").Top);
        var play = LegalPlays.Of(state, half).First(candidate => candidate.Steps.OfType<TargetStep>().All(step => !step.Targets.IsEmpty));

        var value = PlayValues.Of(state, half, play, []);

        Assert.Equal([new ConditionPut(1, "Wound", false)], value.Inflicted);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_monster_wounded_already_or_immune_takes_no_wound()
    {
        var half = CardEffects.Of(WoundCard.Top);
        var wounded = BoardSketch.State(Row, Medic(), Ooze(10, "Wound"));
        var immune = BoardSketch.State(Row, Medic(), Ooze()).WithConditionRules(ConditionRules.None with { IsImmune = (_, condition) => condition == "Wound" });

        Assert.All(LegalPlays.Of(wounded, half), play => Assert.Empty(PlayValues.Of(wounded, half, play, []).Inflicted));
        Assert.All(LegalPlays.Of(immune, half), play => Assert.Empty(PlayValues.Of(immune, half, play, []).Inflicted));
    }

    // ---- its ticks ----

    [Fact]
    public void A_wound_on_a_monster_yet_to_act_ticks_this_round_and_the_rounds_after()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ooze(), Ally()), WoundCard, NothingComing);

        Assert.Equal(1 + Horizon.Cap, best.NextRound, precision: 9);
        Assert.Equal(1 + Horizon.Cap, best.Score, precision: 9);
        Assert.Equal(0.0, best.Damage);
    }

    [Fact]
    public void A_wound_on_a_monster_that_has_had_its_turn_ticks_the_rounds_after_only()
    {
        var best = Top(HavingActed(NothingComing, Medic(), Ooze(), Ally()), WoundCard, NothingComing);

        Assert.Equal(Horizon.Cap, best.NextRound, precision: 9);
    }

    [Fact]
    public void Wound_and_poison_together_never_count_for_more_than_the_health_left()
    {
        // The attack leaves 2: Poison would add 1 next round and the Wound 2, but there are only 2 to take.
        var card = Attack(2, "Conditions: [Poison, Wound]\n");

        var best = Top(Ahead(NothingComing, Medic(), Ooze(4), Ally(hasTurn: false)), card, NothingComing);

        Assert.Equal(2.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void With_next_round_not_priced_the_ticks_count_nothing()
    {
        var best = Top(BoardSketch.State(Row, Medic(), Ooze(), Ally()), WoundCard, NothingComing);

        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    // ---- dying first ----

    [Fact]
    public void A_wounded_monster_left_on_1_health_that_is_yet_to_act_dies_first_and_counts_as_killed()
    {
        var best = Top(Ahead(Brute(4), Medic(), Ooze(5), Ally()), Attack(4, "Condition: Wound\n"), Brute(4));

        Assert.Equal(1.0, best.Kills, precision: 9);
        Assert.Equal(0.0, best.Exposure, precision: 9);
        // Next round it is gone, which takes 4 off, and the tick that kills it takes its last health.
        Assert.Equal(5.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_wounded_monster_on_1_health_that_has_had_its_turn_dies_before_its_next()
    {
        var best = Top(HavingActed(Brute(4), Medic(), Ooze(5), Ally()), Attack(4, "Condition: Wound\n"), Brute(4));

        Assert.Equal(0.0, best.Kills, precision: 9);
        Assert.Equal(5.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_wounded_monster_on_2_health_that_is_yet_to_act_acts_once_and_dies_before_next_round()
    {
        var best = Top(Ahead(Brute(4), Medic(), Ooze(5), Ally()), Attack(3, "Condition: Wound\n"), Brute(4));

        Assert.Equal(0.0, best.Kills, precision: 9);
        Assert.Equal(4.0, best.Exposure, precision: 9);
        Assert.Equal(6.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_wounded_already_on_1_health_does_nothing_and_the_turn_gets_no_credit_for_it()
    {
        var best = Top(Ahead(Brute(4), Medic(), Ooze(1, "Wound"), Ally()), Card(64, Move), Brute(4));

        Assert.Equal(0.0, best.Exposure, precision: 9);
        Assert.Equal(0.0, best.Kills, precision: 9);
        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Bringing_a_wounded_monster_down_to_1_health_before_its_turn_counts_as_a_kill()
    {
        // It would have acted once and died before next round anyway, so next round gains nothing.
        var best = Top(Ahead(Brute(4), Medic(), Ooze(2, "Wound"), Ally()), Attack(1), Brute(4));

        Assert.Equal(1.0, best.Kills, precision: 9);
        Assert.Equal(0.0, best.Exposure, precision: 9);
        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_monster_likelier_dead_keeps_its_whole_chance_of_being_there()
    {
        // Nine times in ten the 10 kills it. The board takes it off, and the 1 health shown for it is not what it has when it lives.
        var best = Top(Ahead(Brute(4), Medic(), Ooze(10), Ally()), Attack(10, "Condition: Wound\n"), Brute(4), MostlyHits);

        Assert.Equal(0.4, best.Exposure, precision: 9);
    }

    // ---- a wound on the party ----

    [Fact]
    public void Healing_a_wounded_ally_saves_the_ticks_of_the_turns_it_has_still_to_start()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ally(2, true, "Wound")), HealCard, NothingComing);

        Assert.Equal([1], TargetsOf(best));
        Assert.Equal(2.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Healing_a_wounded_ally_that_has_had_its_turn_saves_next_rounds_tick()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ally(2, false, "Wound")), HealCard, NothingComing);

        Assert.Equal(1.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Healing_your_own_wound_saves_next_rounds_tick_since_this_turn_has_started()
    {
        var self = Card(65, Half("Heal", 2, "Heal: 2\nFilter: Self\n"));

        var best = Top(Ahead(NothingComing, Medic(1, "Wound"), Ally()), self, NothingComing);

        Assert.Equal(1.0, best.NextRound, precision: 9);
    }

    // ---- Strengthen on yourself ----

    private static CardHalf StrengthenSelf => Half("Strengthen", null, "Strengthen: True\nFilter: Self\n");

    [Fact]
    public void Strengthening_yourself_is_a_play_aimed_at_you()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze());

        var step = Assert.IsType<TargetStep>(Assert.Single(Assert.Single(LegalPlays.Of(state, CardEffects.Of(StrengthenSelf))).Steps));

        Assert.Equal([0], step.Targets);
        Assert.Equal(["Strengthen"], step.Inflicts);
    }

    [Fact]
    public void An_attack_after_strengthening_yourself_in_the_same_half_has_advantage()
    {
        var both = new CardHalf([.. StrengthenSelf.Abilities, new Ability("B", "Attack", 4, SongCards.Body("Attack: 4\nRange: 5\n"))], 0, [], YMapping.Empty);
        var state = BoardSketch.State(Row, Medic(), Ooze());
        var half = CardEffects.Of(both);
        var play = LegalPlays.Of(state, half).First(candidate => candidate.Steps.OfType<TargetStep>().All(step => !step.Targets.IsEmpty));

        var value = PlayValues.Of(state, half, play, CoinFlip);

        Assert.Equal([new ConditionPut(0, "Strengthen", true)], value.Inflicted);
        Assert.Equal(4.0, value.Damage, precision: 9);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void The_second_attack_of_a_turn_that_strengthened_first_has_advantage_and_the_search_plays_it_first()
    {
        var strengthens = Card(66, StrengthenSelf);
        var strikes = Card(67, Move, Half("Attack", 4, "Attack: 4\nRange: 5\n"));
        var state = BoardSketch.State(Row, Medic(), Ooze(), Ally());

        var best = TurnSearch.Rank(state, strengthens, strikes, CoinFlip, NothingComing)[0];

        Assert.Equal(4.0, best.Damage, precision: 9);
        Assert.Equal(66, best.Halves[0].CardId);
        Assert.StartsWith("strengthen", best.Halves[0].Steps[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Strengthening_an_ally_within_reach_is_counted()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(), Ally(2));
        var half = CardEffects.Of(Half("Strengthen", null, "Strengthen: True\nRange: 1\nTarget: -1\nFilter: Ally\n"));

        var play = LegalPlays.Of(state, half).First(one => one.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty));
        var value = PlayValues.Of(state, half, play, []);

        Assert.Equal(new ConditionPut(2, "Strengthen", true), Assert.Single(value.Inflicted));
        Assert.Empty(value.Unpriced);
    }
}
