using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// Damage and Support in groups (docs/phase-4-play-plan.md §4n): a character, its summons, the monsters it controlled, and a total row. The
/// total adds the raw figures and works the ratios out from the sums.
/// </summary>
public sealed class RowGroupsTests
{
    private const int ControlCard = 146;

    private static YMapping Map(string key, YNode value) => new([KeyValuePair.Create<string, YNode>(key, value)]);

    /// <summary>Axe's card that makes the Pup, and the Mindthief's control card.</summary>
    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty
                .Add("AxeID", new CharacterClass("AxeID", "$Axe$", 10, [], null))
                .Add("MindID", new CharacterClass("MindID", "$Mind$", 10, [], null)),
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty
                .Add(5, new AbilityCard(5, "AxeID", "$Call$", "1", 30, CardPile.Discard, CardPile.Discard, new CardHalf([], 0, [], Map("Abilities", Map("TSummon", Map("Summon", new YScalar("PupID"))))), CardHalf.Empty))
                .Add(ControlCard, new AbilityCard(ControlCard, "MindID", "$Submit$", "1", 40, CardPile.Discard, CardPile.Discard, CardHalf.Empty, CardHalf.Empty)),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty
                .Add("PupID", new HeroSummon("PupID", "$Pup$", [], 5, 2, 2, 0, YMapping.Empty))
                .Add("StrayID", new HeroSummon("StrayID", "$Stray$", [], 5, 2, 2, 0, YMapping.Empty)),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty.With([KeyValuePair.Create("Axe", "Axe Thrower"), KeyValuePair.Create("Mind", "Mindthief"), KeyValuePair.Create("Pup", "Loyal Pup"), KeyValuePair.Create("Stray", "Stray")]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    private static string Spawn(string classId, string type) =>
        Event("SEventActor", $"\"ActorSubType\":\"ActorInitialized\",\"ActorType\":\"{type}\",\"ActorGuid\":\"{classId}-guid\",\"ActorClassID\":\"{classId}\",\"Round\":1");

    private static string Hit(string attacker, string attackerType, int taken, int health, string guid, int card = 2147483647, string cardType = "None") =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"WolfID\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"{guid}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"Health\":{health},\"CauseOfDamage\":\"EnemyAttack\",\"CardID\":{card},\"CardType\":\"{cardType}\",\"Round\":1");

    private static OverlayState Build(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return OverlayStateBuilder.Build(segmenter.Current!, Rules(), RulesState.Loaded);
    }

    private static string[] Journal() =>
    [
        Spawn("AxeID", "Player"),
        Spawn("PupID", "HeroSummon"),
        Spawn("MindID", "Player"),
        Spawn("StrayID", "HeroSummon"),
        Hit("AxeID", "Player", 8, -4, "w1"), // 4 effective, 4 overkill: it killed
        Hit("PupID", "HeroSummon", 2, 6, "w2"),
        Hit("BonesID", "Enemy", 3, 2, "w3", ControlCard, "CharacterAbility"), // the Mindthief's card, a monster as the attacker
    ];

    [Fact]
    public void Puts_a_characters_summons_and_controlled_monsters_under_it_with_a_total_and_leaves_an_owner_less_summon_last()
    {
        var rows = Build(Journal()).Tiles.Damage.Rows;

        Assert.Equal(
            [("AxeID", "character", null), ("PupID", "summon", "AxeID"), ("AxeID", "total", null), ("MindID", "character", null), ("BonesID", "controlled", "MindID"), ("MindID", "total", null), ("StrayID", "summon", null)],
            rows.Select(row => (row.Id, row.Kind, row.Owner)));
        Assert.Equal([false, true, false, false, true, false, true], rows.Select(row => row.IsSummon));
    }

