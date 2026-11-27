using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class AttackModifierParserTests
{
    [Theory]
    [InlineData("+0", ModifierOperation.Add, 0)]
    [InlineData("+2", ModifierOperation.Add, 2)]
    [InlineData("-1", ModifierOperation.Add, -1)]
    [InlineData("*2", ModifierOperation.Multiply, 2)]
    [InlineData("*0", ModifierOperation.Multiply, 0)]
    public void Parses_and_prints_math_modifiers(string text, ModifierOperation operation, int value)
    {
        var math = AttackModifierParser.ParseMath(text);

        Assert.Equal(new ModifierMath(operation, value), math);
        Assert.Equal(text, math.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("x2")]
    [InlineData("*")]
    [InlineData("+one")]
    public void Rejects_unknown_math(string text) =>
        Assert.Throws<RulesDataException>(() => AttackModifierParser.ParseMath(text));

    [Fact]
    public void Reads_crit_flags()
    {
        var crit = AttackModifierParser.ParseCard(Samples.Root(Samples.ModifierCrit));

        Assert.Equal("AMC_Basic_T2", crit.Name);
        Assert.True(crit.IsCritical);
        Assert.True(crit.Shuffle);
        Assert.False(crit.Rolling);
        Assert.False(crit.IsNull);
    }

    [Fact]
    public void Reads_rolling_cards_and_keeps_attack_overrides()
    {
        var stun = AttackModifierParser.ParseCard(Samples.Root(Samples.ModifierStunRolling));

        var negCon = stun.Raw.Map("AbilityOverrides")?.Map("NegCon");
        Assert.True(stun.Rolling);
        Assert.Equal(new ModifierMath(ModifierOperation.Add, 0), stun.MathModifier);
        Assert.NotNull(negCon);
        Assert.Equal(new[] { "Stun" }, negCon.StrList("Conditions"));
    }

    [Fact]
    public void Reads_bless_and_curse()
    {
        var bless = AttackModifierParser.ParseCard(Samples.Root("Parser: AttackModifier\nName: Bless\nMathModifier: \"*2\"\nIsBless: True\n"));
        var curse = AttackModifierParser.ParseCard(Samples.Root("Parser: AttackModifier\nName: Curse\nMathModifier: \"*0\"\nIsCurse: True\n"));

        Assert.True(bless.IsBless && bless.IsCritical);
        Assert.True(curse.IsCurse && curse.IsNull);
    }

    [Fact]
    public void Reads_deck_entries_as_name_count_pairs()
    {
        var deck = AttackModifierParser.ParseDeck(Samples.Root(Samples.StandardDeck));

        Assert.Equal("Standard", deck.Name);
        Assert.False(deck.IsMonsterDeck);
        Assert.False(deck.IsReducedRandomness);
        Assert.Equal(7, deck.Cards.Length);
        Assert.Equal(new DeckEntry("AMC_Basic_P0", 6), deck.Cards[0]);
        Assert.Equal(20, deck.CardCount);
    }

    [Theory]
    [InlineData("    - [AMC_Basic_P0]")]
    [InlineData("    - AMC_Basic_P0")]
    [InlineData("    - [AMC_Basic_P0, many]")]
    public void Rejects_malformed_deck_entries(string entry) =>
        Assert.Throws<RulesDataException>(() => AttackModifierParser.ParseDeck(
            Samples.Root($"Parser: AttackModifierDeck\nName: Bad\nAttackModifierCards:\n{entry}\n")));

    [Fact]
    public void Rejects_a_deck_without_cards() =>
        Assert.Throws<RulesDataException>(() => AttackModifierParser.ParseDeck(Samples.Root("Parser: AttackModifierDeck\nName: Empty\n")));

    [Fact]
    public void Reads_perks()
    {
        var perk = AttackModifierParser.ParsePerk(Samples.Root(Samples.Perk));

        Assert.Equal("Knight02", perk.Id);
        Assert.Equal("KnightID", perk.ClassId);
        Assert.Equal("PERK_Knight_02", perk.NameKey);
        Assert.Equal(2, perk.Available);
        Assert.Equal(new[] { "AMC_Basic_P1" }, perk.CardsToAdd);
        Assert.Equal(new[] { "AMC_Basic_M1" }, perk.CardsToRemove);
        Assert.False(perk.IgnoreNegativeItemEffects);
    }
}
