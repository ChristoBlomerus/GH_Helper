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
/// What a Poison or a Curse a turn puts on figures is worth (docs/phase-3-plan.md §3h, Step 1): Poison on a monster for the hits still to
/// come (0.5 this round while someone else has a turn, 1 next round), a curse for its share of the attacks the monster deck makes over this
/// round and the next, and Poison on your own side for the extra each attack on it then does.
/// </summary>
public sealed class ConditionTurnsTests
{
    private const string Tank = "TankID";
    private const string Boss = "BossID";
    private const int PoisonId = 41;
    private const int CurseId = 42;
    private const int StrikeId = 43;

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static readonly ConditionRules WithABoss = ConditionRules.None with { IsBoss = classId => classId == Boss };

    private static BoardFigure Medic(int x = 1) => BoardSketch.Player("MedicID", x) with { Health = 8, MaxHealth = 8 };

    /// <summary>An ally with its cards still to play, or with none left.</summary>
    private static BoardFigure Ally(int x, bool hasTurn = true) =>
        BoardSketch.Player(Tank, x) with { Health = 8, MaxHealth = 8, CardsPlayed = hasTurn ? [30, 31] : [] };

    private static BoardFigure Ooze(int x, int health = 10) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 10 };

    private static BoardFigure BossAt(int x) => BoardSketch.Monster(Boss, x) with { Health = 10, MaxHealth = 10 };

    private static CardHalf Half(string type, int? amount, string yaml) =>
        new([new Ability("A", type, amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "MedicID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    private static CardHalf Move => Half("Move", 1, "Move: 1\n");

    private static CardHalf Condition(string yaml, string type = "Poison") => Half(type, null, $"{yaml}Range: 5\nFilter: Enemy\n");

    private static CardHalf Attack(int amount, string extra = "") => Half("Attack", amount, $"Attack: {amount}\nRange: 5\n{extra}");

    private static AbilityCard Poisoner => Card(PoisonId, Condition("Poison: True\n"), Move);

    private static AbilityCard Curser(int targets = 1) => Card(CurseId, Condition($"Curse: True\nTarget: {targets}\n", "Curse"), Move);

    private static ImmutableDictionary<string, T> Of<T>(string key, T value) => ImmutableDictionary<string, T>.Empty.Add(key, value);

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>Each monster listed that is on the board makes its attacks on the tank, for its damage in all.</summary>
    private static Func<LiveBoard, MonsterReply> Hitting(params (BoardFigure Monster, double Damage, double Attacks)[] monsters) => board =>
    {
        var standing = board.Figures.Select(MonsterReply.KeyOf).ToHashSet();
        var here = monsters.Where(monster => standing.Contains(MonsterReply.KeyOf(monster.Monster))).ToList();
        return new MonsterReply(Of(Tank, here.Sum(monster => monster.Damage)))
        {
            ByMonster = here.ToImmutableDictionary(monster => MonsterReply.KeyOf(monster.Monster), monster => Of(Tank, monster.Damage)),
            Attacks = here.ToImmutableDictionary(
                monster => MonsterReply.KeyOf(monster.Monster),
                monster => Of(Tank, ImmutableDictionary<int, double>.Empty.Add(1, monster.Attacks))),
        };
    };

    /// <summary>The ooze at 3 makes <paramref name="attacks"/> attacks of 2 on the tank, each 1 stronger while the tank is poisoned.</summary>
    private static Func<LiveBoard, MonsterReply> OnTheTank(double attacks) => board =>
        Hitting((Ooze(3), (board.Figures.Single(figure => figure.ClassId == Tank).Has("Poison") ? 3.0 : 2.0) * attacks, attacks))(board);

    /// <summary>The state with next round priced against <paramref name="next"/>.</summary>
    private static TurnState Ahead(Func<LiveBoard, MonsterReply> next, params BoardFigure[] figures)
    {
        var start = BoardSketch.State(Row, figures);
        return start.WithAhead(new RoundAhead(next, start.Live));
    }

    /// <summary>The best way to play the card's own top half.</summary>
    private static TurnOption Top(TurnState state, AbilityCard card, Func<LiveBoard, MonsterReply> reply, ImmutableArray<DeckGroup> deck = default) =>
        GreedyTurn.RankHalf(state, card, HalfSlot.Top, deck.IsDefault ? [] : deck, reply).Single(option => !option.Halves[0].IsDefault);

    private static ImmutableArray<string> StepsOf(TurnOption turn) => [.. turn.Halves.SelectMany(half => half.Steps)];

    private static IEnumerable<int> TargetsOf(TurnHalf half) => half.Play.Steps.OfType<TargetStep>().SelectMany(step => step.Targets);

    // ---- Poison on a monster ----

    [Fact]
    public void Poison_on_a_monster_is_worth_the_hits_still_to_come()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ooze(3), Ally(6)), Poisoner, NothingComing);

        Assert.Equal(1.5, best.NextRound, precision: 9);
        Assert.Equal(1.5, best.Score, precision: 9);
        Assert.Equal(0.0, best.Damage);
    }

    [Fact]
    public void With_no_one_else_to_act_this_round_only_next_rounds_hit_counts()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ooze(3), Ally(6, hasTurn: false)), Poisoner, NothingComing);

        Assert.Equal(1.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Poison_never_counts_for_more_than_the_health_the_monster_has_left()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ooze(3, 1), Ally(6)), Poisoner, NothingComing);

        Assert.Equal(1.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Poison_goes_to_the_monster_with_the_health_to_make_use_of_it()
    {
        var best = Top(Ahead(NothingComing, Medic(), Ooze(3, 1), Ooze(4), Ally(6)), Poisoner, NothingComing);

        Assert.Equal([2], TargetsOf(best.Halves[0]));
    }

    [Fact]
    public void Poison_counts_for_the_chance_its_target_survives_the_turn()
    {
        // Half the time the attack takes all 10, and half the time nothing: the monster is left with 5 on the board, alive half the time.
        var card = Card(StrikeId, Attack(10, "Condition: Poison\n"), Move);

        var best = Top(Ahead(NothingComing, Medic(), Ooze(3), Ally(6)), card, NothingComing, CoinFlip);

        Assert.Equal(0.75, best.NextRound, precision: 9);
    }

    [Fact]
    public void Poison_on_a_target_the_attack_surely_kills_is_worth_nothing()
    {
        var card = Card(StrikeId, Attack(2, "Condition: Poison\n"), Move);

        var best = Top(Ahead(NothingComing, Medic(), Ooze(3, 2), Ally(6)), card, NothingComing);

        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void Nothing_after_the_turn_is_counted_when_next_round_is_not_priced()
    {
        var best = Top(BoardSketch.State(Row, Medic(), Ooze(3), Ally(6)), Poisoner, NothingComing);

        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void An_attack_later_in_the_turn_gets_poisons_1_and_the_search_plays_the_poison_first()
    {
        var striker = Card(StrikeId, Half("Attack", 1, "Attack: 1\n"), Attack(2));

        var best = TurnSearch.Rank(Ahead(NothingComing, Medic(), Ooze(3), Ally(6)), Poisoner, striker, [], NothingComing)[0];

        Assert.Equal(3.0, best.Damage, precision: 9);
        Assert.StartsWith("poison", StepsOf(best)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void The_second_half_attacks_the_monster_the_first_one_poisoned_whichever_it_chose()
    {
        // Cursing the boss is worth far more than cursing the ooze, so the first half picks the boss; the attack then has to follow it.
        var hexer = Card(PoisonId, Condition("Poison: True\nCondition: Curse\n"), Move);
        var striker = Card(StrikeId, Half("Attack", 1, "Attack: 1\n"), Attack(2));
        var reply = Hitting((Ooze(3), 2, 1), (BossAt(4), 10, 1));
        var state = Ahead(reply, Medic(), Ooze(3), BossAt(4), Ally(6)).WithConditionRules(WithABoss);

        var best = TurnSearch.Rank(state, hexer, striker, [], reply)[0];

        var poisoned = TargetsOf(best.Halves[0]).Single();
        Assert.Equal(2, poisoned);
        Assert.Equal([poisoned], TargetsOf(best.Halves[1]));
        Assert.Equal(3.0, best.Damage, precision: 9);
    }

    // ---- curses ----

    [Fact]
    public void A_curse_takes_its_share_of_the_attacks_to_come()
    {
        // One curse among 21 cards, drawn for 2 attacks over the two rounds: 1/21 of the 4 coming each round.
        var reply = Hitting((Ooze(3), 4, 1));

        var best = Top(Ahead(reply, Medic(), Ooze(3), Ally(6)), Curser(), reply);

        Assert.Equal(4 - (4.0 / 21), best.Exposure, precision: 9);
        Assert.Equal(4.0 / 21, best.NextRound, precision: 9);
        Assert.Equal(-4 + (8.0 / 21), best.Score, precision: 9);
    }

    [Fact]
    public void Two_curses_go_into_the_one_deck_the_monsters_share()
    {
        var reply = Hitting((Ooze(3), 4, 1), (Ooze(4), 4, 1));

        var best = Top(Ahead(reply, Medic(), Ooze(3), Ooze(4), Ally(6)), Curser(targets: 2), reply);

        Assert.Equal(8 - (16.0 / 22), best.Exposure, precision: 9);
        Assert.Equal(16.0 / 22, best.NextRound, precision: 9);
    }

    [Fact]
    public void With_more_attacks_to_come_than_cards_in_the_deck_a_curse_meets_one_of_them()
    {
        var reply = Hitting((Ooze(3), 30, 15));

        var best = Top(Ahead(reply, Medic(), Ooze(3), Ally(6)), Curser(), reply);

        Assert.Equal(29.0, best.Exposure, precision: 9);
        Assert.Equal(1.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_boss_draws_from_its_own_deck_so_cursing_it_touches_only_its_attacks()
    {
        var reply = Hitting((Ooze(3), 2, 1), (BossAt(4), 10, 1));
        var state = Ahead(reply, Medic(), Ooze(3), BossAt(4), Ally(6));

        var best = Top(state.WithConditionRules(WithABoss), Curser(), reply);
        var shared = Top(state, Curser(), reply);

        Assert.Equal([2], TargetsOf(best.Halves[0]));
        Assert.Equal(12 - (10.0 / 21), best.Exposure, precision: 9);
        Assert.Equal(12 - (12.0 / 21), shared.Exposure, precision: 9);
    }

    [Fact]
    public void A_curse_counts_without_a_next_round_for_this_rounds_attacks_alone()
    {
        var reply = Hitting((Ooze(3), 4, 1));

        var best = Top(BoardSketch.State(Row, Medic(), Ooze(3), Ally(6)), Curser(), reply);

        Assert.Equal(4 - (4.0 / 21), best.Exposure, precision: 9);
        Assert.Equal(0.0, best.NextRound, precision: 9);
    }

    [Fact]
    public void A_curse_on_a_monster_the_turn_surely_kills_is_worth_nothing()
    {
        var card = Card(StrikeId, Attack(10, "Condition: Curse\n"), Move);
        var reply = Hitting((Ooze(3, 2), 4, 1));

        var best = Top(Ahead(reply, Medic(), Ooze(3, 2), Ally(6)), card, reply);

        // Only the kill: the 4 it would have done next round.
        Assert.Equal(4.0, best.NextRound, precision: 9);
        Assert.Equal(0.0, best.Exposure, precision: 9);
    }

    // ---- Poison on your own side ----

    private const string PoisonBeside =
        "Condition: Poison\nSubAbilities:\n    Sub:\n        Poison: True\n        Range: 1\n        Target: -1\n        Filter: Ally\n        AllTargetsAdjacentToParentTarget: True\n";

    [Fact]
    public void Poison_on_an_ally_costs_the_extra_each_attack_on_it_then_does_this_round_and_next()
    {
        var card = Card(StrikeId, Attack(4, PoisonBeside), Move);

        var best = Top(Ahead(OnTheTank(2), Medic(2), Ooze(3), Ally(4)), card, OnTheTank(1));

        // This round the tank takes 3 for 2. Next round's two attacks do 2 more, against 1.5 for the ooze's Poison.
        Assert.Equal(3.0, best.Exposure, precision: 9);
        Assert.Equal(1.5 - 2.0, best.NextRound, precision: 9);
        Assert.Equal(4 - 3 + 1.5 - 2.0, best.Score, precision: 9);
    }

    [Fact]
    public void An_area_that_poisons_is_placed_to_spare_the_ally_when_it_can()
    {
        var card = Card(StrikeId, Attack(2, "AreaEffect: \"0,0,R|2,0,R\"\nSubAbilities:\n    Sub:\n        Poison: True\n        Filter: [Enemy, Ally]\n"), Move);

        // The ally is on the near side of the ooze, where the first placement offered catches it. Nothing comes this round, so only what
        // Poison costs next round can tell the placements apart.
        var state = Ahead(OnTheTank(1), Medic(0), Ooze(3), Ally(2));
        var offered = LegalPlays.Of(state, CardEffects.Of(card.Top)).Select(play => play.Steps.OfType<TargetStep>().Single()).First(step => !step.Targets.IsEmpty);
        Assert.Equal([2], offered.PoisonsFriends);

        var best = Top(state, card, NothingComing);

        var attack = best.Halves[0].Play.Steps.OfType<TargetStep>().Single();
        Assert.Equal([1], attack.Targets);
        Assert.Empty(attack.PoisonsFriends);
    }
}
