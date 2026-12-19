using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>
/// A Wound or Poison lasts until it is cured, so it is priced until then, with a cap (docs/phase-3-plan.md §3i, Step 3, item 15): on a
/// character until its next long rest, on a summon and on a monster's Wound for <see cref="Horizon.Cap"/> rounds, never more than a
/// monster's health.
/// </summary>
public sealed class ConditionHorizonTests
{
    private const string Tank = "TankID";
    private const string MedicClass = "MedicID";
    private const string Hound = "HoundSummonID";

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static readonly RulesDatabase NoRules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty,
        AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
        MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
        Summons: ImmutableDictionary<string, HeroSummon>.Empty,
        Items: ImmutableDictionary<string, ItemCard>.Empty,
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty,
        Diagnostics: new ImportDiagnostics(0, []));

    private static BoardFigure Medic(int x = 1, params string[] conditions) =>
        BoardSketch.Player(MedicClass, x, 0, conditions) with { Health = 8, MaxHealth = 8 };

    /// <summary>An ally with its cards still to play, or with none left.</summary>
    private static BoardFigure Ally(bool hasTurn = false, params string[] conditions) =>
        BoardSketch.Player(Tank, 2, 0, conditions) with { Health = 8, MaxHealth = 8, CardsPlayed = hasTurn ? [30, 31] : [] };

    private static BoardFigure Pup(params string[] conditions) =>
        BoardSketch.Summon(Hound, 5) with { Health = 6, MaxHealth = 6, Conditions = [.. conditions] };

    private static BoardFigure Ooze(int health = 10, params string[] conditions) =>
        BoardSketch.Monster("OozeID", 3, 0, "enemy", conditions) with { Health = health, MaxHealth = 10 };

    private static LivePlayer Cards(int hand, int round = 0, bool longResting = false, string classId = Tank) =>
        new(classId, Health: 8, MaxHealth: 8, longResting, hand, round, DiscardCount: 0, LostCount: 0, ModifierDeck: null, ModifierDeckCount: 0);

    private static ImmutableDictionary<string, int> Rounds(int tank) => ImmutableDictionary<string, int>.Empty.Add(Tank, tank);

    private static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary><paramref name="attacks"/> attacks of 3 on the tank, from the ooze while it is on the board.</summary>
    private static Func<LiveBoard, MonsterReply> OnTheTank(double attacks) => board =>
    {
        var damage = ImmutableDictionary<string, double>.Empty.Add(Tank, 3 * attacks);
        var key = MonsterReply.KeyOf(Ooze());
        return new MonsterReply(damage)
        {
            ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty.Add(key, damage),
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty
                .Add(key, ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty.Add(Tank, ImmutableDictionary<int, double>.Empty.Add(1, attacks))),
        };
    };

    private static CardHalf Half(string type, int? amount, string yaml) =>
        new([new Ability("A", type, amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top) =>
        new(id, MedicClass, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, Half("Move", 1, "Move: 1\n"));

    private static AbilityCard HealCard => Card(63, Half("Heal", 2, "Heal: 2\nRange: 5\nFilter: [Self, Ally]\n"));

    private static AbilityCard WoundCard => Card(61, Half("Wound", null, "Wound: True\nRange: 5\nFilter: Enemy\n"));

    private static TurnState Ahead(TurnState start, Func<LiveBoard, MonsterReply> next) => start.WithAhead(new RoundAhead(next, start.Live, acted: start.Acted));

    private static TurnOption Top(TurnState state, AbilityCard card) =>
        GreedyTurn.RankHalf(state, card, HalfSlot.Top, [], NothingComing).Single(option => !option.Halves[0].IsDefault);

    // ---- how long a condition is priced for ----

    [Theory]
    [InlineData(6, 3)]
    [InlineData(2, 1)]
    [InlineData(1, 1)] // it rests next round: the wound ticks once more before the rest cures it
    [InlineData(0, 1)]
    [InlineData(20, 3)]
    public void A_character_keeps_a_wound_until_its_next_long_rest_capped(int hand, int rounds)
    {
        Assert.Equal(rounds, Horizon.Of(Cards(hand), choosing: false, cap: 3));
    }

    [Fact]
    public void A_character_resting_this_round_keeps_it_no_longer_since_the_rest_cures_it()
    {
        Assert.Equal(0, Horizon.Of(Cards(6, longResting: true), choosing: false));
    }

    [Theory]
    [InlineData(8, 0, 3)] // 8 in hand, 2 of them about to be played: 6 left
    [InlineData(6, 2, 3)] // the same 8 with the two chosen already
    [InlineData(4, 0, 1)]
    public void While_the_cards_are_chosen_the_two_about_to_be_played_do_not_count(int hand, int round, int rounds)
    {
        Assert.Equal(rounds, Horizon.Of(Cards(hand, round), choosing: true, cap: 3));
    }

    [Fact]
    public void Each_character_has_its_own_horizon_by_class()
    {
        var horizons = Horizon.OfCharacters([Cards(8), Cards(2, classId: MedicClass)], choosing: false);

        Assert.Equal((Horizon.Cap, 1), (horizons[Tank], horizons[MedicClass]));
    }

    [Fact]
    public void A_state_keeps_the_horizons_it_is_given_and_a_character_it_was_not_given_for_one_round()
    {
        var state = BoardSketch.State(Row, Medic(), Ally(), Pup()).WithHorizons(Rounds(3));

        Assert.Equal(1, state.RoundsKept(state.Live.Figures[0]));
        Assert.Equal(3, state.RoundsKept(state.Live.Figures[1]));
        Assert.Equal(Horizon.Cap, state.RoundsKept(state.Live.Figures[2]));
    }

    [Fact]
    public void The_horizons_come_from_the_cards_the_players_of_the_live_line_hold()
    {
        var start = BoardSketch.State(Row, Medic(), Ally());

        var lasting = TurnAdvisor.WithLasting(
            start, NoRules, [Cards(8), Cards(2, classId: MedicClass)], CommandRules.From(NoRules), NothingComing, null, [], 1);

        Assert.Equal(1, lasting.RoundsKept(lasting.Live.Figures[0]));
        Assert.Equal(Horizon.Cap, lasting.RoundsKept(lasting.Live.Figures[1]));
    }

    // ---- a wound on the party ----

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(3, 3.0)]
    [InlineData(0, 0.0)]
    public void A_wound_ticks_once_a_round_for_as_long_as_the_character_keeps_it(int rounds, double ticks)
    {
        var state = BoardSketch.State(Row, Medic(), Ally(hasTurn: false, "Wound")).WithHorizons(Rounds(rounds));

        Assert.Equal(ticks, SongPricing.WoundTicks(SongBoard.None, state, state.Live), precision: 9);
    }

    [Fact]
    public void A_wounded_summon_ticks_for_the_cap_and_once_more_if_it_has_a_turn_still_to_start()
    {
        var state = BoardSketch.State(Row, Medic(), Pup("Wound"));

        var ticks = SongPricing.WoundTicks(SongBoard.None, state, state.Live);

        Assert.InRange(ticks, Horizon.Cap, Horizon.Cap + 1);
    }

    [Fact]
    public void Curing_a_wound_is_worth_every_round_it_would_have_ticked()
    {
        var start = BoardSketch.State(Row, Medic(), Ally(hasTurn: false, "Wound")).WithHorizons(Rounds(3));

        var best = Top(Ahead(start, NothingComing), HealCard);

        Assert.Equal(3.0, best.NextRound, precision: 9);
    }

    // ---- poison on the party ----

    [Theory]
    [InlineData(1, 2.0)] // next round's two attacks
    [InlineData(3, 6.0)] // and the same in the two rounds after
    [InlineData(0, 0.0)] // it rests this round, which cures it
    public void Curing_poison_is_worth_each_rounds_attacks_for_as_long_as_it_would_have_lasted(int rounds, double worth)
    {
        var start = BoardSketch.State(Row, Medic(), Ally(hasTurn: false, "Poison"), Ooze(7)).WithHorizons(Rounds(rounds));

        var best = Top(Ahead(start, OnTheTank(2)), HealCard);

        Assert.Equal(worth, best.NextRound, precision: 9);
    }

    // ---- a wound on a monster (its ticks by turn are in ConditionWoundTests) ----

    [Fact]
    public void A_monsters_wound_is_never_worth_more_than_its_health()
    {
        var start = BoardSketch.State(Row, Medic(), Ooze(2), Ally());

        var best = Top(Ahead(start, NothingComing), WoundCard);

        Assert.Equal(2.0, best.NextRound, precision: 9);
    }
}
