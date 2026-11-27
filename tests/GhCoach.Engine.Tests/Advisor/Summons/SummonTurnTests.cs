using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>What a summon does on its own turn, as the game builds it from the summon's file (docs/phase-3-plan.md §3j, A1).</summary>
public sealed class SummonTurnTests
{
    private static HeroSummon Summon(string stats) =>
        CatalogueParser.ParseHeroSummon(Samples.Root($"""
            Parser: HeroSummon
            ID: BeastID
            LocKey: $Beast$
            Model: Beast
            Health: 6
            {stats}
            """));

    [Fact]
    public void A_melee_summon_moves_and_attacks_one_target_at_its_stats()
    {
        var turn = SummonTurn.Of(Summon("Move: 3\nAttack: 2\nRange: 1"));

        Assert.Equal((3, false), (turn.Move, turn.Flying));
        var attack = Assert.IsType<Engine.Advisor.CardEffect>(turn.Attack);
        Assert.Equal(("Attack", 2, null, 1), (attack.Type, attack.Amount, attack.Range, attack.Targets));
        Assert.Empty(turn.Specials);
        Assert.Empty(turn.NotCounted);
    }

    [Fact]
    public void Stats_written_with_enhancements_are_read_and_a_range_over_one_is_ranged()
    {
        var turn = SummonTurn.Of(Summon("""
            Move:
                Amount: 3
                Enhancements: 1
            Attack:
                Amount: 2
                Enhancements: 1
            Range:
                Amount: 4
                Enhancements: 1
            OnAttackCondition: Curse
            """));

        Assert.Equal(3, turn.Move);
        Assert.Equal((2, 4), (turn.Attack!.Amount, turn.Attack.Range));
        Assert.Equal(["Curse"], turn.Attack.SummonConditions);
    }

    [Fact]
    public void A_summons_pierce_goes_on_its_attack()
    {
        var turn = SummonTurn.Of(Summon("Move: 3\nAttack: 2\nRange: 1\nPierce: 2"));

        Assert.Equal(2, turn.Attack!.Pierce);
    }

    [Fact]
    public void A_flying_summon_flies()
    {
        var turn = SummonTurn.Of(Summon("Move: 3\nAttack: 2\nRange: 1\nFlying: True"));

        Assert.True(turn.Flying);
    }

    [Fact]
    public void A_summon_with_no_attack_or_no_move_makes_none_and_leaves_nothing_out()
    {
        var turn = SummonTurn.Of(Summon("Move: 0\nAttack: 0\nRange: 0"));

        Assert.Equal(0, turn.Move);
        Assert.Null(turn.Attack);
        Assert.Empty(turn.NotCounted);
    }

    [Fact]
    public void An_attack_the_summons_file_replaces_is_not_played_and_is_named()
    {
        var turn = SummonTurn.Of(Summon("""
            Move: 0
            Attack: 1
            Range: 1
            AttackOverride:
                ParentName: DefaultAttack
                MultiPassAttack: False
                SubAbilities:
                    AttackOverrideSubPush:
                        Push: 2
            """));

        Assert.Null(turn.Attack);
        Assert.Equal(["attack"], turn.NotCounted);
    }

    [Fact]
    public void A_move_the_summons_file_replaces_is_not_played_and_is_named()
    {
        var turn = SummonTurn.Of(Summon("""
            Move: 3
            Attack: 1
            Range: 1
            MoveOverride:
                ParentName: DefaultMove
                Jump: True
            """));

        Assert.Equal(0, turn.Move);
        Assert.NotNull(turn.Attack);
        Assert.Equal(["move"], turn.NotCounted);
    }

    [Fact]
    public void A_stat_worked_out_from_something_else_is_not_played_and_is_named()
    {
        var turn = SummonTurn.Of(Summon("""
            Move: 2
            Attack: -1
            Range: 1
            StatIsBasedOnX:
                Attack:
                    BasedOn: PercentageOfCurrentHP
                    Multiplier: 0.5
            """));

        Assert.Equal(2, turn.Move);
        Assert.Null(turn.Attack);
        Assert.Equal(["attack"], turn.NotCounted);
    }

    [Fact]
    public void A_special_ability_the_plays_can_price_is_played_after_the_attack_and_another_is_named()
    {
        var turn = SummonTurn.Of(Summon("""
            Move: 2
            Attack: 1
            Range: 3
            SpecialAbilities:
                AHeal:
                    Heal: 2
                    Range: 2
                    Filter: [Self,Ally]
                ALoot:
                    Loot: 1
            """));

        var heal = Assert.Single(turn.Specials);
        Assert.Equal(("Heal", 2, 2), (heal.Type, heal.Amount, heal.Range));
        Assert.Equal(["Loot"], turn.NotCounted);
    }
}

/// <summary>Every summon of the real export, read as a turn. Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class SummonTurnRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private RulesDatabase Db
    {
        get
        {
            Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
            return fixture.Database!;
        }
    }

    [Fact]
    public void Every_summon_plays_its_move_and_attack_or_names_what_it_leaves_out()
    {
        Assert.NotEmpty(Db.Summons);
        foreach (var (id, summon) in Db.Summons)
        {
            var turn = SummonTurn.Of(summon);
            var replaced = summon.Raw["MoveOverride"] is not null || summon.Raw["StatIsBasedOnX"] is not null || summon.Raw["AttackOverride"] is not null;
            if (summon.Move > 0 && !turn.NotCounted.Contains("move"))
                Assert.True(turn.Move == summon.Move, $"{id} moves {turn.Move}, not {summon.Move}");
            if (summon.Attack > 0 && !turn.NotCounted.Contains("attack"))
                Assert.True(turn.Attack?.Amount == summon.Attack, $"{id} attacks for {turn.Attack?.Amount}, not {summon.Attack}");
            if (!replaced)
                Assert.DoesNotContain("attack", turn.NotCounted);
            var specials = summon.Raw["SpecialAbilities"] is YMapping map ? map.Entries.Length : 0;
            Assert.True(turn.Specials.Length + turn.NotCounted.Count(name => name is not ("move" or "attack")) == specials, $"{id} loses a special ability");
        }
    }

    [Fact]
    public void The_bear_moves_3_and_attacks_for_2_next_to_it()
    {
        var turn = SummonTurn.Of(Db.Summons["BeastTyrantBearID"]);

        Assert.Equal((3, 2, null), (turn.Move, turn.Attack!.Amount, turn.Attack.Range));
    }

    [Fact]
    public void The_void_eater_attacks_for_2_at_range_2_and_curses()
    {
        var turn = SummonTurn.Of(Db.Summons["VoidEaterID"]);

        Assert.Equal((2, 2), (turn.Attack!.Amount, turn.Attack.Range));
        Assert.Contains("Curse", turn.Attack.SummonConditions);
    }
}
