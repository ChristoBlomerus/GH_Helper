using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class YNodeExtensionsTests
{
    [Fact]
    public void Reads_trimmed_strings_and_signed_integers()
    {
        var map = Samples.Root("Slot: Head \nCost: 20\nDelta: -1\nPlus: +2\nEmpty:\n");

        Assert.Equal("Head", map.Str("Slot"));
        Assert.Equal(20, map.Int("Cost"));
        Assert.Equal(-1, map.Int("Delta"));
        Assert.Equal(2, map.Int("Plus"));
        Assert.Null(map.Int("Empty"));
        Assert.Null(map.Int("Missing"));
        Assert.Null(map.Str("Missing"));
    }

    [Theory]
    [InlineData("True", true)]
    [InlineData("true", true)]
    [InlineData("False", false)]
    [InlineData("false", false)]
    public void Reads_booleans_in_any_case(string text, bool expected) =>
        Assert.Equal(expected, Samples.Root($"Flag: {text}\n").Bool("Flag"));

    [Fact]
    public void Uses_the_fallback_for_a_missing_boolean() =>
        Assert.True(Samples.Root("Other: 1\n").Bool("Flag", fallback: true));

    [Fact]
    public void Reads_an_amount_from_a_scalar_or_a_map()
    {
        var map = Samples.Root("Move: 3\nAttack:\n    Amount: 4\n    Enhancements: 1\nSummon: SentryID\n");

        Assert.Equal(3, YNodeExtensions.AmountOf(map["Move"]!));
        Assert.Equal(4, YNodeExtensions.AmountOf(map["Attack"]!));
        Assert.Null(YNodeExtensions.AmountOf(map["Summon"]!));
        Assert.Equal(4, map.Int("Attack"));
    }

    [Fact]
    public void Reads_lists_from_a_sequence_or_a_single_scalar()
    {
        var map = Samples.Root("Infuse: Earth\nElements: [Fire, Ice]\nIds: [1,2, 3]\n");

        Assert.Equal(new[] { "Earth" }, map.StrList("Infuse"));
        Assert.Equal(new[] { "Fire", "Ice" }, map.StrList("Elements"));
        Assert.Equal(new[] { 1, 2, 3 }, map.IntList("Ids"));
        Assert.Empty(map.StrList("Missing"));
    }

    [Fact]
    public void Reads_doubles_with_an_invariant_decimal_point() =>
        Assert.Equal(0.75, Samples.Root("Threat: 0.75\n").Double("Threat"));

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    public void Rejects_numbers_that_are_not_finite(string text) =>
        Assert.Throws<RulesDataException>(() => Samples.Root($"Ratio: {text}\n").Double("Ratio"));

    [Fact]
    public void Rejects_values_of_the_wrong_kind()
    {
        var map = Samples.Root("Count: many\nFlag: maybe\nList:\n    A: 1\nRatio: half\nNested: [[1]]\n");

        Assert.Throws<RulesDataException>(() => map.Int("Count"));
        Assert.Throws<RulesDataException>(() => map.Int("List"));
        Assert.Throws<RulesDataException>(() => map.Bool("Flag"));
        Assert.Throws<RulesDataException>(() => map.StrList("List"));
        Assert.Throws<RulesDataException>(() => map.StrList("Nested"));
        Assert.Throws<RulesDataException>(() => map.Double("Ratio"));
        Assert.Throws<RulesDataException>(() => map.RequireStr("Missing"));
        Assert.Throws<RulesDataException>(() => map.RequireInt("Missing"));
    }
}
