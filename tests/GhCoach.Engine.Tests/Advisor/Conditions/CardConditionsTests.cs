using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>The places a card or a summon puts a condition on a figure (docs/phase-3-plan.md §3h, Step 1), and which of them the advisor counts.</summary>
public sealed class CardConditionsTests
{
    private static CardHalf Half(string type, string yaml, string halfYaml = "") =>
        new(
            [new Ability("A", type, null, SongCards.Body(yaml))],
            0,
            [],
            halfYaml.Length == 0 ? YMapping.Empty : SongCards.Body(halfYaml));

    [Fact]
    public void An_attacks_condition_word_is_a_source_and_poison_is_counted()
    {
        var sources = CardConditions.Of(Half("Attack", "Attack: 2\nCondition: Poison\n"));

        Assert.Equal([new ConditionSource("Poison", ConditionVia.Attack, true)], sources);
    }

    [Fact]
    public void Each_word_of_a_condition_list_is_a_source_and_invisible_is_not_counted()
    {
        var sources = CardConditions.Of(Half("Attack", "Attack: 2\nConditions: [Wound, Invisible]\n"));

        Assert.Equal([new ConditionSource("Wound", ConditionVia.Attack, true), new ConditionSource("Invisible", ConditionVia.Attack, false)], sources);
    }

    [Fact]
    public void Strengthen_on_the_one_who_plays_it_is_counted()
    {
        var sources = CardConditions.Of(Half("Strengthen", "Strengthen: True\nFilter: Self\n"));

        Assert.Equal([new ConditionSource("Strengthen", ConditionVia.Ability, true)], sources);
    }

    [Fact]
    public void A_condition_ability_is_a_source_and_so_is_the_one_written_with_it()
    {
        var sources = CardConditions.Of(Half("Curse", "Curse: True\nCondition: Muddle\nRange: 1\nTarget: -1\nFilter: Enemy\n"));

        Assert.Equal([new ConditionSource("Curse", ConditionVia.Ability, true), new ConditionSource("Muddle", ConditionVia.Ability, true)], sources);
    }

    [Fact]
    public void A_condition_that_also_lands_on_your_own_side_is_not_counted()
    {
        var sources = CardConditions.Of(Half("Curse", "Curse: True\nTarget: -1\nTargeting: All\nFilter: [Enemy, Ally]\n"));

        Assert.Equal([new ConditionSource("Curse", ConditionVia.Ability, false)], sources);
    }

    [Fact]
    public void A_condition_on_the_one_who_plays_it_is_not_counted()
    {
        var sources = CardConditions.Of(Half("Poison", "Poison: True\nFilter: Self\n"));

        Assert.Equal([new ConditionSource("Poison", ConditionVia.Ability, false)], sources);
    }

    [Fact]
    public void Taking_conditions_off_is_not_putting_them_on()
    {
        var sources = CardConditions.Of(Half("RemoveConditions", "RemoveConditions: All\nConditions: [Curse]\nFilter: Self\n"));

        Assert.Empty(sources);
    }

    [Fact]
    public void A_condition_an_element_adds_is_listed_but_not_counted()
    {
        var sources = CardConditions.Of(Half("Attack", "Attack: 2\n", "Consumes:\n    TC:\n        Elements: Dark\n        AbilityOverrides:\n            TCBuff:\n                ParentName: A\n                Condition: Curse\n"));

        Assert.Equal([new ConditionSource("Curse", ConditionVia.Consume, false)], sources);
    }

    [Fact]
    public void The_cost_of_an_active_bonus_is_listed_but_not_counted()
    {
        var sources = CardConditions.Of(Half("Attack", "Attack: 1\nFilter: [Self]\nActiveBonus:\n    Duration: Persistent\n    CostAbility:\n        Poison: True\n        Filter: Ally\n"));

        Assert.Equal([new ConditionSource("Poison", ConditionVia.ActiveBonus, false)], sources);
    }

    [Fact]
    public void Poison_on_the_allies_next_to_an_attacks_target_is_counted()
    {
        var sources = CardConditions.Of(Half(
            "Attack",
            "Attack: 4\nRange: 2\nCondition: Poison\nSubAbilities:\n    Sub:\n        Poison: True\n        Range: 1\n        Target: -1\n        Filter: Ally\n        AllTargetsAdjacentToParentTarget: True\n"));

        Assert.Equal([new ConditionSource("Poison", ConditionVia.Attack, true), new ConditionSource("Poison", ConditionVia.SubAbility, true)], sources);
    }

