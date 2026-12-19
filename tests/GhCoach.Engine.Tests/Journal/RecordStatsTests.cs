using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>The figures each character's records are kept for (docs/phase-4-review-plan.md §4l, L2), on events written by hand in the shape of the real ones.</summary>
public sealed class RecordStatsTests
{
    private const string Axe = "AxeID";
    private const string Heal = "HealerID";
    private const string Ooze = "OozeID";

    private static readonly string[] Party = [Axe, Heal];

    private static string J(string text) => text.Replace('\'', '"');

    private static string Event(string type, string fields) => J($"{{'v':1,'kind':'event','data':{{'$type':'{type}',{fields}}}}}");

    private static string HitOnOoze(string attacker, int taken, int health, int round, string guid = "o1", string attackerType = "Player", string cause = "PlayerAttack", string victimType = "Enemy") =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{Ooze}','ActorType':'{victimType}','ActorGuid':'{guid}','ActedOnByClassID':'{attacker}','ActedOnType':'{attackerType}','DamageTaken':{taken},'CauseOfDamage':'{cause}','Health':{health},'Round':{round}");

    private static string HitOnHero(string hero, int taken, int shielded, int round) =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{hero}','ActorType':'Player','ActorGuid':'{hero}-guid','ActedOnByClassID':'{Ooze}','ActedOnType':'Enemy','DamageTaken':{taken},'Shielded':{shielded},'CauseOfDamage':'EnemyAttack','Health':5,'Round':{round}");

    private static string Healed(string target, string healer, int amount, int round) =>
        Event("SEventActorHealed", $"'ActorClassID':'{target}','ActorType':'Player','ActedOnByClassID':'{healer}','ActedOnType':'Player','HealAmount':{amount},'Health':8,'Round':{round}");

    private static string Condition(string condition, string applier, int round) =>
        Event("SEventAbilityCondition", $"'AbilitySubType':'ApplyToActor','AbilityType':'{condition}','ActorClassID':'{applier}','ActorType':'Player','ActedOnByClassID':'{Ooze}','ActedOnType':'Enemy','Round':{round}");

    private static string Applied(string guid, int round) =>
        Event("SEventActor", $"'ActorSubType':'ActorApplyNegativeCondition','ActorType':'Enemy','ActorGuid':'{guid}','ActorClassID':'{Ooze}','Round':{round}");

    private static string PoisonedHit(string guid, int taken, int health, int poison, int round) =>
        Event("SEventActorDamaged", $"'DamageTaken':{taken},'CauseOfDamage':'Attack','ActorType':'Enemy','ActorGuid':'{guid}','ActorClassID':'{Ooze}','Health':{health},'PoisonDamage':{poison},'ActedOnByClassID':'{Axe}','ActedOnType':'Player','Round':{round}");

    private static System.Collections.Immutable.ImmutableDictionary<string, System.Collections.Immutable.ImmutableDictionary<string, int>> Stats(params string[] lines)
    {
        var events = JournalReader.Read(lines).Events;
        return RecordStats.Of(events, ScenarioStats.From(events), ConditionLedger.From(events), Party);
    }

    // ---- the stat names ----

    [Fact]
    public void Every_stat_is_listed_once_in_the_order_the_tile_shows_them()
    {
        Assert.Equal(11, RecordStat.All.Length);
        Assert.Equal(RecordStat.All.Length, RecordStat.All.Distinct().Count());
        Assert.Equal(RecordStat.Damage, RecordStat.All[0]);
    }

    [Fact]
    public void Only_the_biggest_hit_and_the_busiest_round_are_maxima()
    {
        Assert.Equal(
            [RecordStat.BiggestHit, RecordStat.DamageInRound],
            RecordStat.All.Where(RecordStat.IsMaximum).OrderBy(stat => stat, StringComparer.Ordinal));
    }

    [Fact]
    public void Two_halves_of_a_scenario_add_up_a_total_and_keep_the_larger_of_a_maximum()
    {
        Assert.Equal(11, RecordStat.Combine(RecordStat.Damage, 4, 7));
        Assert.Equal(7, RecordStat.Combine(RecordStat.BiggestHit, 4, 7));
        Assert.Equal(7, RecordStat.Combine(RecordStat.DamageInRound, 7, 4));
    }

