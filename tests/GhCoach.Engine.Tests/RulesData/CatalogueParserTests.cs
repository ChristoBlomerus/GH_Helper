using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class CatalogueParserTests
{
    [Fact]
    public void Reads_summon_health_by_level()
    {
        var hound = CatalogueParser.ParseHeroSummon(Samples.Root(Samples.SummonHound));

        Assert.Equal("KnightHoundID", hound.Id);
        Assert.Equal(6, hound.HealthAt(1));
        Assert.Equal(14, hound.HealthAt(9));
        Assert.Equal((3, 2, 1), (hound.Move, hound.Attack, hound.Range));
    }

    [Fact]
    public void Reads_summon_stats_given_as_amount_maps()
    {
        var banner = CatalogueParser.ParseHeroSummon(Samples.Root(Samples.SummonBanner));

        Assert.Equal(4, banner.Health);
        Assert.Equal(4, banner.HealthAt(5));
        Assert.Equal(1, banner.Attack);
        Assert.Equal(2, banner.Range);
    }

    [Fact]
    public void Reads_items_and_trims_trailing_spaces()
    {
        var shield = CatalogueParser.ParseItem(Samples.Root(Samples.Item));

        Assert.Equal(7, shield.Id);
        Assert.Equal("OakShieldID", shield.StringId);
        Assert.Equal("$ITEM_NAME_OakShield$", shield.NameKey);
        Assert.Equal("OneHand", shield.Slot);
        Assert.Equal(("Spent", "OnAttacked", "Common"), (shield.Usage, shield.Trigger, shield.Rarity));
        Assert.Equal((25, 2, (int?)1), (shield.Cost, shield.TotalInGame, shield.ProsperityRequirement));
    }

    [Fact]
    public void Reads_difficulty_settings_per_mode()
    {
        var settings = CatalogueParser.ParseDifficulties(Samples.Root(Samples.Difficulty));

        Assert.Equal(3, settings.Length);
        var hard = Assert.Single(settings, s => s.Key == "CampaignHard");
        Assert.Equal(("Campaign", 1, false), (hard.Mode, hard.ScenarioLevelModifier, hard.PositiveEffect));
        var healthy = Assert.Single(settings, s => s.Key == "Healthy");
        Assert.Equal(1.5, healthy.HeroHealthMultiplier);
        var peaceful = Assert.Single(settings, s => s.Key == "Peaceful");
        Assert.Equal("Guildmaster", peaceful.Mode);
        Assert.Equal(0.75, peaceful.Threat);
        Assert.Equal("$DIFFICULTY_PEACEFUL$", peaceful.TextKey);
    }

    [Fact]
    public void Reads_monster_threat_values()
    {
        var threats = CatalogueParser.ParseThreats(Samples.Root(Samples.MonsterData));

        Assert.Equal(new[] { new MonsterThreat("SentryID", 25, 50), new MonsterThreat("WardenID", 75, 50) }, threats);
    }

    [Fact]
    public void Rejects_threats_that_are_not_pairs() =>
        Assert.Throws<RulesDataException>(() => CatalogueParser.ParseThreats(Samples.Root("Parser: MonsterData\nThreats:\n    SentryID: [25]\n")));
}
