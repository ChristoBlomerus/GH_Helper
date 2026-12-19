using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// A persistent bonus in the turn (docs/phase-4-plan.md §4g, G5 and G6): a buff written as an attack strikes no one, a bonus the advisor
/// prices is no longer listed as not priced, a turn that leaves one up carries what it is worth after it, and the words say so.
/// </summary>
public sealed class BonusWiringTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string Tamer = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";

    private static readonly BoardMap Row = BoardSketch.Map("..........");

    private const string PlainBuff = "Attack: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    XPTracker: [0,1,0,1]\n";

    private const string Hunger = $"AddActiveBonus:\n    Heal: 2\n    Filter: Self\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: DuringActionAbilityOnAttackAbilityFinished\n    XPTracker: [1,0,1,0,1]\n    IsAura: True\n    Filter:\n        HeroSummonClasses: [{Bear}]\n    AuraFilter:\n        HeroSummonClasses: [{Bear}]\n";

    /// <summary>A half with one ability, whose number is read from its body as the export's parser reads it.</summary>
    private static CardHalf Half(string type, string yaml) =>
        new([new Ability("TActive", type, AbilityParser.Parse("TActive", SongCards.Body(yaml)).Amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardPile pile = CardPile.Discard) =>
        new(id, Tamer, "$card$", "1", 10 * id, pile, CardPile.Discard, top, Half("Move", "Move: 1\n"));

    private static BoardFigure Actor(int x = 0) => BoardSketch.Player(Tamer, x, 0) with { Health = 10, MaxHealth = 10 };

    private static BoardFigure BearAt(int x) => BoardSketch.Summon(Bear, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x) => BoardSketch.Monster("OozeID", x, 0) with { Health = 9, MaxHealth = 9 };

    private static TurnState Start(params BoardFigure[] figures) =>
        BoardSketch.State(Row, figures)
            .WithStamina(new StaminaPrice(2, 0, 4.8, 5))
            .WithAttacks(figure => figure.Role == FigureRole.HeroSummon ? new AttackProfile(3, 3, 4) { PerTurn = 1 } : new AttackProfile(4, 4, 5) { PerTurn = 1 });

    private static PlayValue Played(TurnState state, ImmutableArray<CardEffect> half)
    {
        var play = Assert.Single(LegalPlays.Of(state, half));
        return PlayValues.Of(state, half, play, []);
    }

    // ---- a buff is no attack and no move ----

    [Fact]
    public void A_buff_written_as_an_attack_strikes_no_one_and_is_kept_as_a_bonus()
    {
        var state = BoardSketch.State(Row, Actor(), Ooze(1));
        ImmutableArray<CardEffect> half = CardEffects.Of(Half("Attack", PlainBuff));

        var value = Played(state, half);

        Assert.Empty(value.Hits);
        Assert.Equal(0.0, value.Damage);
        Assert.Equal(BonusKind.AttackBuff, Assert.Single(value.Bonuses).Kind);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_buff_written_as_a_move_moves_no_one_and_is_named_as_not_priced()
    {
        var state = BoardSketch.State(Row, Actor(2));
        ImmutableArray<CardEffect> half = CardEffects.Of(Half("Move", "Move: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffMove\n    XPTracker: [1,1,1,1]\n"));

        var play = Assert.Single(LegalPlays.Of(state, half));
        var value = PlayValues.Of(state, half, play, []);

        Assert.Equal(state.ActorHex, play.EndHex);
        Assert.Empty(value.Bonuses);
        Assert.Equal(["BuffMove"], value.Unpriced);
    }

    [Fact]
    public void A_bonus_of_one_round_is_played_as_printed()
    {
        var state = BoardSketch.State(Row, Actor(), Ooze(1));
        ImmutableArray<CardEffect> half = CardEffects.Of(Half("Attack", "Attack: 2\nFilter: Self\nActiveBonus:\n    Duration: Round\n    Behaviour: BuffAttack\n"));

        Assert.Empty(PlayValues.Of(state, half, LegalPlays.Of(state, half)[0], []).Bonuses);
    }

    // ---- not priced, or priced ----

    [Fact]
    public void A_bonus_the_advisor_prices_is_no_longer_listed_as_not_priced()
    {
        var state = BoardSketch.State(Row, Actor(), BearAt(1));

        var value = Played(state, CardEffects.Of(Half("AddActiveBonus", Hunger)));

        Assert.Empty(value.Unpriced);
        Assert.Equal(BonusKind.AfterAttack, Assert.Single(value.Bonuses).Kind);
    }

    [Fact]
    public void A_bonus_it_has_no_price_for_is_still_listed_as_an_active_bonus()
    {
        var state = BoardSketch.State(Row, Actor(), BearAt(1));

        var value = Played(state, CardEffects.Of(Half("AddActiveBonus", "AddActiveBonus:\n    RecoverDiscardedCards: 1\nActiveBonus:\n    Duration: Persistent\n    Behaviour: EndTurnAbility\n    XPTracker: [0,1,0,1]\n")));

        Assert.Equal(["AddActiveBonus"], value.Unpriced);
        Assert.Empty(value.Bonuses);
    }

    [Fact]
    public void The_cards_tile_does_not_count_a_buff_as_the_damage_it_is_printed_as()
    {
        var card = Card(61, Half("Attack", PlainBuff));

        var top = CardValues.Of(card, [], 5, 0).Top;

        Assert.Equal(0.0, top.Damage);
        Assert.Equal(["BuffAttack"], top.Unpriced);
    }

    // ---- the turn ----

    [Fact]
    public void A_turn_that_leaves_blood_hunger_up_carries_what_it_is_worth_after_the_turn_and_is_charged_for_its_card()
    {
        var state = Start(Actor(), BearAt(1), Ooze(4));
        var card = Card(499, Half("AddActiveBonus", Hunger), CardPile.Lost);

        var option = GreedyTurn.RankHalf(state, card, HalfSlot.Top, [], _ => ImmutableDictionary<string, double>.Empty.Add(Bear, 3)).First(one => !one.Halves[0].IsDefault);

        var note = Assert.Single(option.BonusNotes);
        Assert.Equal(4.0, note.Worth, precision: 9);
        Assert.True(option.NextRound >= note.Worth);
        Assert.Empty(option.Unpriced);
        Assert.True(option.StaminaCost > 0, "a card the half loses is charged once the half is priced");
    }

    [Fact]
    public void The_real_blood_hunger_and_epidemic_are_priced_and_say_so()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var rules = fixture.Database!;
        var hunger = rules.AbilityCards[499];
        var state = Start(Actor(), BearAt(1), Ooze(4));

        var option = GreedyTurn.RankHalf(state, hunger, HalfSlot.Top, [], _ => ImmutableDictionary<string, double>.Empty.Add(Bear, 3)).First(one => !one.Halves[0].IsDefault);

        Assert.Empty(option.Unpriced);
        var line = Assert.Single(PlayText.BonusLines(rules, option.BonusNotes));
        Assert.Equal("Blood Hunger: the Beast Tyrant's Bear heals about 2 a round for 2 rounds (+4).", line);

        var epidemic = rules.AbilityCards[300];
        var played = Played(Start(Actor(2), Ooze(1), Ooze(3)), CardEffects.Of(epidemic.Bottom, 300));
        Assert.Empty(played.Unpriced);
        Assert.Equal(BonusKind.AfterAction, Assert.Single(played.Bonuses).Kind);
    }
}
