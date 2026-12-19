using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Kills, kills before the monster acts, conversion, shield/negation split, wasted heals, cleanses, tank hits and XP
/// (docs/phase-1-plan.md §4.1). Class IDs are invented; the field names are the game's, seen in the real journals.
/// </summary>
public sealed class CombatMetricsTests
{
    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    /// <summary>A hit on an enemy by a player. <paramref name="played"/> null leaves the field out; <paramref name="health"/> null too.</summary>
    private static string Hit(string victim, string guid, int taken, int? health, int round = 1, bool? played = false, string attacker = "Axe", string attackerType = "Player", string? victimType = "Enemy", string cause = "EnemyAttack") =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"{victimType}\",\"ActorGuid\":\"{guid}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"{cause}\",\"Round\":{round}"
            + (health is { } left ? $",\"Health\":{left}" : "")
            + (played is { } did ? $",\"PlayedThisRound\":{(did ? "true" : "false")}" : ""));

    private static string Heal(string target, string healer, int amount, int? health = null, int? maxHealth = null, bool poison = false, bool wound = false, string targetType = "Player", string healerType = "Player") =>
        Event(
            "SEventActorHealed",
            $"\"ActorClassID\":\"{target}\",\"ActorType\":\"{targetType}\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"{healerType}\",\"HealAmount\":{amount},\"PoisonRemoved\":{(poison ? "true" : "false")},\"WoundRemoved\":{(wound ? "true" : "false")},\"Round\":1"
            + (health is { } now ? $",\"Health\":{now}" : "")
            + (maxHealth is { } max ? $",\"MaxHealth\":{max}" : ""));

    private static string Xp(string actor, int earned, int round = 1) =>
        Event("SEventActorEarnedAbilityXP", $"\"ActorClassID\":\"{actor}\",\"ActorType\":\"Player\",\"XPEarned\":{earned},\"Round\":{round}");

    private static ScenarioReport Replay(IEnumerable<string> lines, int? currentRound = null, bool finished = false) =>
        ScenarioStats.From(JournalReader.Read(lines).Events, currentRound, finished);

    private static ActorStats Of(ScenarioReport report, string classId, string type = "Player") => report.Actors[new ActorKey(classId, type)];

    // ---- kills ----

    [Fact]
    public void Credits_a_kill_to_the_attacker_of_the_first_lethal_hit_on_each_monster()
    {
        var report = Replay(
        [
            Hit("Guard", "g1", 4, health: 2, attacker: "Axe"),
            Hit("Guard", "g1", 3, health: -1, attacker: "Pup", attackerType: "HeroSummon"),
            Hit("Guard", "g2", 5, health: 0, attacker: "Axe"),
        ]);

        Assert.Equal(1, Of(report, "Pup", "HeroSummon").Kills);
        Assert.Equal(1, Of(report, "Axe").Kills);
        Assert.Equal(2, report.TotalKills);
    }

    [Fact]
    public void Counts_a_monster_only_once_even_if_it_is_hit_again_after_dying()
    {
        var report = Replay([Hit("Guard", "g1", 3, health: -1), Hit("Guard", "g1", 2, health: -3)]);

        Assert.Equal(1, Of(report, "Axe").Kills);
    }

    [Fact]
    public void Claims_no_kill_without_the_health_after_the_hit_or_for_a_survivor_or_a_card_cost()
    {
        var report = Replay(
        [
            Hit("Guard", "g1", 3, health: null),
            Hit("Guard", "g2", 3, health: 4),
            Hit("Axe", "p1", 2, health: -1, attacker: "Axe", victimType: "Player", cause: "Self"),
        ]);

        Assert.Equal(0, report.TotalKills);
    }

    [Fact]
    public void Counts_a_lethal_hit_without_a_monster_id_as_its_own_kill()
    {
        var lines = new[]
        {
            Event("SEventActorDamaged", "\"ActorClassID\":\"Guard\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"Axe\",\"ActedOnType\":\"Player\",\"DamageTaken\":3,\"Health\":-1,\"Round\":1"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"Guard\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"Axe\",\"ActedOnType\":\"Player\",\"DamageTaken\":3,\"Health\":-2,\"Round\":1"),
        };

        Assert.Equal(2, Replay(lines).TotalKills);
    }

    // ---- kills before act ----

    [Fact]
    public void Counts_a_kill_before_act_only_when_the_monster_is_known_not_to_have_acted()
    {
        var report = Replay(
        [
            Hit("Guard", "g1", 3, health: 0, played: false),
            Hit("Guard", "g2", 3, health: 0, played: true),
            Hit("Guard", "g3", 3, health: 0, played: null),
        ]);

        var axe = Of(report, "Axe");
        Assert.Equal((3, 1), (axe.Kills, axe.KillsBeforeAct));
    }

    // ---- conversion ----

    [Fact]
    public void Converts_damage_on_a_monster_that_dies_the_same_round_or_the_next()
    {
        var report = Replay(
            [Hit("Guard", "g1", 3, health: 4, round: 1), Hit("Guard", "g1", 4, health: 0, round: 1), Hit("Guard", "g2", 5, health: 3, round: 1), Hit("Guard", "g2", 3, health: 0, round: 2)],
            currentRound: 2);

        var axe = Of(report, "Axe");
        Assert.Equal((15, 15), (axe.DamageSettled, axe.DamageConverted));
        Assert.Equal(1.0, axe.Conversion);
    }

    [Fact]
    public void Leaves_damage_unsettled_while_the_monster_can_still_die_in_the_next_round()
    {
        var report = Replay([Hit("Guard", "g1", 6, health: 4, round: 1)], currentRound: 2);

        Assert.Equal((0, 0), (Of(report, "Axe").DamageSettled, Of(report, "Axe").DamageConverted));
        Assert.Null(Of(report, "Axe").Conversion);
    }

    [Fact]
    public void Settles_damage_that_did_not_kill_in_time_once_the_next_round_is_over()
    {
        var hits = new[] { Hit("Guard", "g1", 6, health: 4, round: 1), Hit("Guard", "g1", 4, health: 0, round: 3) };

        var axe = Of(Replay(hits, currentRound: 3), "Axe");

        // Round 1 damage (6) is settled now and never converted (the monster died in round 3); the lethal round 3 hit (4) converts itself.
        Assert.Equal((10, 4), (axe.DamageSettled, axe.DamageConverted));
        Assert.Equal(0.4, axe.Conversion);
    }

    [Fact]
    public void Settles_everything_when_the_scenario_is_finished()
    {
        var report = Replay([Hit("Guard", "g1", 6, health: 4, round: 1)], currentRound: 1, finished: true);

        var axe = Of(report, "Axe");
        Assert.Equal((6, 0), (axe.DamageSettled, axe.DamageConverted));
        Assert.Equal(0.0, axe.Conversion);
    }

    [Fact]
    public void Counts_effective_damage_not_overkill_in_conversion()
    {
        var report = Replay([Hit("Guard", "g1", 10, health: -4, round: 1)], currentRound: 1);

        Assert.Equal((6, 6), (Of(report, "Axe").DamageSettled, Of(report, "Axe").DamageConverted));
    }

    [Fact]
    public void Defaults_the_current_round_to_the_latest_round_in_the_events()
    {
        var report = Replay([Hit("Guard", "g1", 5, health: 5, round: 1), Hit("Rat", "r1", 1, health: 5, round: 3)]);

        Assert.Equal((5, 0), (Of(report, "Axe").DamageSettled, Of(report, "Axe").DamageConverted));
    }

    // ---- shielded / negated / tank ----

    [Fact]
    public void Splits_prevented_damage_into_shields_and_cards_lost_and_keeps_the_sum()
    {
        // The game's Shielded already includes the items' part: it is 2 from the card and 3 from the item, and ItemShielded repeats the 3.
        var line = Event("SEventActorDamaged", "\"ActorClassID\":\"Axe\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Guard\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":1,\"Shielded\":5,\"ItemShielded\":3,\"Avoided\":4,\"Round\":1");

        var axe = Of(Replay([line]), "Axe");

        Assert.Equal((5, 4, 9), (axe.DamageShielded, axe.DamageNegated, axe.DamagePrevented));
    }

    [Fact]
    public void Counts_an_items_shield_once_because_the_games_shielded_already_holds_it()
    {
        var line = Event("SEventActorDamaged", "\"ActorClassID\":\"Axe\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"Guard\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":1,\"Shielded\":3,\"ItemShielded\":1,\"Round\":1");

        Assert.Equal(3, Of(Replay([line]), "Axe").DamageShielded);
    }

    [Fact]
    public void Counts_enemy_hits_on_the_party_for_tank_share_but_not_a_cards_own_cost_or_friendly_hits()
    {
        var report = Replay(
        [
            Hit("Axe", "p1", 3, health: 10, victimType: "Player", attacker: "Guard", attackerType: "Enemy"),
            Hit("Axe", "p1", 0, health: 10, victimType: "Player", attacker: "Guard", attackerType: "Enemy"),
            Hit("Pup", "s1", 2, health: 5, victimType: "HeroSummon", attacker: "Guard", attackerType: "Enemy"),
            Hit("Axe", "p1", 2, health: 8, victimType: "Player", attacker: "Axe", attackerType: "Player", cause: "Self"),
            Hit("Guard", "g1", 2, health: 5),
        ]);

        var axe = Of(report, "Axe");
        Assert.Equal((2, 3), (axe.EnemyHitsTaken, axe.EnemyDamageTaken));
        Assert.Equal((1, 2), (Of(report, "Pup", "HeroSummon").EnemyHitsTaken, Of(report, "Pup", "HeroSummon").EnemyDamageTaken));
        Assert.Equal(3, report.PartyEnemyHitsTaken);
        Assert.Equal(5, report.PartyEnemyDamageTaken);
    }

    // ---- healing quality ----

    [Fact]
    public void Counts_a_heal_on_a_full_health_target_that_removes_nothing_as_wasted()
    {
        var report = Replay(
        [
            Heal("Axe", "Doc", 0, health: 10, maxHealth: 10),
            Heal("Axe", "Doc", 0, health: 6, maxHealth: 10),
            Heal("Axe", "Doc", 0, health: 10, maxHealth: 10, poison: true),
            Heal("Axe", "Doc", 3, health: 10, maxHealth: 10),
        ]);

        Assert.Equal(1, Of(report, "Doc").WastedHeals);
    }

    [Fact]
    public void Counts_cleanses_by_who_cast_them_and_a_heal_can_be_both_landed_and_a_cleanse()
    {
        var report = Replay(
        [
            Heal("Axe", "Doc", 0, health: 10, maxHealth: 10, poison: true),
            Heal("Axe", "Doc", 2, health: 9, maxHealth: 10, wound: true),
            Heal("Axe", "Doc", 2, health: 9, maxHealth: 10),
        ]);

        var doc = Of(report, "Doc");
        Assert.Equal((2, 4), (doc.Cleanses, doc.HealingGiven));
    }

    [Fact]
    public void Credits_a_self_heal_that_is_wasted_to_the_same_actor()
    {
        var report = Replay([Heal("Axe", "Axe", 0, health: 10, maxHealth: 10)]);

        Assert.Equal(1, Of(report, "Axe").WastedHeals);
    }

    // ---- XP ----

    [Fact]
    public void Adds_up_ability_xp_per_character()
    {
        var report = Replay([Xp("Axe", 1), Xp("Axe", 2, round: 2), Xp("Doc", 1)]);

        Assert.Equal((3, 1), (Of(report, "Axe").Xp, Of(report, "Doc").Xp));
    }
}