    [Fact]
    public void Another_ability_under_one_is_listed_but_not_counted()
    {
        var sources = CardConditions.Of(Half(
            "Damage",
            "Damage: 1\nSubAbilities:\n    Sub:\n        Poison: True\n        Range: 1\n        Target: -1\n        Filter: Enemy\n"));

        Assert.Equal([new ConditionSource("Poison", ConditionVia.SubAbility, false)], sources);
    }

    [Theory]
    [InlineData("Poison", true)]
    [InlineData("Curse", true)]
    [InlineData("Stun", true)]
    [InlineData("Wound", true)]
    [InlineData("Invisible", false)]
    public void A_summons_attacks_carry_its_condition(string condition, bool counted)
    {
        var summon = new HeroSummon("AdderID", "$adder$", [], 3, 3, 2, 0, SongCards.Body($"OnAttackCondition: {condition}\n"));

        Assert.Equal([new ConditionSource(condition, ConditionVia.Summon, counted)], CardConditions.Of(summon));
    }

    [Fact]
    public void A_commanded_attack_carries_its_summons_condition_with_the_cards_own()
    {
        var summon = new HeroSummon("AdderID", "$adder$", [], 3, 3, 2, 0, SongCards.Body("OnAttackCondition: Poison\n"));
        var command = CardEffects.From(new Ability("C", "ControlActor", null, SongCards.Body("ControlActor:\n    Abilities:\n        A:\n            Attack: +0\n            Conditions: Wound\n")));

        var attack = Assert.Single(Command.For(command, summon));

        Assert.Equal(["Wound", "Poison"], CardConditions.RidersOf(attack));
    }

    [Fact]
    public void A_summon_without_one_has_no_source()
    {
        var summon = new HeroSummon("BearID", "$bear$", [], 8, 3, 2, 0, SongCards.Body("Move: 3\n"));

        Assert.Empty(CardConditions.Of(summon));
    }
}

