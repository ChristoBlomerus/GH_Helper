using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class AbilityCardParserTests
{
    private static AbilityCard Charge => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge));

    private static AbilityCard Bulwark => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardBulwark));

    [Fact]
    public void Reads_header_fields_and_discard_piles()
    {
        var card = Charge;

        Assert.Equal(901, card.Id);
        Assert.Equal("KnightID", card.ClassId);
        Assert.Equal("$ABILITY_CARD_Charge$", card.NameKey);
        Assert.Equal("1", card.Level);
        Assert.Equal(41, card.Initiative);
        Assert.Equal(CardPile.Discard, card.TopPile);
        Assert.Equal(CardPile.Lost, card.BottomPile);
    }

    [Fact]
    public void Reads_ability_types_amounts_and_half_level_xp_but_not_the_layout()
    {
        var card = Charge;

        var top = Assert.Single(card.Top.Abilities);
        Assert.Equal("TAttack", top.Name);
        Assert.Equal("Attack", top.Type);
        Assert.Equal(2, top.Amount);
        var bottom = Assert.Single(card.Bottom.Abilities);
        Assert.Equal("MergedMoveAttack", bottom.Type);
        Assert.Null(bottom.Amount);
        Assert.Equal(2, card.Bottom.Xp);
        Assert.Equal(0, card.Top.Xp);
    }

    [Fact]
    public void Reads_level_x_permanently_lost_round_bonuses_and_infusions()
    {
        var card = Bulwark;

        Assert.Equal("X", card.Level);
        Assert.Equal(CardPile.PermanentlyLost, card.TopPile);
        var retaliate = Assert.Single(card.Top.Abilities);
        Assert.Equal("Retaliate", retaliate.Type);
        Assert.Equal(1, retaliate.Amount);
        Assert.Equal("Round", retaliate.Body.Map("ActiveBonus")?.Str("Duration"));
        Assert.False(retaliate.HasUnexpectedShape);
        Assert.Equal(new[] { "Earth" }, card.Bottom.Infusions);
    }

    private const string Consuming = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Spark$
        Character: KnightID
        ID: 905
        Level: 1
        Initiative: 20
        Discard: [Discard, Discard]
        Data:
            Top:
                Abilities:
                    TAttack:
                        Attack:
                            Amount: 3
                Consumes:
                    TCAir:
                        Elements: Air
                        AbilityOverrides:
                            TCAirBuff:
                                ParentName: TAttack
                                Attack:
                                    Amount: 1
                                    Pierce: 1
                    TCCost:
                        CostAbility:
                            ParentName: TAttack
                            Damage: 1
            Bottom:
                Abilities:
                    BMove:
                        Move: 2
                Infuse: Earth
                Consumes:
                    BCDark:
                        Elements: [Dark, Any]
                        Abilities:
                            BCHeal:
                                Heal: 2
                        Infuse: Fire
        """;

    [Fact]
    public void Reads_what_a_half_may_consume_an_element_for()
    {
        var card = AbilityCardParser.Parse(Samples.Root(Consuming));

        var consume = Assert.Single(card.Top.Consumes); // the one that costs damage takes no element, so it is not a choice of elements
        Assert.Equal("TCAir", consume.Name);
        Assert.Equal(new[] { "Air" }, consume.Elements);
        var change = Assert.Single(consume.Overrides);
        Assert.Equal("TAttack", change.ParentName);
        Assert.Equal(1, change.Body.Map("Attack")?.Int("Amount"));
        Assert.Empty(consume.Added);
        Assert.Empty(consume.Infusions);
    }

    [Fact]
    public void Reads_a_consume_with_two_elements_added_abilities_and_an_infusion_of_its_own()
    {
        var card = AbilityCardParser.Parse(Samples.Root(Consuming));

        var consume = Assert.Single(card.Bottom.Consumes);
        Assert.Equal(new[] { "Dark", "Any" }, consume.Elements);
        Assert.Equal("Heal", Assert.Single(consume.Added).Type);
        Assert.Equal(new[] { "Fire" }, consume.Infusions);
        Assert.Equal(new[] { "Earth" }, card.Bottom.Infusions);
    }

    [Fact]
    public void A_half_with_no_consume_has_none()
    {
        Assert.Empty(Charge.Top.Consumes);
        Assert.Empty(Charge.Bottom.Consumes);
    }

    [Theory]
    [InlineData("[Discard]")]
    [InlineData("[Discard,Burned]")]
    public void Rejects_bad_discard_lists(string discard) =>
        Assert.Throws<RulesDataException>(() => AbilityCardParser.Parse(Samples.Root(
            Samples.AbilityCardCharge.Replace("[Discard,Lost]", discard, StringComparison.Ordinal))));

    [Theory]
    [InlineData("AnimOverload: Slash")]
    [InlineData("Target: 1")]
    [InlineData("Targeting: All")]
    [InlineData("AreaEffect: Line")]
    public void Finds_the_type_after_a_leading_modifier(string modifier)
    {
        // Seen in the export: "Range, AreaEffect, Curse", "Targeting, Target, Strengthen", "AnimOverload, Attack".
        var yaml = Samples.Lf(Samples.AbilityCardCharge).Replace(
            "            TAttack:\n                Attack:",
            $"            TAttack:\n                {modifier}\n                Attack:",
            StringComparison.Ordinal);

        var ability = Assert.Single(AbilityCardParser.Parse(Samples.Root(yaml)).Top.Abilities);

        Assert.Equal(("Attack", (int?)2), (ability.Type, ability.Amount));
        Assert.False(ability.HasUnexpectedShape);
    }

    [Fact]
    public void Reads_the_long_rest_as_a_shared_card()
    {
        var root = Samples.Root(Samples.LongRest);

        Assert.True(AbilityCardParser.IsShared(root));
        Assert.False(AbilityCardParser.IsShared(Samples.Root(Samples.AbilityCardCharge)));
        Assert.Equal(new SharedCard(-1, "$ABILITY_CARD_Rest$", 99), AbilityCardParser.ParseShared(root));
    }

    [Fact]
    public void Rejects_an_ability_without_fields() =>
        Assert.Throws<RulesDataException>(() => AbilityParser.Parse("TEmpty", new YScalar(string.Empty)));
}
