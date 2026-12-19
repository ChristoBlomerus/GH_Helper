using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.Advisor.Songs;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Bonuses;

/// <summary>
/// What a card half leaves on the board for more than a round, read from the export (docs/phase-4-plan.md §4g, G3): what fires it, how many
/// uses it has, whom it covers and what it plays; and that a buff written as an attack or a move is no attack and no move.
/// </summary>
public sealed class PersistentBonusesTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string BloodHunger = """
        AddActiveBonus:
            Heal: 2
            Filter: Self
        Filter: Self
        ActiveBonus:
            Duration: Persistent
            Behaviour: DuringActionAbilityOnAttackAbilityFinished
            XPTracker: [1,0,1,0,1]
            IsAura: True
            Filter:
                HeroSummonClasses: [BeastTyrantBearID]
            AuraFilter:
                HeroSummonClasses: [BeastTyrantBearID]
            AuraTargeting: All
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

    private const string PlainBuff = """
        Attack: 1
        Filter: Self
        ActiveBonus:
            Duration: Persistent
            Behaviour: BuffAttack
            XPTracker: [0,1,0,1]
        """;

    private static CardEffect Effect(string yaml, int card = 499) =>
        CardEffects.Stamped(CardEffects.From(AbilityParser.Parse("TActive", SongCards.Body(yaml))), card);

    // ---- what fires it and what it plays ----

    [Fact]
    public void Blood_hunger_heals_the_bear_after_its_attacks_five_times()
    {
        var bonus = PersistentBonuses.Of(Effect(BloodHunger));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.AfterAttack, bonus.Kind);
        Assert.Equal(5, bonus.Uses);
        Assert.Equal(BonusCover.Summons, bonus.Covers);
        Assert.Equal(["BeastTyrantBearID"], bonus.SummonClasses);
        Assert.Equal("Heal", bonus.Fires!.Type);
        Assert.Equal(2, bonus.Fires.Amount);
        Assert.Equal(["Self"], bonus.Fires.Filter);
        Assert.Equal(499, bonus.CardId);
        Assert.True(bonus.IsPriced);
    }

    [Fact]
    public void Epidemic_poisons_everyone_next_to_her_after_each_move_with_no_limit_on_uses()
    {
        var bonus = PersistentBonuses.Of(Effect(Epidemic, 300));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.AfterAction, bonus.Kind);
        Assert.Equal("Move", bonus.ActionType);
        Assert.Equal(0, bonus.Uses);
        Assert.Equal(BonusCover.Self, bonus.Covers);
        Assert.Equal("Poison", bonus.Fires!.Type);
        Assert.Equal(1, bonus.Fires.Range);
        Assert.Equal(["Enemy", "Ally"], bonus.Fires.Filter);
        Assert.True(bonus.IsPriced);
    }

    [Theory]
    [InlineData("StartTurnAbility", BonusKind.StartOfTurn)]
    [InlineData("EndTurnAbility", BonusKind.EndOfTurn)]
    public void An_ability_at_the_start_or_end_of_each_turn_is_read_with_the_ability_it_plays(string behaviour, BonusKind kind)
    {
        var bonus = PersistentBonuses.Of(Effect($"AddActiveBonus:\n    Heal: 3\n    Filter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: {behaviour}\n    XPTracker: [1,0,1,0,1]\n"));

        Assert.NotNull(bonus);
        Assert.Equal(kind, bonus.Kind);
        Assert.Equal(5, bonus.Uses);
        Assert.True(bonus.IsPriced);
    }

    [Fact]
    public void An_ability_the_advisor_has_no_price_for_is_read_but_not_priced()
    {
        var bonus = PersistentBonuses.Of(Effect("AddActiveBonus:\n    RecoverDiscardedCards: 1\n    Range: 3\nActiveBonus:\n    Duration: Persistent\n    Behaviour: EndTurnAbility\n    XPTracker: [0,1,0,1]\n"));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.EndOfTurn, bonus.Kind);
        Assert.False(bonus.IsPriced);
    }

    // ---- a buff written as an attack or a move ----

    [Fact]
    public void A_buff_written_as_an_attack_adds_its_strength_for_the_uses_its_tracker_has()
    {
        var bonus = PersistentBonuses.Of(Effect(PlainBuff, 69));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.AttackBuff, bonus.Kind);
        Assert.Equal((1, 4, BonusCover.Self, false), (bonus.Amount, bonus.Uses, bonus.Covers, bonus.Conditional));
        Assert.True(bonus.IsPriced);
    }

    [Fact]
    public void A_buff_for_targets_with_no_adjacent_ally_is_conditional()
    {
        var bonus = PersistentBonuses.Of(Effect("Attack: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    Filter:\n        TargetType: Enemy\n        TargetAdjacentAlliesOfTarget: \"<= 0\"\n    XPTracker: [0,1,0,1]\n", 88));

        Assert.NotNull(bonus);
        Assert.True(bonus.Conditional);
        Assert.True(bonus.IsPriced);
    }

    [Fact]
    public void A_buff_that_also_gives_advantage_is_read_but_not_priced()
    {
        var bonus = PersistentBonuses.Of(Effect("Attack: 2\nFilter: Self\nAttackHasAdvantage: True\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    XPTracker: [1,1]\n"));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.AttackBuff, bonus.Kind);
        Assert.False(bonus.IsPriced);
        Assert.Equal("BuffAttack", PersistentBonuses.UnpricedName(bonus, "Attack"));
    }

    [Fact]
    public void A_buff_for_allies_is_read_but_not_priced()
    {
        var bonus = PersistentBonuses.Of(Effect("Attack: 1\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffAttack\n    IsAura: True\n    AuraFilter: [Self, Ally]\n    XPTracker: [1,1]\n"));

        Assert.NotNull(bonus);
        Assert.Equal(BonusCover.Allies, bonus.Covers);
        Assert.False(bonus.IsPriced);
    }

    [Fact]
    public void A_buff_written_as_a_move_is_read_but_not_priced()
    {
        var bonus = PersistentBonuses.Of(Effect("Move: 2\nFilter: Self\nActiveBonus:\n    Duration: Persistent\n    Behaviour: BuffMove\n    XPTracker: [1,1,1,1]\n"));

        Assert.NotNull(bonus);
        Assert.Equal(BonusKind.MoveBuff, bonus.Kind);
        Assert.False(bonus.IsPriced);
        Assert.Equal("BuffMove", PersistentBonuses.UnpricedName(bonus, "Move"));
    }

    [Fact]
    public void An_unpriced_ability_bonus_is_named_by_the_type_it_is_printed_as()
    {
        var bonus = PersistentBonuses.Of(Effect("AddActiveBonus:\n    RecoverDiscardedCards: 1\nActiveBonus:\n    Duration: Persistent\n    Behaviour: EndTurnAbility\n"));

        Assert.Equal("AddActiveBonus", PersistentBonuses.UnpricedName(bonus!, "AddActiveBonus"));
    }

    // ---- what is not read ----

    [Fact]
    public void A_bonus_of_one_round_is_left_as_printed()
    {
        var round = Effect("Attack: 1\nFilter: Self\nActiveBonus:\n    Duration: Round\n    Behaviour: BuffAttack\n");

        Assert.Null(PersistentBonuses.Of(round));
        Assert.False(PersistentBonuses.IsBonus(round));
    }

    [Fact]
    public void An_attack_a_move_and_a_bonus_with_a_behaviour_that_is_not_read_are_not_bonuses()
    {
        Assert.Null(PersistentBonuses.Of(Effect("Attack: 3\nRange: 2\n")));
        Assert.Null(PersistentBonuses.Of(Effect("Move: 3\n")));
        Assert.Null(PersistentBonuses.Of(Effect("AddActiveBonus:\n    Heal: 2\nActiveBonus:\n    Duration: Persistent\n    Behaviour: DuringActionAbilityOnDeath\n    XPTracker: [1,1,1]\n")));
    }

    [Fact]
    public void A_song_is_not_a_bonus_here()
    {
        var song = Effect("Filter: Self\nSong:\n    Filter: Ally\n    SongEffect:\n        Heal: 1\nPlaySong: True\nActiveBonus:\n    Duration: Persistent\n    Behaviour: StartTurnAbility\n");

        Assert.Null(PersistentBonuses.Of(song));
    }

    [Fact]
    public void A_bonus_is_told_in_a_few_words()
    {
        Assert.Equal("keep up: heal 2 after each attack, 5 times", PersistentBonuses.Words(PersistentBonuses.Of(Effect(BloodHunger))!));
        Assert.Equal("keep up: poison after each move", PersistentBonuses.Words(PersistentBonuses.Of(Effect(Epidemic, 300))!));
        Assert.Equal("keep up: +1 on your attacks, 4 times", PersistentBonuses.Words(PersistentBonuses.Of(Effect(PlainBuff, 69))!));
    }

    // ---- the export ----

    [Fact]
    public void The_real_blood_hunger_epidemic_and_single_out_read_as_the_plan_says()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        PersistentBonus? Of(int id, bool top) =>
            CardEffects.Leaves(CardEffects.Of(top ? fixture.Database!.AbilityCards[id].Top : fixture.Database!.AbilityCards[id].Bottom, id)).Select(PersistentBonuses.Of).FirstOrDefault(found => found is not null);

        var hunger = Of(499, top: true);
        Assert.Equal((BonusKind.AfterAttack, 5, true), (hunger!.Kind, hunger.Uses, hunger.IsPriced));
        Assert.Equal(("Heal", 2), (hunger.Fires!.Type, hunger.Fires.Amount));

        var epidemic = Of(300, top: false);
        Assert.Equal((BonusKind.AfterAction, 0, "Move", true), (epidemic!.Kind, epidemic.Uses, epidemic.ActionType, epidemic.IsPriced));
        Assert.Equal("Poison", epidemic.Fires!.Type);

        var singleOut = Of(88, top: false);
        Assert.Equal((BonusKind.AttackBuff, 2, 4, true), (singleOut!.Kind, singleOut.Amount, singleOut.Uses, singleOut.Conditional));
    }

    [Fact]
    public void The_bonuses_of_one_round_in_the_real_export_are_left_as_printed()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        foreach (var id in new[] { 26, 40, 58 })
        {
            var card = fixture.Database!.AbilityCards[id];
            Assert.DoesNotContain(CardEffects.Leaves(CardEffects.Of(card.Top, id).Concat(CardEffects.Of(card.Bottom, id))), PersistentBonuses.IsBonus);
        }
    }
}
