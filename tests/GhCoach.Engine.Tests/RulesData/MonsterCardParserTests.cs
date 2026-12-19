using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class MonsterCardParserTests
{
    private static MonsterAbilityCard Parse(string yaml) => MonsterCardParser.Parse(Samples.Root(yaml));

    [Fact]
    public void Reads_initiative_shuffle_and_round_bonuses()
    {
        var card = Parse(Samples.MonsterCardGuard);

        Assert.Equal(801, card.Id);
        Assert.Equal(15, card.Initiative);
        Assert.True(card.Shuffle);
        Assert.Equal(new[] { "Shield", "Retaliate" }, card.Abilities.Select(a => a.Type));
        Assert.Equal(new int?[] { 1, 2 }, card.Abilities.Select(a => a.Amount));
        Assert.All(card.Abilities, a => Assert.Equal("Round", a.Body.Str("ActiveBonusDuration")));
    }

    [Fact]
    public void Keeps_negative_deltas_and_base_overrides()
    {
        var card = Parse(Samples.MonsterCardStrike);

        var attack = Assert.Single(card.Abilities, a => a.Type == "Attack");
        Assert.False(card.Shuffle);
        Assert.Equal(-1, attack.Amount);
        Assert.True(attack.Body.Bool("RangeIsBase"));
        Assert.Equal(2, attack.Body.Int("Range"));
    }

    [Fact]
    public void Reads_what_a_monster_card_infuses_and_may_consume()
    {
        var card = Parse("""
            Parser: EnemyCard
            ID: 900
            Initiative: 40
            Shuffle: False
            Data:
                Abilities:
                    Attack1:
                        Attack: 1
                Infuse: Ice
                Consumes:
                    CIce:
                        Elements: Ice
                        AbilityOverrides:
                            CIceStun:
                                ParentName: Attack1
                                Conditions: Stun
            """);

        Assert.Equal(new[] { "Ice" }, card.Infusions);
        var consume = Assert.Single(card.Consumes);
        Assert.Equal(new[] { "Ice" }, consume.Elements);
        Assert.Equal("Attack1", Assert.Single(consume.Overrides).ParentName);
    }

    [Fact]
    public void Reads_summons_by_monster_id()
    {
        var summon = Assert.Single(Parse(Samples.MonsterCardSummon).Abilities);

        Assert.Equal("Summon", summon.Type);
        Assert.Null(summon.Amount);
        Assert.Equal("SentryID", summon.Body.Str("Summon"));
    }
}
