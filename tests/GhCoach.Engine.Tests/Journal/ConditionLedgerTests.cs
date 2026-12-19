using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Who put Poison and Wound on whom, for how long, and what each did (docs/phase-4-review-plan.md §4i, I1 and I2), on events written by hand
/// in the shape of the real ones (journal 2026-11-25-journal-23744, lines 1180 to 1182 and 104).
/// </summary>
public sealed class ConditionLedgerTests
{
    private static readonly ActorKey Plagueherald = new("PlagueheraldID", "Player");
    private static readonly ActorKey Brute = new("BruteID", "Player");
    private static readonly ActorKey Cragheart = new("CragheartID", "Player");
    private static readonly ActorKey Hound = new("HoundEliteID", "Enemy");

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    /// <summary>The game's condition event: the applier and the class it is put on, with no GUID.</summary>
    private static string Condition(string condition, string applier, string applierType, string targetClass, string targetType, int round) =>
        Event("SEventAbilityCondition", $"\"AbilitySubType\":\"ApplyToActor\",\"AbilityType\":\"{condition}\",\"ActorClassID\":\"{applier}\",\"ActorType\":\"{applierType}\",\"ActedOnByClassID\":\"{targetClass}\",\"ActedOnType\":\"{targetType}\",\"Round\":{round}");

    /// <summary>The event that follows it, with the target's GUID (and, from plugin 0.4.0, the conditions it now has).</summary>
    private static string Applied(string targetClass, string guid, string targetType, int round, string? names = null) =>
        Event("SEventActor", $"\"ActorSubType\":\"ActorApplyNegativeCondition\",\"ActorType\":\"{targetType}\",\"ActorGuid\":\"{guid}\",\"ActorClassID\":\"{targetClass}\",\"Round\":{round}" + (names is null ? "" : $",\"NegativeConditions\":{names}"));

    private static string Hit(string victimClass, string guid, string victimType, int taken, int health, int poison, int round) =>
        Event("SEventActorDamaged", $"\"DamageTaken\":{taken},\"CauseOfDamage\":\"Attack\",\"ActorType\":\"{victimType}\",\"ActorGuid\":\"{guid}\",\"ActorClassID\":\"{victimClass}\",\"Health\":{health},\"PoisonDamage\":{poison},\"ActedOnByClassID\":\"BerserkerID\",\"ActedOnType\":\"Player\",\"Round\":{round}");

    private static string Tick(string victimClass, string guid, string victimType, int taken, int health, int round, string? attackerClass = null, string attackerType = "Player") =>
        Event("SEventActorDamaged", $"\"DamageTaken\":{taken},\"CauseOfDamage\":\"Wound\",\"AbilityType\":\"Wound\",\"ActorType\":\"{victimType}\",\"ActorGuid\":\"{guid}\",\"ActorClassID\":\"{victimClass}\",\"Health\":{health},\"PoisonDamage\":0,\"Round\":{round}"
            + (attackerClass is null ? "" : $",\"ActedOnByClassID\":\"{attackerClass}\",\"ActedOnType\":\"{attackerType}\""));

    private static string Cure(string targetClass, string guid, string targetType, string flag, int round) =>
        Event("SEventActorHealed", $"\"HealAmount\":0,\"{flag}\":true,\"ActorType\":\"{targetType}\",\"ActorGuid\":\"{guid}\",\"ActorClassID\":\"{targetClass}\",\"Round\":{round}");

    private static string Live(int round, string guid, string conditions) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Select\",\"round\":{round},\"players\":[],\"heroSummons\":[],\"elements\":{{}},\"monsters\":[{{\"class\":\"HoundEliteID\",\"faction\":\"enemy\",\"tile\":[1,1],\"guid\":\"{guid}\",\"health\":5,\"conditions\":{conditions}}}]}}";

    private static IReadOnlyList<JournalEvent> Lines(params string[] lines) => JournalReader.Read(lines).Events;

    private static ConditionReport Ledger(params string[] lines) => ConditionLedger.From(Lines(lines));

