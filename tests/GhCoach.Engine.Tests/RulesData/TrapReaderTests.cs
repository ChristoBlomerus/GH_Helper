using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>What a trap an ability lays does, as its card says (docs/phase-3-plan.md §3j, "Traps the cards lay").</summary>
public sealed class TrapReaderTests
{
    private static MonsterAbilityCard Card(string abilities) =>
        MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: 538\nInitiative: 14\nShuffle: False\nData:\n    Abilities:\n{abilities}").Root);

    /// <summary>The Archer card 538 as the export has it.</summary>
    private const string BearTrapCard = """
                Move1:
                    Move: -1
                Attack1:
                    Attack: -1
                    Filter: Enemy
                Trap1:
                    Trap:
                        TrapName: BearTrap
                        Damage: 3
                    SpawnDelay: 1.57
                    Range: 1
                    RangeIsBase: True
                    AnimOverload: LayTrap
                    Text: "$538$"
                    TextOnly: True
        """;

    [Fact]
    public void A_card_that_lays_a_trap_gives_its_name_and_damage()
    {
        var trap = Assert.Single(TrapReader.Of(Card(BearTrapCard).Abilities));

        Assert.Equal(("BearTrap", 3, 0), (trap.Name, trap.Damage, trap.AdjacentRange));
        Assert.Empty(trap.Conditions);
    }

    [Fact]
    public void An_ability_that_lays_no_trap_gives_none()
    {
        var abilities = Card(BearTrapCard).Abilities;

        Assert.Null(TrapReader.Of(abilities.First(ability => ability.Type == "Move")));
        Assert.Single(TrapReader.Of(abilities));
    }

    [Theory]
    [InlineData("Conditions: Poison", new[] { "Poison" })]
    [InlineData("Conditions: [Wound, Poison]", new[] { "Wound", "Poison" })]
    public void The_conditions_it_puts_on_the_figure_are_a_single_name_or_a_list(string line, string[] expected)
    {
        var card = Card($"""
                    Trap1:
                        Trap:
                            TrapName: PoisonMine
                            Damage: 2
                            {line}
                            AdjacentRange: 1
            """);

        var trap = Assert.Single(TrapReader.Of(card.Abilities));

        Assert.Equal(expected, trap.Conditions);
        Assert.Equal((2, 1), (trap.Damage, trap.AdjacentRange));
    }

    [Fact]
    public void A_trap_that_only_gives_a_condition_does_no_damage()
    {
        var card = Card("""
                    Trap1:
                        Trap:
                            TrapName: StunMine
                            Damage: 0
                            Conditions: Stun
            """);

        var trap = Assert.Single(TrapReader.Of(card.Abilities));

        Assert.Equal(0, trap.Damage);
        Assert.Equal(["Stun"], trap.Conditions);
    }
}

/// <summary>The real export's monster cards that lay traps. Skipped without GHCOACH_EXPORT_DIR.</summary>
public sealed class TrapReaderRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    [Theory]
    [InlineData(538, 3)]
    [InlineData(635, 4)]
    public void The_monster_cards_that_lay_a_bear_trap_say_how_much_it_does(int cardId, int damage)
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var trap = Assert.Single(TrapReader.Of(fixture.Database!.MonsterCards[cardId].Abilities));

        Assert.Equal(("BearTrap", damage), (trap.Name, trap.Damage));
    }
}