/// <summary>The condition sources of the four classes' cards and of every summon in the real export. Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class CardConditionsRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private static readonly string[] Party = ["BeastTyrantID", "PlagueheraldID", "SoothsingerID", "SummonerID"];

    private static readonly string[] Conditions = ["Poison", "Wound", "Stun", "Immobilize", "Disarm", "Muddle", "Curse", "Bless", "Strengthen", "Invisible"];

    /// <summary>Every source the advisor counts, read off the cards by hand: card, half, condition and how it is put on.</summary>
    private static readonly (int Card, string Half, string Condition, ConditionVia Via)[] Counted =
    [
        (241, "Bottom", "Muddle", ConditionVia.Ability),
        (244, "Top", "Immobilize", ConditionVia.Attack),
        (246, "Top", "Curse", ConditionVia.Attack),
        (248, "Bottom", "Immobilize", ConditionVia.Attack),
        (256, "Top", "Muddle", ConditionVia.Attack),
        (258, "Top", "Poison", ConditionVia.Attack),
        (258, "Top", "Wound", ConditionVia.Attack),
        (289, "Top", "Poison", ConditionVia.SubAbility),
        (290, "Top", "Immobilize", ConditionVia.Attack),
        (291, "Top", "Stun", ConditionVia.Attack),
        (295, "Top", "Curse", ConditionVia.Attack),
        (295, "Bottom", "Curse", ConditionVia.Ability),
        (296, "Top", "Curse", ConditionVia.Attack),
        (297, "Top", "Stun", ConditionVia.Attack),
        (304, "Top", "Poison", ConditionVia.Attack),
        (304, "Top", "Poison", ConditionVia.SubAbility),
        (306, "Top", "Curse", ConditionVia.Attack),
        (308, "Top", "Poison", ConditionVia.Attack),
        (308, "Top", "Curse", ConditionVia.Attack),
        (308, "Bottom", "Immobilize", ConditionVia.Ability),
        (309, "Bottom", "Poison", ConditionVia.Ability),
        (313, "Top", "Curse", ConditionVia.Ability),
        (313, "Top", "Muddle", ConditionVia.Ability),
        (313, "Bottom", "Poison", ConditionVia.Ability),
        (314, "Bottom", "Curse", ConditionVia.Ability),
        (315, "Top", "Muddle", ConditionVia.Attack),
        (318, "Top", "Curse", ConditionVia.Attack),
        (350, "Bottom", "Muddle", ConditionVia.Ability),
        (351, "Bottom", "Curse", ConditionVia.Ability),
        (353, "Top", "Immobilize", ConditionVia.Attack),
        (354, "Top", "Disarm", ConditionVia.Ability),
        (355, "Top", "Curse", ConditionVia.Ability),
        (355, "Bottom", "Wound", ConditionVia.Attack),
        (359, "Top", "Curse", ConditionVia.Attack),
        (361, "Top", "Immobilize", ConditionVia.Ability),
        (363, "Top", "Stun", ConditionVia.Ability),
        (363, "Bottom", "Disarm", ConditionVia.Ability),
        (364, "Bottom", "Curse", ConditionVia.Ability),
        (369, "Top", "Stun", ConditionVia.Ability),
        (370, "Bottom", "Curse", ConditionVia.Attack),
        (372, "Bottom", "Disarm", ConditionVia.Ability),
        (374, "Bottom", "Stun", ConditionVia.Ability),
        (477, "Top", "Muddle", ConditionVia.Ability),
        (477, "Top", "Immobilize", ConditionVia.Ability),
        (479, "Bottom", "Poison", ConditionVia.Attack),
        (481, "Top", "Disarm", ConditionVia.Attack),
        (490, "Top", "Strengthen", ConditionVia.Ability),
        (491, "Top", "Immobilize", ConditionVia.Attack),
        (494, "Top", "Disarm", ConditionVia.Attack),
        (501, "Top", "Stun", ConditionVia.Attack),
    ];

    private IEnumerable<(AbilityCard Card, string Half, CardHalf Body)> Halves() =>
        Party.SelectMany(classId => fixture.Database!.CardsOf(classId).AsEnumerable())
            .OrderBy(card => card.Id)
            .SelectMany(card => new[] { (card, "Top", card.Top), (card, "Bottom", card.Bottom) });

    /// <summary>
    /// Every condition a node writes, found by walking it with no knowledge of how cards are put together: a condition's own key set, or a word
    /// under <c>Condition</c>. An ability that takes conditions off is left out, and so is a filter, which only says whom.
    /// </summary>
    private static IEnumerable<string> Written(YNode node)
    {
        switch (node)
        {
            case YSequence sequence:
                return sequence.Items.SelectMany(Written);
            case YMapping map when map["RemoveConditions"] is null:
                return map.Entries.SelectMany(entry => entry.Key switch
                {
                    "Filter" or "AuraFilter" => [],
                    "Condition" or "Conditions" => Words(entry.Value).Where(Conditions.Contains),
                    var key when Conditions.Contains(key) && (entry.Value is YMapping || (entry.Value is YScalar set && set.Value.Trim() == "True")) => [key],
                    _ => Written(entry.Value),
                });
            default:
                return [];
        }
    }

    private static IEnumerable<string> Words(YNode node) => node switch
    {
        YScalar scalar => [scalar.Value.Trim()],
        YSequence sequence => sequence.Items.OfType<YScalar>().Select(item => item.Value.Trim()),
        _ => [],
    };

    [Fact]
    public void No_condition_a_card_writes_is_dropped()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var written = Halves().SelectMany(half =>
            half.Body.Abilities.SelectMany(ability => Written(ability.Body))
                .Concat(half.Body.Raw["Consumes"] is { } consumes ? Written(consumes) : [])
                .Select(condition => $"{half.Card.Id} {half.Half} {condition}"));
        var listed = Halves().SelectMany(half => CardConditions.Of(half.Body).Select(source => $"{half.Card.Id} {half.Half} {source.Condition}"));

        var expected = written.Order(StringComparer.Ordinal).ToList();
        Assert.True(expected.Count > 60, $"The walk found only {expected.Count} conditions.");
        Assert.Equal(expected, listed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_sources_counted_are_the_ones_read_off_the_cards()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var counted = Halves()
            .SelectMany(half => CardConditions.Of(half.Body).Where(source => source.IsPriced).Select(source => (half.Card.Id, half.Half, source.Condition, source.Via)))
            .ToList();

        Assert.Equal(Counted.OrderBy(row => row.ToString(), StringComparer.Ordinal), counted.OrderBy(row => row.ToString(), StringComparer.Ordinal));
    }

    [Fact]
    public void Every_summon_with_a_condition_on_its_attacks_is_listed_and_counted_when_it_is_one_the_advisor_prices()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var listed = fixture.Database!.Summons.Values
            .SelectMany(summon => CardConditions.Of(summon).Select(source => (summon.Id, source.Condition, source.IsPriced)))
            .ToList();

        Assert.Equal(fixture.Database.Summons.Values.Count(summon => summon.Raw["OnAttackCondition"] is not null), listed.Count);
        Assert.All(listed, row => Assert.Equal(CardConditions.IsPriced(row.Condition), row.IsPriced));
        Assert.Contains(("ThornShooterID", "Poison", true), listed);
        Assert.Contains(("ViciousJackalID", "Wound", true), listed);
    }
}