    private static ConditionRow Row(ConditionReport report, ActorKey applier, string condition, bool onHostile = true) =>
        Assert.Single(report.Rows, row => row.Applier == applier && row.Condition == condition && row.OnHostile == onHostile);

    [Fact]
    public void Poison_put_on_a_monster_credits_the_poisoner_with_the_part_of_each_hit_that_poison_added()
    {
        var report = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Hit("HoundEliteID", "g1", "Enemy", 4, 6, 1, 1),
            Hit("HoundEliteID", "g1", "Enemy", 3, 3, 1, 2));

        var row = Row(report, Plagueherald, "Poison");
        Assert.Equal((1, 2, 2, 0), (row.PutOn, row.RoundsActive, row.Damage, row.Cured));
        Assert.Equal(1.0, row.PerRound);
    }

    [Fact]
    public void Poison_damage_is_never_more_than_the_part_of_the_hit_that_was_left_to_do()
    {
        // 2 taken but 1 of it beyond the health: only 1 was effective, so Poison's 2 is cut to 1. The kill ends the condition.
        var report = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Hit("HoundEliteID", "g1", "Enemy", 2, -1, 2, 1));

        var row = Row(report, Plagueherald, "Poison");
        Assert.Equal((1, 1, 0), (row.Damage, row.RoundsActive, row.Cured));
    }

    [Fact]
    public void A_heal_that_removes_the_condition_ends_it_and_counts_as_a_cure()
    {
        var report = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Hit("HoundEliteID", "g1", "Enemy", 4, 6, 1, 2),
            Cure("HoundEliteID", "g1", "Enemy", "PoisonRemoved", 3),
            Hit("HoundEliteID", "g1", "Enemy", 4, 2, 0, 4));

        var row = Row(report, Plagueherald, "Poison");
        Assert.Equal((1, 3, 1, 1), (row.PutOn, row.RoundsActive, row.Damage, row.Cured));
    }

    [Fact]
    public void A_condition_that_never_took_hold_on_an_immune_target_is_dropped()
    {
        var report = Ledger(
            Condition("Wound", "BruteID", "Player", "HoundEliteID", "Enemy", 1),
            Event("SEventRound", "\"Round\":1"),
            Applied("HoundEliteID", "g1", "Enemy", 1));

        Assert.Empty(report.Rows);
    }

    [Fact]
    public void An_application_for_another_class_does_not_pair_with_it()
    {
        var report = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("OozeID", "g9", "Enemy", 1),
            Hit("OozeID", "g9", "Enemy", 4, 6, 1, 1));

        Assert.DoesNotContain(report.Rows, row => row.PutOn > 0);
    }

    [Fact]
    public void The_conditions_a_plugin_0_4_0_lists_confirm_the_pairing()
    {
        var applied = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1, "[\"Poison\"]"));
        var other = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1, "[\"Muddle\"]"));

        Assert.Equal(1, Row(applied, Plagueherald, "Poison").PutOn);
        Assert.Empty(other.Rows);
    }

    [Fact]
    public void A_wound_tick_is_credited_to_the_attacker_the_tick_names()
    {
        var report = Ledger(
            Condition("Wound", "BruteID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Tick("HoundEliteID", "g1", "Enemy", 1, 5, 2, "BruteID"));

        Assert.Equal(1, Row(report, Brute, "Wound").Damage);
    }

    [Fact]
    public void A_wound_tick_without_an_attacker_goes_to_whoever_last_wounded_the_figure()
    {
        var report = Ledger(
            Condition("Wound", "BruteID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Condition("Wound", "CragheartID", "Player", "HoundEliteID", "Enemy", 2),
            Applied("HoundEliteID", "g1", "Enemy", 2),
            Tick("HoundEliteID", "g1", "Enemy", 1, 5, 3));

        // The second wound took over the first: the Brute's lasted from round 1 up to, not including, round 2.
        var brute = Row(report, Brute, "Wound");
        var cragheart = Row(report, Cragheart, "Wound");
        Assert.Equal((1, 1, 0), (brute.PutOn, brute.RoundsActive, brute.Damage));
        Assert.Equal((1, 2, 1), (cragheart.PutOn, cragheart.RoundsActive, cragheart.Damage));
    }

    [Fact]
    public void A_wound_tick_nobody_can_be_blamed_for_goes_to_unknown()
    {
        var report = Ledger(Tick("HoundEliteID", "g1", "Enemy", 1, 5, 2));

        Assert.Equal(1, Row(report, ConditionLedger.Unknown, "Wound").Damage);
    }

    [Fact]
    public void A_monsters_poison_and_wound_on_your_side_are_kept_apart_from_the_partys()
    {
        var report = Ledger(
            Condition("Poison", "HoundEliteID", "Enemy", "SoothsingerID", "Player", 1),
            Applied("SoothsingerID", "p1", "Player", 1),
            Hit("SoothsingerID", "p1", "Player", 3, 9, 1, 1),
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Hit("HoundEliteID", "g1", "Enemy", 3, 4, 1, 1));

        Assert.Equal(1, Row(report, Hound, "Poison", onHostile: false).Damage);
        Assert.Equal(1, Row(report, Plagueherald, "Poison", onHostile: true).Damage);
        Assert.Single(report.OnYourSide);
        Assert.Single(report.OnMonsters);
    }

    [Fact]
    public void Damage_to_yourself_from_your_own_cards_is_not_a_conditions_damage()
    {
        var report = Ledger(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Event("SEventActorDamaged", "\"DamageTaken\":3,\"CauseOfDamage\":\"Self\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"g1\",\"ActorClassID\":\"HoundEliteID\",\"Health\":4,\"PoisonDamage\":1,\"Round\":1"));

        Assert.Equal(0, Row(report, Plagueherald, "Poison").Damage);
    }

    [Fact]
    public void A_condition_gone_from_the_next_round_starts_live_line_was_removed_by_a_card()
    {
        var events = Lines(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Event("SEventRound", "\"Round\":3"));
        var gone = new ConditionCheckpoint(3, JournalReader.Read([Live(3, "g1", "[]")]).Events.Single());
        var there = new ConditionCheckpoint(3, JournalReader.Read([Live(3, "g1", "[{\"name\":\"Poison\",\"rounds\":0}]")]).Events.Single());

        var removed = Row(ConditionLedger.From(events, [gone]), Plagueherald, "Poison");
        var kept = Row(ConditionLedger.From(events, [there]), Plagueherald, "Poison");

        Assert.Equal((2, 1), (removed.RoundsActive, removed.Cured));
        Assert.Equal((3, 0), (kept.RoundsActive, kept.Cured));
    }

    [Fact]
    public void A_live_line_from_the_round_it_was_put_on_in_does_not_count_as_a_removal()
    {
        var events = Lines(
            Condition("Poison", "PlagueheraldID", "Player", "HoundEliteID", "Enemy", 2),
            Applied("HoundEliteID", "g1", "Enemy", 2));
        var before = new ConditionCheckpoint(2, JournalReader.Read([Live(2, "g1", "[]")]).Events.Single());

        var row = Row(ConditionLedger.From(events, [before]), Plagueherald, "Poison");

        Assert.Equal(0, row.Cured);
    }

    [Fact]
    public void A_figure_that_dies_ends_its_conditions_without_a_cure()
    {
        var report = Ledger(
            Condition("Wound", "BruteID", "Player", "HoundEliteID", "Enemy", 1),
            Applied("HoundEliteID", "g1", "Enemy", 1),
            Hit("HoundEliteID", "g1", "Enemy", 5, 0, 0, 2));

        var row = Row(report, Brute, "Wound");
        Assert.Equal((2, 0), (row.RoundsActive, row.Cured));
    }

    [Fact]
    public void A_journal_with_no_conditions_has_an_empty_ledger()
    {
        Assert.Empty(Ledger(Hit("HoundEliteID", "g1", "Enemy", 4, 6, 0, 1)).Rows);
    }
}