    // ---- what a character did ----

    [Fact]
    public void Damage_is_the_effective_damage_and_a_kill_is_counted_once()
    {
        var stats = Stats(HitOnOoze(Axe, 5, 3, 1), HitOnOoze(Axe, 6, -2, 2));

        var axe = stats[Axe];
        Assert.Equal(9, axe[RecordStat.Damage]);
        Assert.Equal(1, axe[RecordStat.Kills]);
    }

    [Fact]
    public void A_kill_before_the_monster_acted_is_counted_when_the_game_says_so()
    {
        var stats = Stats(HitOnOoze(Axe, 5, 0, 1).Replace("}}", ",\"PlayedThisRound\":false}}", StringComparison.Ordinal));

        Assert.Equal(1, stats[Axe][RecordStat.KillsBeforeAct]);
    }

    [Fact]
    public void The_biggest_hit_leaves_out_the_overkill()
    {
        var stats = Stats(HitOnOoze(Axe, 4, 4, 1), HitOnOoze(Axe, 9, -3, 1, guid: "o2"), HitOnOoze(Axe, 5, 1, 2, guid: "o3"));

        Assert.Equal(6, stats[Axe][RecordStat.BiggestHit]);
    }

    [Fact]
    public void The_busiest_round_is_the_most_damage_done_in_one_round()
    {
        var stats = Stats(HitOnOoze(Axe, 4, 4, 1), HitOnOoze(Axe, 3, 1, 2, guid: "o2"), HitOnOoze(Axe, 4, 5, 2, guid: "o3"));

        Assert.Equal(7, stats[Axe][RecordStat.DamageInRound]);
    }

    [Fact]
    public void A_summons_hits_are_not_a_characters_biggest_hit()
    {
        var stats = Stats(HitOnOoze("PupID", 8, 2, 1, attackerType: "HeroSummon"));

        Assert.Equal(0, stats[Axe][RecordStat.BiggestHit]);
        Assert.Equal(0, stats[Axe][RecordStat.Damage]);
    }

    [Fact]
    public void A_hit_on_an_ally_or_by_a_card_on_its_own_character_is_not_a_hit_on_a_monster()
    {
        var stats = Stats(HitOnOoze(Axe, 4, 6, 1, victimType: "Ally"), HitOnOoze(Axe, 3, 6, 1, cause: "Self"));

        Assert.Equal(0, stats[Axe][RecordStat.BiggestHit]);
    }

    [Fact]
    public void Healing_adds_what_it_gave_others_and_itself_and_shielding_what_the_shields_took()
    {
        var stats = Stats(Healed(Axe, Heal, 3, 1), Healed(Heal, Heal, 2, 1), HitOnHero(Axe, 1, 4, 2));

        Assert.Equal(5, stats[Heal][RecordStat.Healing]);
        Assert.Equal(4, stats[Axe][RecordStat.Shielded]);
        Assert.Equal(1, stats[Axe][RecordStat.DamageTaken]);
    }

    [Fact]
    public void Condition_damage_is_credited_to_the_one_who_put_the_condition_on()
    {
        var stats = Stats(Condition("Poison", Heal, 1), Applied("g1", 1), PoisonedHit("g1", 4, 6, 1, 1), PoisonedHit("g1", 3, 3, 1, 2));

        Assert.Equal(2, stats[Heal][RecordStat.ConditionDamage]);
        Assert.Equal(0, stats[Axe][RecordStat.ConditionDamage]);
    }

    [Fact]
    public void A_character_who_did_nothing_has_every_stat_at_zero()
    {
        var stats = Stats(HitOnOoze(Axe, 4, 4, 1));

        Assert.Equal(RecordStat.All.Length, stats[Heal].Count);
        Assert.All(stats[Heal].Values, value => Assert.Equal(0, value));
    }

    [Fact]
    public void Only_the_characters_asked_for_appear()
    {
        var events = JournalReader.Read([HitOnOoze(Axe, 4, 4, 1)]).Events;

        var stats = RecordStats.Of(events, ScenarioStats.From(events), ConditionLedger.From(events), [Axe]);

        Assert.Equal([Axe], stats.Keys);
    }
}
