using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class MonsterParserTests
{
    private static MonsterClass Parse(string yaml) => MonsterParser.Parse(Samples.Root(yaml));

    [Fact]
    public void Reads_identity_deck_and_levels()
    {
        var sentry = Parse(Samples.MonsterNormal);

        Assert.Equal("SentryID", sentry.Id);
        Assert.Equal("$Sentry$", sentry.LocKey);
        Assert.Equal(MonsterKind.Monster, sentry.Kind);
        Assert.Equal(6, sentry.StandeeLimit);
        Assert.False(sentry.IsElite);
        Assert.Equal(new[] { 801, 802 }, sentry.AbilityCardIds);
        Assert.Equal(new[] { 0, 1 }, sentry.StatsByLevel.Keys);
    }

    [Fact]
    public void Reads_level_stats_with_optional_fields()
    {
        var sentry = Parse(Samples.MonsterNormal);

        var level0 = sentry.StatsAt(0);
        Assert.Equal((4, 2, 1, 1, 1), (level0.Health, level0.Move, level0.Attack, level0.Range, level0.Target));
        Assert.Equal((0, false), (level0.Shield, level0.Flying));
        Assert.Equal(4, level0.HealthFor(partySize: 4));
        var level1 = sentry.StatsAt(1);
        Assert.Equal((1, true), (level1.Shield, level1.Flying));
        Assert.Equal(new[] { "Poison" }, level1.Conditions);
    }

    [Fact]
    public void Rejects_levels_the_monster_does_not_define() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Parse(Samples.MonsterNormal).StatsAt(5));

    [Fact]
    public void Marks_elites_by_their_normal_variant()
    {
        var elite = Parse(Samples.MonsterElite);

        Assert.True(elite.IsElite);
        Assert.Equal("SentryID", elite.NonEliteVariantId);
        Assert.Equal(7, elite.StatsAt(0).Health);
    }

    [Fact]
    public void Computes_boss_health_from_party_size()
    {
        var boss = Parse(Samples.MonsterBoss);

        var level0 = boss.StatsAt(0);
        Assert.Equal(MonsterKind.Boss, boss.Kind);
        Assert.Equal(21, level0.HealthFor(partySize: 3));
        Assert.Equal(new[] { "Wound", "Muddle", "Stun" }, level0.Immunities);
    }

    [Fact]
    public void Returns_no_health_for_formulas_that_depend_on_live_state()
    {
        var stats = BossLevel0("BasedOn: ActorCount", "Multiplier: 2");

        Assert.Null(stats.Formulas["Health"].Evaluate(partySize: 3, level: 0));
        Assert.Null(stats.HealthFor(partySize: 3));
    }

    [Fact]
    public void Reads_every_formula_field()
    {
        var formula = BossLevel0(
            "BasedOn: XAddedToYTimesLevel", "Multiplier: 1.5", "SecondVariable: 2", "RoundingType: ToCeil",
            "AddTo: True", "MinValue: 1", "MaxValue: 9").Formulas["Health"];

        Assert.Equal(
            ("XAddedToYTimesLevel", 1.5, 2.0, FormulaRounding.ToCeil, true, 1, 9),
            (formula.BasedOn, formula.Multiplier, formula.SecondVariable, formula.Rounding, formula.AddTo, formula.MinValue, formula.MaxValue));
    }

    [Fact]
    public void Fills_in_the_games_defaults_for_missing_formula_fields()
    {
        var formula = BossLevel0("BasedOn: ActorCount").Formulas["Health"];

        Assert.Equal(
            (1.0, 1.0, FormulaRounding.RoundOff, false, int.MinValue, int.MaxValue),
            (formula.Multiplier, formula.SecondVariable, formula.Rounding, formula.AddTo, formula.MinValue, formula.MaxValue));
    }

    [Theory]
    [InlineData("2.5", "RoundOff", 3)] // half away from zero, not to even
    [InlineData("2.5", "ToFloor", 2)]
    [InlineData("2.2", "ToCeil", 3)]
    [InlineData("2.2", "RoundOff", 2)]
    public void Rounds_as_the_formula_says(string multiplier, string rounding, int expected)
    {
        var formula = BossLevel0("BasedOn: InitialPlayerCharacterCount", $"Multiplier: {multiplier}", $"RoundingType: {rounding}").Formulas["Health"];

        Assert.Equal(expected, formula.Evaluate(partySize: 1, level: 0));
    }

    [Theory]
    [InlineData("MaxValue: 15", 15)]
    [InlineData("MinValue: 25", 25)]
    public void Clamps_to_the_formulas_limits(string limit, int expected)
    {
        var formula = BossLevel0("BasedOn: InitialPlayerCharacterCount", "Multiplier: 7", limit).Formulas["Health"];

        Assert.Equal(expected, formula.Evaluate(partySize: 3, level: 0));
    }

    [Theory]
    [InlineData(1, 1)] // 1 + round(0.5) with the game's inner round-to-even
    [InlineData(3, 3)] // 1 + round(1.5)
    [InlineData(5, 3)] // 1 + round(2.5)
    public void Adds_x_to_y_times_level(int level, int expected)
    {
        var formula = BossLevel0("BasedOn: XAddedToYTimesLevel", "Multiplier: 1", "SecondVariable: 0.5").Formulas["Health"];

        Assert.Equal(expected, formula.Evaluate(partySize: 2, level));
    }

    [Fact]
    public void Multiplies_party_size_minus_y_by_x()
    {
        var formula = BossLevel0("BasedOn: InitialPlayerCharacterCountMinusYTimesX", "Multiplier: 2", "SecondVariable: 1").Formulas["Health"];

        Assert.Equal(4, formula.Evaluate(partySize: 3, level: 0));
    }

    [Theory]
    [InlineData("2", 11)]    // 5 + 2 × 3
    [InlineData("-10", 0)]   // 5 − 30, floored at 0
    public void Adds_to_the_base_stat_when_add_to_is_set(string multiplier, int expected)
    {
        var yaml = Samples.Lf(Samples.MonsterBoss)
            .Replace("Health: 0", "Health: 5", StringComparison.Ordinal)
            .Replace("Multiplier: 7", $"Multiplier: {multiplier}\n            AddTo: True", StringComparison.Ordinal);

        Assert.Equal(expected, Parse(yaml).StatsAt(0).HealthFor(partySize: 3));
    }

    [Fact]
    public void Uses_the_stats_own_level_for_level_based_formulas()
    {
        var yaml = Samples.Lf(Samples.MonsterBoss)
            .Replace("Level0:", "Level2:", StringComparison.Ordinal)
            .Replace(BossHealthFormula, "            BasedOn: XAddedToYTimesLevel\n            Multiplier: 4\n            SecondVariable: 2", StringComparison.Ordinal);

        var stats = Parse(yaml).StatsAt(2);

        Assert.Equal(2, stats.Level);
        Assert.Equal(8, stats.HealthFor(partySize: 3));
    }

    [Fact]
    public void Rejects_an_unknown_rounding_type()
    {
        var ex = Assert.Throws<RulesDataException>(() => BossLevel0("BasedOn: InitialPlayerCharacterCount", "RoundingType: Nearest"));

        Assert.StartsWith("Level0:", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_a_negative_level() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Parse(Samples.MonsterBoss).StatsAt(0).Formulas["Health"].Evaluate(partySize: 3, level: -1));

    private const string BossHealthFormula = "            BasedOn: InitialPlayerCharacterCount\n            Multiplier: 7";

    /// <summary>The sample boss's level 0, with its Health formula replaced by <paramref name="fields"/>.</summary>
    private static MonsterStats BossLevel0(params string[] fields)
    {
        var formula = string.Join("\n", fields.Select(field => "            " + field));
        return Parse(Samples.Lf(Samples.MonsterBoss).Replace(BossHealthFormula, formula, StringComparison.Ordinal)).StatsAt(0);
    }

    [Fact]
    public void Keeps_the_formula_of_every_stat()
    {
        // The export bases stats other than Health on game state too, e.g. Shield on DeadActorCount.
        var yaml = Samples.Lf(Samples.MonsterBoss).Replace(
            "            Multiplier: 7",
            "            Multiplier: 7\n        Shield:\n            BasedOn: DeadActorCount\n            Multiplier: -2\n            AddTo: True",
            StringComparison.Ordinal);

        var level0 = Parse(yaml).StatsAt(0);

        Assert.Equal(new[] { "Health", "Shield" }, level0.Formulas.Keys.Order(StringComparer.Ordinal));
        var shield = level0.Formulas["Shield"];
        Assert.Equal(("DeadActorCount", -2.0, true), (shield.BasedOn, shield.Multiplier, shield.AddTo));
        Assert.Equal(21, level0.HealthFor(partySize: 3));
    }

    [Fact]
    public void Rejects_a_party_smaller_than_one() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Parse(Samples.MonsterBoss).StatsAt(0).HealthFor(partySize: 0));

    [Fact]
    public void Names_the_level_that_has_a_bad_value()
    {
        var ex = Assert.Throws<RulesDataException>(() => Parse(Samples.MonsterNormal.Replace("Flying: True", "Flying: maybe", StringComparison.Ordinal)));

        Assert.StartsWith("Level1:", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MonsterType: Monster", "MonsterType: Dragonlord")]
    [InlineData("Level0:", "Level9:")]
    public void Rejects_unknown_types_and_missing_levels(string from, string to) =>
        Assert.Throws<RulesDataException>(() => Parse(Samples.MonsterElite.Replace(from, to, StringComparison.Ordinal)));
}
