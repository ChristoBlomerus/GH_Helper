using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What using elements does to a card half (docs/phase-3-completion-plan.md §3o, E1).</summary>
public sealed class ConsumedEffectsTests
{
    private const string Attack = """
        TAttack:
            Attack:
                Amount: 3
        """;

    /// <summary>A card whose top half has these abilities and this one consume.</summary>
    private static CardHalf Half(string abilities, string consume) =>
        AbilityCardParser.Parse(Samples.Root(
            "Parser: AbilityCard\nName: $ABILITY_CARD_Spark$\nCharacter: KnightID\nID: 906\nLevel: 1\nInitiative: 20\nDiscard: [Discard, Discard]\n"
            + "Data:\n    Top:\n        Abilities:\n" + Indent(abilities, 12)
            + "        Consumes:\n            TCAir:\n                Elements: Air\n" + Indent(consume, 16))).Top;

    private static string Indent(string block, int by) =>
        string.Concat(Samples.Lf(block).Split('\n').Select(line => new string(' ', by) + line + "\n"));

    private static ConsumedHalf Consumed(string abilities, string consume)
    {
        var half = Half(abilities, consume);
        return ConsumedEffects.Apply(CardEffects.Of(half), Assert.Single(half.Consumes));
    }

    [Fact]
    public void A_change_adds_to_the_ability_it_names_and_to_no_other()
    {
        var consumed = Consumed(
            Attack + "\nTMove:\n    Move: 2",
            """
            AbilityOverrides:
                Buff:
                    ParentName: TAttack
                    Attack:
                        Amount: 1
                        Pierce: 1
            """);

        Assert.Equal((4, 1), (consumed.Effects[0].Amount, consumed.Effects[0].Pierce));
        Assert.Equal(2, consumed.Effects[1].Amount);
        Assert.Equal(["TAttack"], consumed.Changed);
        Assert.Equal(["+1 attack", "Pierce 1"], consumed.Changes);
        Assert.Empty(consumed.NotModelled);
    }

    [Fact]
    public void Strength_adds_to_the_amount_and_a_push_under_the_change_is_the_attacks_push()
    {
        var consumed = Consumed(
            Attack,
            """
            AbilityOverrides:
                Buff:
                    ParentName: TAttack
                    Strength: 1
                    SubAbilities:
                        Sub:
                            Push:
                                Amount: 2
                            AnimOverload: None
                            IsInlineSubAbility: True
            """);

        var attack = Assert.Single(consumed.Effects);
        Assert.Equal(4, attack.Amount);
        Assert.Equal(new ForcedMove(2, false), attack.Forced);
        Assert.Equal(["+1 attack", "Push 2"], consumed.Changes);
        Assert.Empty(consumed.NotModelled);
    }

    [Theory]
    [InlineData("Conditions: Stun")]
    [InlineData("Condition: Stun")]
    public void A_condition_it_adds_to_an_attack_is_one_the_attack_carries(string written)
    {
        var consumed = Consumed(Attack, "AbilityOverrides:\n    Buff:\n        ParentName: TAttack\n        " + written);

        Assert.Contains("Stun", CardConditions.RidersOf(Assert.Single(consumed.Effects)));
        Assert.Equal(["Stun"], consumed.Changes);
    }

    [Fact]
    public void Strength_range_and_targets_add_to_what_is_written()
    {
        var consumed = Consumed(
            """
            THeal:
                Heal:
                    Amount: 2
                Range: 1
            """,
            """
            AbilityOverrides:
                Buff:
                    ParentName: THeal
                    Strength: 2
                    Range: 1
                    Target: 1
            """);

        var heal = Assert.Single(consumed.Effects);
        Assert.Equal((4, 2, 2), (heal.Amount, heal.Range, heal.Targets));
        Assert.Equal(["+2 heal", "+1 range", "+1 target"], consumed.Changes);
    }

    [Fact]
    public void A_melee_attacks_range_counts_from_one()
    {
        var consumed = Consumed(Attack, "AbilityOverrides:\n    Buff:\n        ParentName: TAttack\n        Range: 1");

        Assert.Equal(2, Assert.Single(consumed.Effects).Range);
    }

    [Fact]
    public void An_ability_inside_another_is_found_by_its_name()
    {
        var consumed = Consumed(
            """
            TAlly:
                ControlActor:
                    Abilities:
                        TAllyAttack:
                            Attack:
                                Amount: 3
                    ControlActorType: Player
                Filter: Companion
            """,
            """
            AbilityOverrides:
                Buff:
                    ParentName: TAllyAttack
                    Strength: 1
            """);

        Assert.Equal(4, Assert.Single(CardEffects.Leaves(consumed.Effects)).Amount);
        Assert.Equal(["TAllyAttack"], consumed.Changed);
        Assert.Equal(["+1 attack"], consumed.Changes);
    }

