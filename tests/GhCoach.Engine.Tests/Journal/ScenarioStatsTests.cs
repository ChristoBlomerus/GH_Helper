using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Replays the plugin's journal into per-actor stats (docs/game-internals.md §4.4). The event shapes below are the ones seen in a real
/// run on 2026-11-19; class IDs are invented. In a damage event the actor is the victim and ActedOnBy is the attacker.
/// </summary>
public sealed class ScenarioStatsTests
{
    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    private static string Damage(string victim, string victimType, string attacker, string attackerType, int taken, string cause = "EnemyAttack", int avoided = 0, int shielded = 0, int itemShielded = 0, int round = 1, int? health = null) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"{victimType}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"{cause}\",\"Avoided\":{avoided},\"Shielded\":{shielded},\"ItemShielded\":{itemShielded},\"Round\":{round}" + (health is { } left ? $",\"Health\":{left}" : ""));

    private static string Heal(string target, string healer, int amount, int round = 1) =>
        Event("SEventActorHealed", $"\"ActorClassID\":\"{target}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"Player\",\"HealAmount\":{amount},\"Round\":{round}");

    private static string Modifier(string actor, int pre, int final, int round = 1) =>
        Event("SEventAttackModifier", $"\"ActorClass\":\"{actor}\",\"ActorType\":\"Player\",\"PreModifierAttackStrength\":{pre},\"FinalAttackStrength\":{final},\"Round\":{round}");

    private static ScenarioReport Replay(params string[] lines) => ScenarioStats.From(JournalReader.Read(lines).Events);

    private static ActorStats Of(ScenarioReport report, string classId, string type = "Player") => report.Actors[new ActorKey(classId, type)];

    [Fact]
    public void Credits_damage_to_the_attacker_not_the_victim()
    {
        var report = Replay(
            Damage("Boss", "Enemy", "Axe", "Player", 3),
            Damage("Boss", "Enemy", "Axe", "Player", 5),
            Damage("Boss", "Enemy", "Pup", "HeroSummon", 4));

        Assert.Equal(8, Of(report, "Axe").DamageDealt);
        Assert.Equal(4, Of(report, "Pup", "HeroSummon").DamageDealt);
        Assert.Equal(12, report.TotalDamageDealt);
        Assert.Equal(12, Of(report, "Boss", "Enemy").DamageTaken);
    }

    [Fact]
    public void Splits_overkill_from_effective_damage_using_the_health_left_after_the_hit()
    {
        // Health is the victim's health after the hit and goes below zero on a kill: 16 taken, -3 left means 3 was wasted.
        var report = Replay(
            Damage("Boss", "Enemy", "Axe", "Player", 16, health: -3),
            Damage("Boss", "Enemy", "Axe", "Player", 4, health: 6),
            Damage("Boss", "Enemy", "Pup", "HeroSummon", 3, health: -2));

        var axe = Of(report, "Axe");
        Assert.Equal((20, 3, 17), (axe.DamageDealt, axe.Overkill, axe.EffectiveDamage));
        Assert.Equal((3, 2, 1), (Of(report, "Pup", "HeroSummon").DamageDealt, Of(report, "Pup", "HeroSummon").Overkill, Of(report, "Pup", "HeroSummon").EffectiveDamage));
        Assert.Equal((23, 5, 18), (report.TotalDamageDealt, report.TotalOverkill, report.TotalEffectiveDamage));
    }

    [Fact]
    public void Counts_no_overkill_when_the_health_is_missing_or_the_target_survived()
    {
        var report = Replay(Damage("Boss", "Enemy", "Axe", "Player", 5), Damage("Boss", "Enemy", "Axe", "Player", 5, health: 0));

        Assert.Equal(0, report.TotalOverkill);
        Assert.Equal(10, report.TotalEffectiveDamage);
    }

    [Fact]
    public void Counts_self_damage_apart_from_damage_taken_from_enemies()
    {
        var report = Replay(
            Damage("Axe", "Player", "Axe", "Player", 2, cause: "Self"),
            Damage("Axe", "Player", "Boss", "Enemy", 7));

        var axe = Of(report, "Axe");
        Assert.Equal(2, axe.SelfDamage);
        Assert.Equal(7, axe.DamageTaken);
        Assert.Equal(0, axe.DamageDealt);
    }

    [Fact]
    public void Counts_damage_prevented_by_shields_items_and_card_negation()
    {
        // Shielded 3 is the card's 1 and the item's 2: the game adds the item's part into it, and ItemShielded repeats it.
        var report = Replay(
            Damage("Axe", "Player", "Boss", "Enemy", 5, shielded: 3, itemShielded: 2),
            Damage("Axe", "Player", "Boss", "Enemy", 0, avoided: 17, round: 2));

        Assert.Equal(20, Of(report, "Axe").DamagePrevented);
        Assert.Equal(5, Of(report, "Axe").DamageTaken);
    }

    [Fact]
    public void Counts_a_hit_by_a_character_or_a_hero_summon_as_the_partys_but_not_an_escorts_or_a_second_factions()
    {
        var report = Replay(
            Damage("Boss", "Enemy", "Axe", "Player", 3),
            Damage("Boss", "Enemy", "Captive", "Ally", 15),
            Damage("Boss", "Enemy", "Raider", "Enemy2", 6),
            Damage("Raider", "Enemy2", "Axe", "Player", 4, round: 2),
            Damage("Raider", "Enemy2", "Pup", "HeroSummon", 2, round: 2));

        Assert.Equal(9, report.TotalDamageDealt); // 3 on the boss, then 4 and 2 on the second faction's raider
        Assert.Equal(new[] { (1, 3), (2, 6) }, report.DamageDealtByRound.Select(pair => (pair.Key, pair.Value)));
        Assert.Equal(new[] { (1, 3), (2, 6) }, report.EffectiveDamageByRound.Select(pair => (pair.Key, pair.Value)));
        Assert.False(report.Actors.ContainsKey(new ActorKey("Captive", "Ally")) && report.Actors[new ActorKey("Captive", "Ally")].DamageDealt > 0);
        Assert.Equal(7, Of(report, "Axe").DamageDealt);
    }

    [Fact]
    public void Counts_only_the_hits_of_the_classes_it_is_told_are_the_party()
    {
        // A command makes a monster act as a player; whatever type its event carries, its class is not the party's.
        var events = JournalReader.Read(
        [
            Damage("Boss", "Enemy", "Axe", "Player", 3),
            Damage("Boss", "Enemy", "BanditGuard", "Player", 5),
        ]).Events;

        var report = ScenarioStats.From(events, partyClasses: System.Collections.Immutable.ImmutableHashSet.Create("Axe"));

        Assert.Equal(3, report.TotalDamageDealt);
        Assert.False(report.Actors.ContainsKey(new ActorKey("BanditGuard", "Player")) && report.Actors[new ActorKey("BanditGuard", "Player")].DamageDealt > 0);
    }

    [Fact]
    public void Adds_an_event_with_no_actor_type_to_no_one()
    {
        var report = Replay(
            Event("SEventActorDamaged", "\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"Axe\",\"DamageTaken\":3,\"Round\":1"),
            Event("SEventActorHealed", "\"ActorClassID\":\"Axe\",\"HealAmount\":4,\"Round\":1"),
            Event("SEventActorEarnedAbilityXP", "\"ActorClassID\":\"Axe\",\"XPEarned\":2,\"Round\":1"),
            Event("SEventAttackModifier", "\"ActorClass\":\"Axe\",\"PreModifierAttackStrength\":3,\"FinalAttackStrength\":5,\"Round\":1"));

        Assert.DoesNotContain(report.Actors.Keys, key => key.ClassId == "Axe");
        Assert.Equal(0, report.TotalDamageDealt);
    }

    [Fact]
    public void Separates_healing_given_to_others_from_self_healing()
    {
        var report = Replay(Heal("Axe", "Axe", 5), Heal("Axe", "Doc", 3), Heal("Doc", "Doc", 1), Heal("Axe", "Doc", 0));

        var doc = Of(report, "Doc");
        Assert.Equal((3, 1), (doc.HealingGiven, doc.HealingSelf));
        Assert.Equal(3, Of(report, "Axe").HealingReceived);
        Assert.Equal(5, Of(report, "Axe").HealingSelf);
    }

    [Fact]
    public void Averages_the_effect_of_attack_modifiers_per_attacker()
    {
        var report = Replay(Modifier("Axe", 4, 3), Modifier("Axe", 2, 4), Modifier("Axe", 3, 3));

        var axe = Of(report, "Axe");
        Assert.Equal(3, axe.Attacks);
        Assert.Equal(1, axe.ModifierTotal);
        Assert.Equal(1.0 / 3, axe.ModifierAverage, 12);
    }

    [Fact]
    public void Measures_the_modifier_before_the_targets_shield_took_its_part()
    {
        // Base 3 and a +2 card is 5; the target's Shield 2 leaves a final of 3. The cards gave +2, not 0.
        var shielded = Event("SEventAttackModifier", "\"ActorClass\":\"Axe\",\"ActorType\":\"Player\",\"PreModifierAttackStrength\":3,\"FinalAttackStrength\":3,\"TargetActorShield\":2,\"FinalPierce\":0,\"UsedAttackModifierStrings\":[\"+2\"],\"Round\":1");

        Assert.Equal(2, Of(Replay(shielded), "Axe").ModifierTotal);
    }

    [Fact]
    public void Splits_damage_by_round()
    {
        var report = Replay(Damage("Boss", "Enemy", "Axe", "Player", 3, round: 1), Damage("Boss", "Enemy", "Axe", "Player", 4, round: 2), Damage("Boss", "Enemy", "Axe", "Player", 2, round: 2));

        Assert.Equal(new[] { (1, 3), (2, 6) }, report.DamageDealtByRound.Select(pair => (pair.Key, pair.Value)));
    }

    [Fact]
    public void Splits_effective_damage_by_round_leaving_the_overkill_out()
    {
        var report = Replay(
            Event("SEventActorDamaged", "\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"b1\",\"ActedOnByClassID\":\"Axe\",\"ActedOnType\":\"Player\",\"DamageTaken\":5,\"Health\":-2,\"Round\":3"),
            Damage("Boss", "Enemy", "Axe", "Player", 4, round: 4));

        Assert.Equal(new[] { (3, 5), (4, 4) }, report.DamageDealtByRound.Select(pair => (pair.Key, pair.Value)));
        Assert.Equal(new[] { (3, 3), (4, 4) }, report.EffectiveDamageByRound.Select(pair => (pair.Key, pair.Value)));
        Assert.Equal(report.TotalEffectiveDamage, report.EffectiveDamageByRound.Values.Sum());
    }

    [Fact]
    public void Leaves_damage_with_an_unknown_round_out_of_the_round_split_but_in_the_total()
    {
        var report = Replay(Event("SEventActorDamaged", "\"ActorClassID\":\"Boss\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"Axe\",\"ActedOnType\":\"Player\",\"DamageTaken\":3"));

        Assert.Equal(3, report.TotalDamageDealt);
        Assert.Empty(report.DamageDealtByRound);
    }

    [Fact]
    public void Never_lets_a_negative_number_reduce_a_total()
    {
        var report = Replay(Damage("Boss", "Enemy", "Axe", "Player", -5), Heal("Axe", "Doc", -2));

        Assert.Equal(0, report.TotalDamageDealt);
        Assert.Equal(0, report.Actors.Values.Sum(actor => actor.HealingGiven + actor.HealingReceived));
    }

    [Fact]
    public void Ignores_events_it_does_not_use_and_missing_fields()
    {
        var report = Replay(
            "{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":1}",
            Event("SEventAction", "\"Round\":1"),
            Event("SEventActorDamaged", "\"Round\":1"));

        Assert.Equal(0, report.TotalDamageDealt);
    }
}