    [Fact]
    public void Names_a_total_after_its_character_and_a_controlled_monster_after_the_monster()
    {
        var rows = Build(Journal()).Tiles.Damage.Rows;

        Assert.Equal("Axe Thrower total", rows.Single(row => row is { Id: "AxeID", Kind: "total" }).Name);
        Assert.Equal("Mindthief total", rows.Single(row => row is { Id: "MindID", Kind: "total" }).Name);
        Assert.Equal("BonesID", rows.Single(row => row.Kind == "controlled").Name); // no monster rules in this database: the class ID
    }

    [Fact]
    public void A_characters_own_row_keeps_its_own_figures_and_the_total_adds_its_group_with_the_ratios_worked_out_from_the_sums()
    {
        var rows = Build(Journal()).Tiles.Damage.Rows;
        var axe = rows.Single(row => row is { Id: "AxeID", Kind: "character" });
        var pup = rows.Single(row => row.Id == "PupID");
        var total = rows.Single(row => row is { Id: "AxeID", Kind: "total" });

        Assert.Equal((4, 4, 0.5, 1), (axe.EffectiveDamage, axe.Overkill, axe.OverkillShare, axe.Kills));
        Assert.Equal((2, 0), (pup.EffectiveDamage, pup.Overkill));
        Assert.Equal((6, 4, 1), (total.EffectiveDamage, total.Overkill, total.Kills));
        Assert.Equal(0.4, total.OverkillShare); // 4 of the 10 dealt, not the average of 0.5 and 0
    }

    [Fact]
    public void A_controlled_monsters_damage_is_in_its_controllers_total_and_in_the_party_series()
    {
        var damage = Build(Journal()).Tiles.Damage;
        var bones = damage.Rows.Single(row => row.Kind == "controlled");
        var mindTotal = damage.Rows.Single(row => row is { Id: "MindID", Kind: "total" });
        var mind = damage.Rows.Single(row => row is { Id: "MindID", Kind: "character" });

        Assert.Equal(3, bones.EffectiveDamage);
        Assert.Equal(0, mind.EffectiveDamage); // the character's own row is the character's
        Assert.Equal(3, mindTotal.EffectiveDamage);
        Assert.Equal(4 + 2 + 3, damage.ByRound.Sum());
    }

    [Fact]
    public void A_character_with_nothing_under_it_has_no_total()
    {
        var rows = Build(Spawn("AxeID", "Player"), Spawn("MindID", "Player"), Hit("AxeID", "Player", 3, 5, "w1")).Tiles.Damage.Rows;

        Assert.Equal(["character", "character"], rows.Select(row => row.Kind));
    }

    [Fact]
    public void Support_groups_the_same_way_and_leaves_out_a_controlled_row_with_nothing_to_show()
    {
        var rows = Build(Journal()).Tiles.Support.Rows;

        Assert.Equal(
            [("AxeID", "character"), ("PupID", "summon"), ("AxeID", "total"), ("MindID", "character"), ("StrayID", "summon")],
            rows.Select(row => (row.Id, row.Kind)));
    }

    [Fact]
    public void Support_totals_add_the_raw_figures_so_the_tank_shares_of_a_group_add_up()
    {
        var segment = Build(
            Spawn("AxeID", "Player"),
            Spawn("PupID", "HeroSummon"),
            Spawn("MindID", "Player"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"WolfID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":4,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"PupID\",\"ActorType\":\"HeroSummon\",\"ActedOnByClassID\":\"WolfID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":2,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"MindID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"WolfID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":2,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"));
        var rows = segment.Tiles.Support.Rows;
        var axe = rows.Single(row => row is { Id: "AxeID", Kind: "character" });
        var pup = rows.Single(row => row.Id == "PupID");
        var total = rows.Single(row => row is { Id: "AxeID", Kind: "total" });

        Assert.Equal((4, 2, 6), (axe.TankDamage, pup.TankDamage, total.TankDamage));
        Assert.Equal(0.75, total.TankShareDamage); // 6 of the party's 8
        Assert.Equal(0.6667, total.TankShareHits); // 2 of the party's 3 hits
    }
}
