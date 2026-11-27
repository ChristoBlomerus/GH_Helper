using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class CharacterParserTests
{
    [Fact]
    public void Reads_hand_size_health_table_and_role()
    {
        var knight = CharacterParser.Parse(Samples.Root(Samples.Character));

        Assert.Equal("KnightID", knight.Id);
        Assert.Equal("$Knight$", knight.LocKey);
        Assert.Equal(11, knight.HandSize);
        Assert.Equal(new[] { 8, 9, 11, 12, 14, 15, 17, 18, 20 }, knight.HealthByLevel);
        Assert.Equal("$Knight_ROLE$", knight.RoleKey);
    }

    [Fact]
    public void Reads_the_companion_summon_a_class_brings_along()
    {
        var tyrant = CharacterParser.Parse(Samples.Root(Samples.Character + "\nCompanionSummonData: KnightDogID"));

        Assert.Equal("KnightDogID", tyrant.CompanionSummonId);
    }

    [Fact]
    public void A_class_without_a_companion_has_none() =>
        Assert.Null(CharacterParser.Parse(Samples.Root(Samples.Character)).CompanionSummonId);

    [Theory]
    [InlineData(1, 8)]
    [InlineData(9, 20)]
    public void Gives_max_health_by_level(int level, int expected) =>
        Assert.Equal(expected, CharacterParser.Parse(Samples.Root(Samples.Character)).MaxHealthAt(level));

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void Rejects_levels_outside_1_to_9(int level) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CharacterParser.Parse(Samples.Root(Samples.Character)).MaxHealthAt(level));

    [Fact]
    public void Rejects_a_health_table_without_nine_levels() =>
        Assert.Throws<RulesDataException>(() => CharacterParser.Parse(Samples.Root(
            Samples.Character.Replace("[  8,   9,  11,  12,  14,  15,  17,  18,  20 ]", "[8, 9]", StringComparison.Ordinal))));

    [Fact]
    public void Rejects_a_class_without_an_id() =>
        Assert.Throws<RulesDataException>(() => CharacterParser.Parse(Samples.Root(
            Samples.Character.Replace("ID: KnightID", "ID:", StringComparison.Ordinal))));
}