    [Fact]
    public void An_ability_it_adds_is_done_after_the_halfs_own()
    {
        var consumed = Consumed(Attack, "Abilities:\n    TCHeal:\n        Heal: 2");

        Assert.Equal(["TAttack", "TCHeal"], consumed.Effects.Select(effect => effect.Name));
        Assert.Equal(["TCHeal"], consumed.Changed);
        Assert.Equal(["Heal 2"], consumed.Changes);
    }

    [Fact]
    public void What_is_not_played_is_named_and_looks_are_passed_over()
    {
        var consumed = Consumed(
            Attack,
            """
            AbilityOverrides:
                Buff:
                    ParentName: TAttack
                    Strength: 1
                    AllTargetsOnAttackPath: True
                    MultiPassAttack: False
                    AnimOverload: None
                    SubAbilities:
                        Sub:
                            Damage: 1
            """);

        Assert.Equal(["AllTargetsOnAttackPath", "SubAbilities Damage"], consumed.NotModelled);
        Assert.Equal(["+1 attack"], consumed.Changes);
        Assert.False(Assert.Single(consumed.Effects).MultiPass);
    }

    [Fact]
    public void A_change_to_an_ability_the_half_does_not_have_is_named_and_changes_nothing()
    {
        var consumed = Consumed(Attack, "AbilityOverrides:\n    Buff:\n        ParentName: TNull\n        Strength: 1");

        Assert.Equal(["ParentName TNull"], consumed.NotModelled);
        Assert.Empty(consumed.Changed);
        Assert.Empty(consumed.Changes);
    }
}

/// <summary>The consumes of the party's own cards in the real export. Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class ConsumedEffectsRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private RulesDatabase Db
    {
        get
        {
            Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
            return fixture.Database!;
        }
    }

    private IEnumerable<(string Half, ConsumedHalf Consumed)> Of(int cardId)
    {
        var card = Db.AbilityCards[cardId];
        foreach (var (name, half) in new[] { ("top", card.Top), ("bottom", card.Bottom) })
        {
            foreach (var consume in half.Consumes)
                yield return ($"{cardId} {name} {string.Join("+", consume.Elements)}", ConsumedEffects.Apply(CardEffects.Of(half, cardId), consume));
        }
    }

    [Theory]
    [InlineData(240, "+1 attack, Push 2")]
    [InlineData(241, "Wound")]
    [InlineData(246, "Stun")]
    [InlineData(247, "+2 heal")]
    [InlineData(248, "Curse")]
    [InlineData(254, "+2 attack")]
    [InlineData(256, "+1 attack, Wound")]
    [InlineData(493, "+1 attack")]
    [InlineData(503, "+1 heal, +1 range")]
    public void A_card_of_the_partys_does_with_its_element_what_it_says(int cardId, string changes)
    {
        var (half, consumed) = Assert.Single(Of(cardId));

        output.WriteLine($"{half}: {string.Join(", ", consumed.Changes)}");
        Assert.Equal(changes, string.Join(", ", consumed.Changes));
        Assert.Empty(consumed.NotModelled);
    }

    [Theory]
    [InlineData(309)]
    [InlineData(310)]
    [InlineData(311)]
    [InlineData(313)]
    [InlineData(317)]
    [InlineData(489)]
    public void The_rest_of_the_partys_consumes_are_all_played(int cardId)
    {
        var all = Of(cardId).ToList();

        Assert.NotEmpty(all);
        foreach (var (half, consumed) in all)
        {
            output.WriteLine($"{half}: {string.Join(", ", consumed.Changes)}");
            Assert.NotEmpty(consumed.Changes);
            Assert.Empty(consumed.NotModelled);
        }
    }

    [Theory]
    [InlineData(587, "Ice", 0)] // Living Spirit: Stun on its attack, which changes no damage
    [InlineData(648, "Air", 1)] // Wind Demon: attack +1 in a wider area
    public void A_monsters_card_uses_its_element_and_gets_what_the_forecast_counts(int cardId, string element, int attack)
    {
        var (bonus, left) = MonsterBonus.Take(Db.MonsterCards[cardId], ElementBoard.None.With(element, ElementStrength.Strong));

        Assert.Equal(attack, bonus.Attack);
        Assert.False(left.IsAvailable(element));
    }

    [Fact]
    public void Every_cards_consume_applies_and_what_is_not_played_is_reported()
    {
        var all = Db.AbilityCards.Keys.Order().SelectMany(Of).ToList();
        var missed = all.SelectMany(one => one.Consumed.NotModelled).GroupBy(key => key).OrderByDescending(group => group.Count());

        output.WriteLine($"{all.Count} consumes, {all.Count(one => one.Consumed.Changes.IsEmpty)} do nothing the advisor plays");
        output.WriteLine("Not played: " + string.Join(", ", missed.Select(group => $"{group.Key}({group.Count()})")));
        Assert.NotEmpty(all);
    }
}
