using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// One scenario segment (plus the rules data, if loaded) becomes the tiles the overlay shows (docs/phase-1-plan.md §4.2).
/// Class IDs are invented; the field names are the game's, as seen in the real journals.
/// </summary>
public sealed class OverlayStateBuilderTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    // ---- journal lines ----

    private static string Event(string type, string fields) => "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"" + type + "\"," + fields + "}}";

    private static string PhaseLine(string name, int round) => $"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}}}";

    private static string Hit(string victim, string guid, int taken, int? health, int round = 1, string attacker = "AxeID", string attackerType = "Player", bool played = false, int shielded = 0) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"{guid}\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"{attackerType}\",\"DamageTaken\":{taken},\"Shielded\":{shielded},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":{round},\"PlayedThisRound\":{(played ? "true" : "false")}"
            + (health is { } left ? $",\"Health\":{left}" : ""));

    private static string Wound(string victim, string victimType, string attacker, int taken, int round = 1) =>
        Event(
            "SEventActorDamaged",
            $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"{victimType}\",\"ActorGuid\":\"{victim}-guid\",\"ActedOnByClassID\":\"{attacker}\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"EnemyAttack\",\"Round\":{round}");

    private static string Heal(string target, string targetType, string healer, int amount, int health, int maxHealth, int round = 1) =>
        Event(
            "SEventActorHealed",
            $"\"ActorClassID\":\"{target}\",\"ActorType\":\"{targetType}\",\"ActedOnByClassID\":\"{healer}\",\"ActedOnType\":\"Player\",\"HealAmount\":{amount},\"PoisonRemoved\":false,\"WoundRemoved\":false,\"Health\":{health},\"MaxHealth\":{maxHealth},\"Round\":{round}");

    private static string Xp(string actor, int earned, int round = 1) =>
        Event("SEventActorEarnedAbilityXP", $"\"ActorClassID\":\"{actor}\",\"ActorType\":\"Player\",\"XPEarned\":{earned},\"Round\":{round}");

    private static string Spawn(string classId, string type) =>
        Event("SEventActor", $"\"ActorSubType\":\"ActorInitialized\",\"ActorType\":\"{type}\",\"ActorGuid\":\"{classId}-guid\",\"ActorClassID\":\"{classId}\",\"Round\":1");

    private static string Ids(int count) => string.Join(",", Enumerable.Range(1, count));

    private static string LivePlayer(string classId, int hand = 3, int round = 0, int discard = 0, int lost = 0, bool longResting = false, string deck = "{\"available\":{},\"discarded\":{}}", int active = 0, int activeLost = 0) =>
        $"{{\"class\":\"{classId}\",\"health\":8,\"maxHealth\":10,\"longResting\":{(longResting ? "true" : "false")},\"hand\":[{Ids(hand)}],\"round\":[{Ids(round)}],\"modifierDeck\":{deck},\"discard\":[{Ids(discard)}],\"lost\":[{Ids(lost)}],\"active\":[{Ids(active)}],\"activeLost\":[{Ids(activeLost)}]}}";

    private static string HiddenPlayer(string classId, int hand, int deckCount) =>
        $"{{\"class\":\"{classId}\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"handCount\":{hand},\"roundCount\":0,\"modifierDeckCount\":{deckCount},\"discard\":[],\"lost\":[]}}";

    private static string Live(int round, string phase, string[] players, string[]? monsters = null, string[]? summons = null, string elements = "") =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[{string.Join(",", players)}],\"monsters\":[{string.Join(",", monsters ?? [])}],\"heroSummons\":[{string.Join(",", summons ?? [])}],\"elements\":{{{elements}}}}}";

    private static string Monster(string faction, string classId, int health) =>
        $"{{\"faction\":\"{faction}\",\"class\":\"{classId}\",\"health\":{health},\"maxHealth\":{health + 2},\"summon\":false}}";

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    // ---- rules data ----

    private static AttackModifierCard Card(string name, ModifierOperation operation, int value, bool shuffle = false, bool bless = false) =>
        new(name, new ModifierMath(operation, value), shuffle, Rolling: false, bless, IsCurse: false, AddTarget: false, YMapping.Empty);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add("AxeID", new CharacterClass("AxeID", "$AxeName$", 10, [], null)),
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: new[] { Card("P0", ModifierOperation.Add, 0), Card("P2", ModifierOperation.Add, 2), Card("X2", ModifierOperation.Multiply, 2, shuffle: true), Card("Bless", ModifierOperation.Multiply, 2, bless: true) }
                .ToImmutableDictionary(card => card.Name),
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add("PupID", new HeroSummon("PupID", "$PupName$", [], 5, 2, 2, 0, YMapping.Empty)),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty.With([KeyValuePair.Create("AxeName", "Axe Thrower"), KeyValuePair.Create("PupName", "Loyal Pup")]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static OverlayState Build(ScenarioSegment segment, bool withRules = true) =>
        OverlayStateBuilder.Build(segment, withRules ? Rules() : null, withRules ? RulesState.Loaded : RulesState.Loading);

    // ---- scenario ----

    [Fact]
    public void Says_whose_cards_the_plugin_listed_and_which_characters_are_not_yours()
    {
        var ally = LivePlayer("SawID").Replace("\"class\":\"SawID\",", "\"class\":\"SawID\",\"yours\":false,", StringComparison.Ordinal);
        var live = Live(1, "Action", [LivePlayer("AxeID"), ally]).Replace("\"kind\":\"live\",", "\"kind\":\"live\",\"sharing\":\"all\",", StringComparison.Ordinal);

        var state = Build(Segment(PhaseLine(Select, 1), live));

        Assert.Equal("all", state.Scenario.Sharing);
        Assert.Equal([("AxeID", true), ("SawID", false)], state.Tiles.Deck.Rows.Select(row => (row.Id, row.Yours)));
        Assert.Equal([("AxeID", true), ("SawID", false)], state.Tiles.Cards.Characters.Select(character => (character.Id, character.Yours)));
    }

    [Fact]
    public void A_character_whose_cards_are_hidden_is_still_yours_or_not_as_the_plugin_says()
    {
        var hidden = HiddenPlayer("SawID", hand: 4, deckCount: 9).Replace("\"class\":\"SawID\",", "\"class\":\"SawID\",\"yours\":false,", StringComparison.Ordinal);

        var state = Build(Segment(PhaseLine(Select, 1), Live(1, "Action", [hidden])));

        Assert.Null(state.Scenario.Sharing);
        var (deck, cards) = (Assert.Single(state.Tiles.Deck.Rows), Assert.Single(state.Tiles.Cards.Characters));
        Assert.Equal((true, false, true, false), (deck.Hidden, deck.Yours, cards.Hidden, cards.Yours));
    }

    [Fact]
    public void A_live_line_from_before_the_sharing_fields_says_nothing_of_either_and_every_listed_character_is_yours()
    {
        var state = Build(Segment(PhaseLine(Select, 1), Live(1, "Action", [LivePlayer("AxeID")])));

        Assert.Null(state.Scenario.Sharing);
        Assert.True(Assert.Single(state.Tiles.Deck.Rows).Yours);
        Assert.True(Assert.Single(state.Tiles.Cards.Characters).Yours);
    }

    [Fact]
    public void Reports_the_segment_round_phase_and_whether_it_finished()
    {
        var segment = Segment(PhaseLine(Select, 1), Event("SEventActorFinishedScenario", "\"Round\":4"), PhaseLine("Action", 4));

        var scenario = Build(segment).Scenario;

        Assert.Equal((1, 4, "Action", null, true), (scenario.Segment, scenario.Round, scenario.Phase, scenario.ResumedAtRound, scenario.Finished));
    }

    [Fact]
    public void Says_when_the_journal_started_mid_scenario()
    {
        var scenario = Build(Segment(PhaseLine(Select, 3))).Scenario;

        Assert.Equal(3, scenario.ResumedAtRound);
    }

    // ---- who gets a row ----

    [Fact]
    public void Lists_party_members_in_the_order_they_first_appear_in_the_events_then_live_only_ones_and_a_summon_with_no_known_owner_last()
    {
        var segment = Segment(
            Spawn("ZetaID", "Player"),
            Spawn("GuardID", "Enemy"),
            Spawn("PupID", "HeroSummon"),
            Spawn("AxeID", "Player"),
            Live(1, Select, [LivePlayer("AxeID"), LivePlayer("ZetaID"), LivePlayer("NewcomerID")]));

        var rows = Build(segment).Tiles.Damage.Rows;

        // The Pup has no owner in these rules, so it is not under a character: the summons nobody owns come after the characters (§4n).
        Assert.Equal(["ZetaID", "AxeID", "NewcomerID", "PupID"], rows.Select(row => row.Id));
        Assert.Equal([false, false, false, true], rows.Select(row => row.IsSummon));
    }

    [Fact]
    public void Lists_a_summon_once_even_though_the_game_calls_it_a_player_in_some_events()
    {
        // Seen in a real journal: the bear's moves are logged with ActorType "Player", its attacks and heals with "HeroSummon".
        string Move(string classId, string type) => Event("SEventAbilityMove", $"\"ActorClassID\":\"{classId}\",\"ActorType\":\"{type}\",\"Round\":1");
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Move("PupID", "Player"),
            Spawn("PupID", "HeroSummon"),
            Move("PupID", "Player"),
            Live(1, Select, [LivePlayer("AxeID")], summons: ["{\"class\":\"PupID\",\"health\":3,\"maxHealth\":5}"]));

        var rows = Build(segment).Tiles.Damage.Rows;

        Assert.Equal([("AxeID", false), ("PupID", true)], rows.Select(row => (row.Id, row.IsSummon)));
        Assert.Equal(["AxeID", "PupID"], Build(segment).Tiles.Support.Rows.Select(row => row.Id));
    }

    [Fact]
    public void Does_not_list_a_summon_as_a_player_when_only_the_live_summons_list_or_the_rules_say_what_it_is()
    {
        var onlyLive = Segment(
            Event("SEventAbilityMove", "\"ActorClassID\":\"WolfID\",\"ActorType\":\"Player\",\"Round\":1"),
            Live(1, Select, [LivePlayer("AxeID")], summons: ["{\"class\":\"WolfID\",\"health\":3,\"maxHealth\":5}"]));
        var onlyRules = Segment(Event("SEventAbilityMove", "\"ActorClassID\":\"PupID\",\"ActorType\":\"Player\",\"Round\":1"));

        Assert.DoesNotContain(Build(onlyLive).Tiles.Damage.Rows, row => row is { Id: "WolfID", IsSummon: false });
        Assert.DoesNotContain(Build(onlyRules).Tiles.Damage.Rows, row => row is { Id: "PupID", IsSummon: false });
    }

    [Fact]
    public void Gives_no_row_to_a_monster_a_command_made_act_as_a_player()
    {
        // A command (Throw Voice, Commanding Presence, Unwavering Hand) retypes the enemy it controls as a Player for the length of its action;
        // seen as the Bandits in the Support tile (docs/phase-4-plan.md §4a). The live line names the party and lists the monsters.
        string Typed(string type, string eventType, string fields) => Event(eventType, $"\"ActorClassID\":\"BanditGuardID\",\"ActorType\":\"{type}\",{fields},\"Round\":1");
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Live(1, Select, [LivePlayer("AxeID")], monsters: [Monster("enemy", "BanditGuardID", 5), Monster("enemy", "BanditArcherID", 4)]),
            Typed("Player", "SEventAbilityMove", "\"AbilitySubType\":\"AbilityStart\""),
            Event("SEventAbilityControlActor", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"BanditArcherID\",\"ActedOnType\":\"Player\",\"Round\":1"),
            Wound("BanditGuardID", "Player", "GuardID", taken: 2));

        var state = Build(segment);

        Assert.Equal(["AxeID"], state.Tiles.Damage.Rows.Select(row => row.Id));
        Assert.Equal(["AxeID"], state.Tiles.Support.Rows.Select(row => row.Id));
    }

    [Fact]
    public void Gives_no_row_to_a_monster_class_the_rules_know_before_the_first_live_line()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Event("SEventAbilityMove", "\"ActorClassID\":\"OozeID\",\"ActorType\":\"Player\",\"Round\":1"));

        var rows = OverlayStateBuilder.Build(segment, RulesWithOoze(), RulesState.Loaded).Tiles.Support.Rows;

        Assert.Equal(["AxeID"], rows.Select(row => row.Id));
    }

    [Fact]
    public void Gives_no_row_to_a_class_the_journal_shows_as_an_enemy_even_without_rules_or_a_live_line()
    {
        // The command's retyping is for the length of an action; every other event of the Bandit says what it is.
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("BanditGuardID", "Enemy"),
            Event("SEventAbilityMove", "\"ActorClassID\":\"BanditGuardID\",\"ActorType\":\"Player\",\"Round\":1"));

        Assert.Equal(["AxeID"], Build(segment, withRules: false).Tiles.Damage.Rows.Select(row => row.Id));
    }

    [Fact]
    public void Keeps_the_row_of_a_character_the_live_line_no_longer_lists_because_it_is_down()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("ZetaID", "Player"),
            Hit("GuardID", "g1", 5, 2, round: 1, attacker: "ZetaID"),
            Live(2, Select, [LivePlayer("AxeID")], monsters: [Monster("enemy", "GuardID", 2)]));

        var row = Build(segment).Tiles.Damage.Rows.Single(candidate => candidate.Id == "ZetaID");

        Assert.Equal(5, row.EffectiveDamage);
    }

    [Fact]
    public void Leaves_an_escorts_hits_out_of_the_partys_damage_and_its_chart()
    {
        // An escort (type Ally) fights for the party's side but is not the party: its 15 is not the party's damage.
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Hit("GuardID", "g1", 3, 7, round: 1),
            Hit("GuardID", "g1", 15, 0, round: 1, attacker: "CaptiveID", attackerType: "Ally"));

        var damage = Build(segment).Tiles.Damage;

        Assert.Equal([3], damage.ByRound);
        Assert.Equal(["AxeID"], damage.Rows.Select(row => row.Id));
    }

    [Fact]
    public void Counts_a_shield_that_came_from_an_item_once()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"WolfID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":1,\"Shielded\":3,\"ItemShielded\":1,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"));

        Assert.Equal(3, Build(segment).Tiles.Support.Rows.Single().DamageShielded);
    }

    [Fact]
    public void Names_rows_from_the_rules_data_and_falls_back_to_the_class_id()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("PupID", "HeroSummon"), Spawn("OtherID", "Player"));

        Assert.Equal(["Axe Thrower", "OtherID", "Loyal Pup"], Build(segment).Tiles.Damage.Rows.Select(row => row.Name));
        Assert.Equal(["AxeID", "OtherID", "PupID"], Build(segment, withRules: false).Tiles.Damage.Rows.Select(row => row.Name));
    }

    [Fact]
    public void Gives_every_tile_an_empty_table_for_a_segment_with_no_party_yet()
    {
        var tiles = Build(Segment(PhaseLine(Select, 1))).Tiles;

        Assert.Empty(tiles.Damage.Rows);
        Assert.Empty(tiles.Support.Rows);
        Assert.Empty(tiles.Pace.Rows);
        Assert.Empty(tiles.Deck.Rows);
        Assert.Empty(tiles.Damage.ByRound);
    }

    // ---- damage ----

    [Fact]
    public void Shows_effective_damage_overkill_kills_kills_before_act_and_conversion_per_member()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Hit("GuardID", "g1", taken: 5, health: -2, round: 1, played: false),
            Hit("GuardID", "g2", taken: 2, health: 4, round: 1));

        var row = Build(segment).Tiles.Damage.Rows.Single();

        Assert.Equal((5, 2, 0.2857), (row.EffectiveDamage, row.Overkill, row.OverkillShare!.Value));
        Assert.Equal((1, 1, 1.0), (row.Kills, row.KillsBeforeAct, row.KillsBeforeActShare!.Value));
        Assert.Equal(1.0, row.Conversion); // only the killing hit has settled, and it converted
    }

    [Fact]
    public void Leaves_shares_unknown_until_there_is_something_to_divide()
    {
        var row = Build(Segment(Spawn("AxeID", "Player"))).Tiles.Damage.Rows.Single();

        Assert.Equal((0, 0), (row.EffectiveDamage, row.Kills));
        Assert.Null(row.OverkillShare);
        Assert.Null(row.KillsBeforeActShare);
        Assert.Null(row.Conversion);
    }

    [Fact]
    public void Shows_luck_as_the_drawn_modifier_minus_the_deck_average_for_each_attack()
    {
        var deck = "{\"available\":{\"P0\":1,\"P2\":1},\"discarded\":{}}";
        var segment = Segment(
            Live(2, "Action", [LivePlayer("AxeID", deck: deck)]),
            Event("SEventAttackModifier", "\"Round\":2,\"PreModifierAttackStrength\":3,\"FinalAttackStrength\":5,\"AdvantageStatus\":\"None\",\"ActorClass\":\"AxeID\",\"ActorType\":\"Player\""));

        var row = Build(segment).Tiles.Damage.Rows.Single();

        Assert.Equal(1.0, row.Luck); // the deck averages 4 from a base of 3; the draw was 5
        Assert.Equal(1, row.LuckAttacks);
    }

    // ---- assists ----

    private static RulesDatabase RulesWithOwnedCards() =>
        Rules() with
        {
            Classes = ImmutableDictionary<string, CharacterClass>.Empty
                .Add("AxeID", new CharacterClass("AxeID", "$AxeName$", 10, [], null))
                .Add("DocID", new CharacterClass("DocID", "$DocName$", 10, [], null)),
            AbilityCards = ImmutableDictionary<int, AbilityCard>.Empty
                .Add(417, new AbilityCard(417, "DocID", "$Pack$", "X", 50, CardPile.Discard, CardPile.Discard, CardHalf.Empty, CardHalf.Empty)),
        };

    private static string AbilityLine(string kind, string sub, int card, string actor, string target, int strength) =>
        Event(
            "SEventAbilityTargeting",
            $"\"AbilityType\":\"{kind}\",\"AbilitySubType\":\"{sub}\",\"CardID\":{card},\"CardType\":\"CharacterAbility\",\"ActorClassID\":\"{actor}\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"{target}\",\"Strength\":{strength},\"Round\":1");

    [Fact]
    public void Shows_the_heals_and_shields_others_got_from_a_characters_cards_as_assists_beside_the_columns_they_stay_in()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("DocID", "Player"),
            AbilityLine("Heal", "ApplyToActor", 417, "AxeID", "AxeID", 4),
            Event("SEventActorHealed", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"HealAmount\":4,\"Round\":1"),
            AbilityLine("Shield", "ApplyToActor", 417, "DocID", "AxeID", 2),
            Event("SEventActorDamaged", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"WolfID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"Shielded\":2,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"));

        var rows = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Support.Rows.ToDictionary(row => row.Id);

        Assert.Equal((4, 2), (rows["DocID"].HealAssist, rows["DocID"].ShieldAssist));
        Assert.Equal((0, 0), (rows["AxeID"].HealAssist, rows["AxeID"].ShieldAssist));
        Assert.Equal((4, 2), (rows["AxeID"].HealingLanded, rows["AxeID"].DamageShielded)); // the character who did it keeps the numbers
    }

    [Fact]
    public void Shows_a_cure_another_character_made_with_a_characters_card_as_a_cleanse_assist()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("DocID", "Player"),
            AbilityLine("Heal", "ApplyToActor", 417, "AxeID", "AxeID", 4),
            Event("SEventActorHealed", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"HealAmount\":0,\"PoisonRemoved\":true,\"Round\":1"));

        var rows = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Support.Rows.ToDictionary(row => row.Id);

        Assert.Equal((1, 0), (rows["DocID"].CleanseAssist, rows["AxeID"].CleanseAssist));
        Assert.Equal((0, 1), (rows["DocID"].Cleanses, rows["AxeID"].Cleanses)); // the character who did it keeps the cleanse
    }

    [Fact]
    public void Shows_the_cards_a_character_got_back_and_the_recovery_assist_of_the_character_whose_card_brought_them()
    {
        // Doc's card 417 recovers two of Axe's discarded cards (2 and 3): the live lines either side of it show them leaving Axe's discard pile.
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("DocID", "Player"),
            Live(1, "Action", [LivePlayer("AxeID", discard: 3), LivePlayer("DocID")]),
            Event("SEventAbilityTargeting", "\"AbilityType\":\"RecoverDiscardedCards\",\"AbilitySubType\":\"ApplyToActor\",\"CardID\":417,\"CardType\":\"CharacterAbility\",\"ActorClassID\":\"DocID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"Strength\":2,\"Round\":1"),
            Live(1, "Action", [LivePlayer("AxeID", discard: 1), LivePlayer("DocID")]));

        var rows = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Support.Rows.ToDictionary(row => row.Id);

        Assert.Equal((2, 0), (rows["AxeID"].CardsRecovered, rows["AxeID"].RecoverAssist));
        Assert.Equal((0, 2), (rows["DocID"].CardsRecovered, rows["DocID"].RecoverAssist));
    }

    // ---- the Team synergy tile (docs/phase-4-play-plan.md §4p, part B) ----

    [Fact]
    public void The_team_tile_has_a_row_for_each_character_with_what_they_did_for_the_others()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("DocID", "Player"),
            AbilityLine("Heal", "ApplyToActor", 417, "AxeID", "AxeID", 4),
            Event("SEventActorHealed", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"HealAmount\":4,\"Round\":1"),
            Event("SEventActorHealed", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"DocID\",\"ActedOnType\":\"Player\",\"HealAmount\":3,\"Round\":1"));

        var team = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Team;

        Assert.Equal(["AxeID", "DocID"], team.Rows.Select(row => row.Id));
        Assert.Equal(3, team.Rows[1].Helped.HealingGiven); // Doc healed Axe for 3
        Assert.Equal(0, team.Rows[0].Helped.HealAssist); // Axe's own heal was made with Doc's card, so the assist is Doc's
        Assert.Equal(4, team.Rows[1].Helped.HealAssist);
        Assert.All(team.Rows, row => Assert.Null(row.Teamwork)); // nothing is judged by the journal alone
        Assert.Null(team.Party);
        Assert.Equal(0, team.Judged);
    }

    [Fact]
    public void The_team_tile_says_when_a_kill_was_followed_by_an_ally_attack_half_that_made_no_attack()
    {
        string Ability(string actor, int card) =>
            Event("SEventAbilityAttack", $"\"AbilityType\":\"Attack\",\"AbilitySubType\":\"AbilityStart\",\"CardID\":{card},\"CardType\":\"CharacterAbility\",\"ActorClassID\":\"{actor}\",\"ActorType\":\"Player\",\"Round\":2");
        var players = new[] { LivePlayer("AxeID"), LivePlayer("BowID") };
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("BowID", "Player"),
            Live(2, "ActionSelection", players),
            Ability("AxeID", 11),
            Event("SEventActorDamaged", "\"ActorClassID\":\"WolfID\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"w1\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"DamageTaken\":5,\"Health\":0,\"Round\":2"),
            Live(2, "EndTurn", players),
            Live(2, "ActionSelection", players),
            Ability("BowID", 12),
            Live(2, "EndTurn", players));

        var evidence = Build(segment).Tiles.Team.Evidence;

        var line = Assert.Single(evidence);
        Assert.Equal(("no-target", 2, "AxeID", "BowID"), (line.Kind, line.Round, line.Actor, line.Other));
        Assert.Contains("may have been left without a target", line.Text, StringComparison.Ordinal);
    }

    private static TeamJudgement Judged(int round, string classId, double gain, double possible, double ownGain = 0, double cost = 0, bool selfish = false, bool aimMatched = true) =>
        new(new MomentKey(round, classId, ReviewKind.Turn), $"{classId} played", $"{classId} best", gain, possible, ownGain, cost, selfish, aimMatched);

    [Fact]
    public void The_team_tile_gives_each_character_and_the_party_the_share_of_what_their_judged_turns_could_have_given_the_team()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));
        var team = new TeamSnapshot(
            [
                Judged(1, "AxeID", gain: 1, possible: 2),
                Judged(2, "AxeID", gain: 3, possible: 3),
                Judged(1, "DocID", gain: 0, possible: 4),
            ],
            Pending: 0);

        var tile = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded, team: team).Tiles.Team;

        var rows = tile.Rows.ToDictionary(row => row.Id);
        Assert.Equal(4.0 / 5.0, rows["AxeID"].Teamwork!.Value, precision: 9); // the sum of the gains over the sum of the ranges, not the turns' own percentages
        Assert.Equal(0, rows["DocID"].Teamwork!.Value, precision: 9);
        Assert.Equal((2, 1), (rows["AxeID"].JudgedTurns, rows["DocID"].JudgedTurns));
        Assert.Equal(4.0 / 9.0, tile.Party!.Value, precision: 9);
        Assert.Equal(3, tile.Judged);
    }

    [Fact]
    public void A_character_with_no_judged_turn_has_no_teamwork_figure_while_the_others_do()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));
        var team = new TeamSnapshot([Judged(1, "AxeID", gain: 1, possible: 1)], Pending: 0);

        var tile = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded, team: team).Tiles.Team;

        Assert.Equal(1.0, tile.Rows.Single(row => row.Id == "AxeID").Teamwork);
        Assert.Null(tile.Rows.Single(row => row.Id == "DocID").Teamwork);
        Assert.Equal(1.0, tile.Party);
    }

    [Fact]
    public void The_team_tile_counts_selfish_turns_and_words_the_costliest_one_of_each_character()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));
        var team = new TeamSnapshot(
            [
                Judged(2, "AxeID", gain: 0, possible: 2, ownGain: 3, cost: 2, selfish: true),
                Judged(4, "AxeID", gain: 0, possible: 5, ownGain: 6.3, cost: 3.5, selfish: true),
                Judged(5, "AxeID", gain: 2, possible: 2),
                Judged(3, "DocID", gain: 1, possible: 1),
            ],
            Pending: 0);

        var rows = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded, team: team).Tiles.Team.Rows.ToDictionary(row => row.Id);

        Assert.Equal((3, 2), (rows["AxeID"].JudgedTurns, rows["AxeID"].SelfishTurns));
        Assert.Equal("Round 4: gained 6.3 more for itself, and the team gave up 3.5", rows["AxeID"].WorstSelfish);
        Assert.Equal((1, 0, null), (rows["DocID"].JudgedTurns, rows["DocID"].SelfishTurns, rows["DocID"].WorstSelfish));
    }

    [Fact]
    public void The_team_tile_lists_the_judged_turns_by_round_and_then_in_party_order_with_the_figures_rounded()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));
        var team = new TeamSnapshot(
            [
                Judged(2, "AxeID", gain: 1, possible: 2),
                Judged(1, "DocID", gain: 1.23456, possible: 2, cost: 0.76544),
                Judged(1, "AxeID", gain: 1, possible: 2, aimMatched: false),
            ],
            Pending: 0);

        var turns = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded, team: team).Tiles.Team.Turns;

        Assert.Equal([(1, "AxeID"), (1, "DocID"), (2, "AxeID")], turns.Select(turn => (turn.Round, turn.Id)));
        Assert.Equal((1.23, 0.77), (turns[1].Gain, turns[1].Cost));
        Assert.False(turns[0].AimMatched);
        Assert.True(turns[1].AimMatched);
    }

    [Fact]
    public void The_team_tile_leaves_out_the_turn_of_a_character_that_is_not_in_the_party_and_says_how_many_turns_are_still_to_be_judged()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));
        var team = new TeamSnapshot([Judged(1, "AxeID", gain: 1, possible: 1), Judged(1, "GhostID", gain: 0, possible: 9)], Pending: 4);

        var tile = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded, team: team).Tiles.Team;

        Assert.Equal(1, tile.Judged);
        Assert.Equal(["AxeID"], tile.Turns.Select(turn => turn.Id));
        Assert.Equal(1.0, tile.Party);
        Assert.Equal(4, tile.Pending);
    }

    [Fact]
    public void The_team_tile_without_a_snapshot_judges_nothing_and_waits_for_nothing()
    {
        var segment = Segment(Spawn("AxeID", "Player"), Spawn("DocID", "Player"));

        var tile = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Team;

        Assert.Null(tile.Party);
        Assert.Empty(tile.Turns);
        Assert.Equal(0, tile.Pending);
    }

    [Fact]
    public void Shows_damage_others_dealt_with_a_characters_card_as_an_assist()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("DocID", "Player"),
            Event("SEventActorDamaged", "\"ActorClassID\":\"WolfID\",\"ActorType\":\"Enemy\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"DamageTaken\":5,\"CardID\":417,\"CardType\":\"CharacterAbility\",\"Health\":3,\"Round\":1"));

        var rows = OverlayStateBuilder.Build(segment, RulesWithOwnedCards(), RulesState.Loaded).Tiles.Damage.Rows.ToDictionary(row => row.Id);

        Assert.Equal((5, 5), (rows["AxeID"].EffectiveDamage, rows["DocID"].DamageAssist));
        Assert.Equal(0, rows["AxeID"].DamageAssist);
    }

    [Fact]
    public void Credits_no_assists_without_the_rules_data()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            AbilityLine("Heal", "ApplyToActor", 417, "AxeID", "AxeID", 4),
            Event("SEventActorHealed", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"HealAmount\":4,\"Round\":1"));

        var row = Build(segment, withRules: false).Tiles.Support.Rows.Single();

        Assert.Equal(0, row.HealAssist);
    }

    [Fact]
    public void Leaves_luck_unknown_without_a_judged_attack_or_without_rules()
    {
        var deck = "{\"available\":{\"P0\":1,\"P2\":1},\"discarded\":{}}";
        var attack = Event("SEventAttackModifier", "\"Round\":2,\"PreModifierAttackStrength\":3,\"FinalAttackStrength\":5,\"AdvantageStatus\":\"None\",\"ActorClass\":\"AxeID\",\"ActorType\":\"Player\"");

        var none = Build(Segment(Spawn("AxeID", "Player"))).Tiles.Damage.Rows.Single();
        var noRules = Build(Segment(Live(2, "Action", [LivePlayer("AxeID", deck: deck)]), attack), withRules: false).Tiles.Damage.Rows.Single();

        Assert.Equal((null, 0), (none.Luck, none.LuckAttacks));
        Assert.Equal((null, 0), (noRules.Luck, noRules.LuckAttacks));
    }

    [Fact]
    public void Charts_damage_per_round_from_the_first_round_with_damage_filling_gaps_with_zero()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Hit("GuardID", "g1", 3, 7, round: 2),
            Hit("GuardID", "g1", 2, 5, round: 4));

        var damage = Build(segment).Tiles.Damage;

        Assert.Equal(2, damage.FirstRound);
        Assert.Equal([3, 0, 2], damage.ByRound);
    }

    // ---- support ----

    [Fact]
    public void Shows_shields_healing_wasted_heals_and_each_members_share_of_the_monster_hits()
    {
        var segment = Segment(
            Spawn("AxeID", "Player"),
            Spawn("PupID", "HeroSummon"),
            Wound("AxeID", "Player", "GuardID", taken: 3),
            Wound("PupID", "HeroSummon", "GuardID", taken: 1),
            Heal("PupID", "HeroSummon", "AxeID", amount: 2, health: 4, maxHealth: 5),
            Heal("PupID", "HeroSummon", "AxeID", amount: 0, health: 5, maxHealth: 5));

        var rows = Build(segment).Tiles.Support.Rows;

        var axe = rows.Single(row => row.Id == "AxeID");
        var pup = rows.Single(row => row.Id == "PupID");
        Assert.Equal((2, 1), (axe.HealingLanded, axe.WastedHeals));
        Assert.Equal((0.5, 0.75), (axe.TankShareHits!.Value, axe.TankShareDamage!.Value));
        Assert.Equal((0.5, 0.25), (pup.TankShareHits!.Value, pup.TankShareDamage!.Value));
        Assert.Equal((3, 1), (axe.TankDamage, pup.TankDamage)); // the damage itself, not only the share
    }

    [Fact]
    public void Leaves_tank_share_unknown_when_the_party_took_no_monster_hits()
    {
        var row = Build(Segment(Spawn("AxeID", "Player"))).Tiles.Support.Rows.Single();

        Assert.Null(row.TankShareHits);
        Assert.Null(row.TankShareDamage);
        Assert.Equal(0, row.TankDamage);
    }

    // ---- pace ----

    [Fact]
    public void Derives_turns_left_and_the_cost_of_a_lost_card_from_the_live_piles_counting_this_rounds_cards_as_discarded()
    {
        var segment = Segment(
            Xp("AxeID", 4, round: 1),
            Live(2, "Action", [LivePlayer("AxeID", hand: 3, round: 1, discard: 2, lost: 1)]));

        var row = Build(segment).Tiles.Pace.Rows.Single();

        Assert.Equal((3, 3, 1), (row.Hand, row.Discard, row.Lost));
        Assert.Equal((StaminaMath.TurnsLeft(3, 3), StaminaMath.LostCardCost(3, 3)), (row.TurnsLeft, row.LostCardCost));
        Assert.Equal((4, 2.0), (row.Xp, row.XpPerRound!.Value)); // rounds 1 and 2
    }

    [Fact]
    public void Shows_the_cards_on_the_board_the_turns_the_returning_ones_give_back_and_the_turns_the_lost_ones_cost()
    {
        // Three on the board: two come back to the discard pile, one is lost when its bonus ends.
        var segment = Segment(Live(2, "Action", [LivePlayer("AxeID", hand: 4, discard: 3, lost: 1, active: 3, activeLost: 1)]));

        var row = Build(segment).Tiles.Pace.Rows.Single();

        Assert.Equal((3, 1), (row.Active, row.ActiveLost));
        Assert.Equal((4, 3, 1), (row.Hand, row.Discard, row.Lost)); // the active cards are in none of the piles
        Assert.Equal(StaminaMath.TurnsLeft(4, 3), row.TurnsLeft); // and the turns left don't count them until they are back
        Assert.Equal(StaminaMath.TurnsLeft(4, 5) - StaminaMath.TurnsLeft(4, 3), row.ActiveBack); // the two that return
        Assert.Equal(StaminaMath.TurnsLeft(4, 4) - StaminaMath.TurnsLeft(4, 3), row.ActiveBurnt); // the one that is lost
    }

    [Fact]
    public void Gives_a_card_that_is_lost_when_it_ends_no_turns_back()
    {
        var row = Build(Segment(Live(2, "Action", [LivePlayer("AxeID", hand: 4, discard: 3, active: 2, activeLost: 2)]))).Tiles.Pace.Rows.Single();

        Assert.Equal(0, row.ActiveBack);
        Assert.True(row.ActiveBurnt > 0);
    }

    [Fact]
    public void Shows_no_cards_on_the_board_when_the_plugin_wrote_none()
    {
        var withNone = Build(Segment(Live(2, "Action", [LivePlayer("AxeID", hand: 4, discard: 3)]))).Tiles.Pace.Rows.Single();
        var oldJournal = Build(Segment(Live(2, "Action", [HiddenPlayer("AxeID", hand: 6, deckCount: 12)]))).Tiles.Pace.Rows.Single();

        Assert.Equal((0, 0, 0, 0), (withNone.Active, withNone.ActiveLost, withNone.ActiveBack, withNone.ActiveBurnt));
        Assert.Equal((0, 0, 0, 0), (oldJournal.Active, oldJournal.ActiveLost, oldJournal.ActiveBack, oldJournal.ActiveBurnt));
    }

    [Fact]
    public void Drops_the_hand_term_while_the_character_is_long_resting()
    {
        var segment = Segment(Live(2, "Action", [LivePlayer("AxeID", hand: 4, discard: 4, longResting: true)]));

        var row = Build(segment).Tiles.Pace.Rows.Single();

        Assert.True(row.LongResting);
        Assert.Equal(StaminaMath.TurnsLeft(4, 4, longResting: true), row.TurnsLeft);
    }

    [Fact]
    public void Counts_cards_in_co_op_honest_mode_where_only_counts_are_written()
    {
        var segment = Segment(Live(2, "Action", [HiddenPlayer("AxeID", hand: 6, deckCount: 12)]));

        var row = Build(segment).Tiles.Pace.Rows.Single();

        Assert.Equal(6, row.Hand);
        Assert.Equal(StaminaMath.TurnsLeft(6, 0), row.TurnsLeft);
    }

    [Fact]
    public void Treats_a_negative_card_count_as_zero_instead_of_failing()
    {
        var player = "{\"class\":\"AxeID\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"handCount\":-3,\"roundCount\":-1,\"modifierDeckCount\":-9,\"discard\":[],\"lost\":[]}";

        var tiles = Build(Segment(Live(2, "Action", [player]))).Tiles;

        Assert.Equal((0, 0, 0), (tiles.Pace.Rows.Single().Hand, tiles.Pace.Rows.Single().Discard, tiles.Pace.Rows.Single().TurnsLeft));
        Assert.Equal(0, tiles.Deck.Rows.Single().CardsLeft);
    }

    [Fact]
    public void Leaves_xp_per_round_unknown_until_a_round_has_been_played()
    {
        var row = Build(Segment(Live(0, "Action", [LivePlayer("AxeID")]))).Tiles.Pace.Rows.Single();

        Assert.Null(row.XpPerRound);
    }

    [Fact]
    public void Shows_damage_a_character_negated_by_losing_cards()
    {
        var segment = Segment(
            Event("SEventActorDamaged", "\"ActorClassID\":\"AxeID\",\"ActorType\":\"Player\",\"ActedOnByClassID\":\"GuardID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":0,\"Avoided\":4,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":1"),
            Live(1, "Action", [LivePlayer("AxeID")]));

        Assert.Equal(4, Build(segment).Tiles.Pace.Rows.Single().DamageNegated);
    }

    // ---- deck ----

    [Fact]
    public void Summarises_the_modifier_deck_with_exact_odds_for_base_attacks_one_to_six()
    {
        var deck = "{\"available\":{\"P0\":3,\"P2\":1,\"X2\":1,\"Bless\":1},\"discarded\":{\"P0\":1}}";
        var segment = Segment(Live(2, "StartTurn", [LivePlayer("AxeID", deck: deck)]));

        var tile = Build(segment).Tiles.Deck;
        var row = tile.Rows.Single();

        Assert.Equal(("ok", "StartTurn"), (tile.Availability, tile.AsOfPhase));
        Assert.Equal((false, 6, 2, 0, 1, 0), (row.Hidden, row.CardsLeft, row.DoubleLeft, row.NullLeft, row.Bless, row.Curse));
        Assert.Equal([1, 2, 3, 4, 5, 6], row.Odds.Select(odds => odds.BaseAttack));
    }

    [Fact]
    public void Hides_the_odds_but_keeps_the_card_count_in_co_op_honest_mode()
    {
        var segment = Segment(Live(2, "Action", [HiddenPlayer("AxeID", hand: 6, deckCount: 12)]));

        var row = Build(segment).Tiles.Deck.Rows.Single();

        Assert.Equal((true, 12), (row.Hidden, row.CardsLeft));
        Assert.Empty(row.Odds);
    }

    [Theory]
    [InlineData(RulesState.Loading, "loading")]
    [InlineData(RulesState.Missing, "missing")]
    [InlineData(RulesState.Failed, "failed")]
    public void Says_why_there_are_no_odds_when_the_rules_data_is_not_available(RulesState state, string expected)
    {
        var segment = Segment(Live(2, "Action", [LivePlayer("AxeID")]));

        var tile = OverlayStateBuilder.Build(segment, rules: null, state).Tiles.Deck;

        Assert.Equal(expected, tile.Availability);
        Assert.Empty(tile.Rows);
    }

    [Fact]
    public void Says_there_is_no_live_data_when_the_journal_has_no_live_line_yet()
    {
        var tile = Build(Segment(Spawn("AxeID", "Player"))).Tiles.Deck;

        Assert.Equal("no-live", tile.Availability);
        Assert.Empty(tile.Rows);
    }

    [Fact]
    public void Reports_unknown_cards_without_failing()
    {
        var deck = "{\"available\":{\"P0\":2,\"BrandNew\":3},\"discarded\":{}}";
        var row = Build(Segment(Live(2, "Action", [LivePlayer("AxeID", deck: deck)]))).Tiles.Deck.Rows.Single();

        Assert.Equal((5, 3), (row.CardsLeft, row.UnknownCards));
    }

    // ---- board ----

    [Fact]
    public void Groups_monsters_by_faction_and_lists_the_strong_and_waning_elements()
    {
        var segment = Segment(Live(
            2,
            "Action",
            [LivePlayer("AxeID")],
            monsters: [Monster("enemy", "GuardID", 5), Monster("enemy", "ArcherID", 3), Monster("ally", "RatID", 1)],
            elements: "\"Fire\":\"Strong\",\"Ice\":\"Waning\",\"Air\":\"Inert\",\"Earth\":\"Strong\""));

        var board = Build(segment).Tiles.Board;

        Assert.True(board.HasLive);
        Assert.Equal([("ally", 1, 1), ("enemy", 2, 8)], board.Monsters.Select(group => (group.Faction, group.Count, group.Health)));
        Assert.Equal(["Earth", "Fire"], board.StrongElements);
        Assert.Equal(["Ice"], board.WaningElements);
    }

    [Fact]
    public void Has_an_empty_board_without_a_live_line()
    {
        var board = Build(Segment(Spawn("AxeID", "Player"))).Tiles.Board;

        Assert.False(board.HasLive);
        Assert.Empty(board.Monsters);
    }

    [Fact]
    public void Uses_the_latest_live_line()
    {
        var segment = Segment(
            Live(1, Select, [LivePlayer("AxeID", hand: 8)]),
            Live(1, "Action", [LivePlayer("AxeID", hand: 6)]));

        Assert.Equal(6, Build(segment).Tiles.Pace.Rows.Single().Hand);
    }

    // ---- threat ----

    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private static string ThreatLive(int round = 1) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{Select}\",\"round\":{round},\"players\":[{{\"class\":\"AxeID\",\"health\":5,\"maxHealth\":10,\"tile\":[1,0],\"conditions\":[],\"longResting\":false,\"round\":[]}}],\"monsters\":[{{\"faction\":\"enemy\",\"class\":\"OozeID\",\"level\":1,\"health\":6,\"maxHealth\":6,\"tile\":[0,0],\"conditions\":[],\"summon\":false,\"guid\":\"g1\"}}],\"heroSummons\":[{{\"class\":\"PupID\",\"health\":4,\"tile\":[2,0],\"conditions\":[]}}]}}";

    private static RulesDatabase RulesWithOoze() =>
        Rules() with
        {
            Monsters = ImmutableDictionary<string, MonsterClass>.Empty.Add(
                "OozeID",
                MonsterParser.Parse(YamlReader.Parse("Parser: Enemy\nID: OozeID\nLocKey: $OozeName$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [901]\nLevel1:\n    Health: 6\n    Move: 3\n    Attack: 2\n    Range: 0\n    Target: 1\n").Root)),
            MonsterCards = ImmutableDictionary<int, MonsterAbilityCard>.Empty.Add(
                901,
                MonsterCardParser.Parse(YamlReader.Parse("Parser: EnemyCard\nID: 901\nInitiative: 50\nShuffle: False\nData:\n    Abilities:\n        Attack1:\n            Attack: 0\n").Root)),
            Text = LocalizationTable.Empty.With([KeyValuePair.Create("AxeName", "Axe Thrower"), KeyValuePair.Create("PupName", "Loyal Pup"), KeyValuePair.Create("OozeName", "Ooze")]),
        };

    [Fact]
    public void The_threat_tile_says_there_is_no_live_data_before_the_first_live_line()
    {
        var threat = Build(Segment(PhaseLine(Select, 1))).Tiles.Threat;

        Assert.Equal(("no-live", 0), (threat.Availability, threat.Rows.Length));
    }

    [Fact]
    public void The_threat_tile_waits_for_the_rules_data()
    {
        var threat = Build(Segment(Corridor, ThreatLive()), withRules: false).Tiles.Threat;

        Assert.Equal("loading", threat.Availability);
    }

    [Fact]
    public void The_threat_tile_waits_for_the_map()
    {
        var threat = OverlayStateBuilder.Build(Segment(ThreatLive()), RulesWithOoze(), RulesState.Loaded).Tiles.Threat;

        Assert.Equal("no-map", threat.Availability);
    }

    [Fact]
    public void The_threat_tile_forecasts_damage_for_characters_and_their_summons()
    {
        var threat = OverlayStateBuilder.Build(Segment(Corridor, ThreatLive()), RulesWithOoze(), RulesState.Loaded).Tiles.Threat;

        Assert.Equal("ok", threat.Availability);
        Assert.Equal(1, threat.Acting);
        Assert.Equal(1.0, threat.ModelledShare);
        var axe = threat.Rows.Single(row => row.Id == "AxeID");
        Assert.Equal(("Axe Thrower", false, 5, 2.0, 1.0, 0.0), (axe.Name, axe.IsSummon, axe.Health, axe.Expected, axe.ChanceHit, axe.ChanceDown));
        Assert.Equal([("OozeID", "Ooze", 2.0)], axe.Sources.Select(source => (source.Id, source.Name, source.Expected)));
        Assert.True(threat.Rows.Single(row => row.Id == "PupID").IsSummon);
    }

    [Fact]
    public void The_threat_tile_leaves_out_monsters()
    {
        var threat = OverlayStateBuilder.Build(Segment(Corridor, ThreatLive()), RulesWithOoze(), RulesState.Loaded).Tiles.Threat;

        Assert.DoesNotContain(threat.Rows, row => row.Id == "OozeID");
    }

    // ---- poison and wound ----

    private static string Condition(string condition, string applier, string applierType, string targetClass, string targetType, int round = 1) =>
        Event("SEventAbilityCondition", $"\"AbilitySubType\":\"ApplyToActor\",\"AbilityType\":\"{condition}\",\"ActorClassID\":\"{applier}\",\"ActorType\":\"{applierType}\",\"ActedOnByClassID\":\"{targetClass}\",\"ActedOnType\":\"{targetType}\",\"Round\":{round}");

    private static string Applied(string targetClass, string guid, string targetType, int round = 1) =>
        Event("SEventActor", $"\"ActorSubType\":\"ActorApplyNegativeCondition\",\"ActorType\":\"{targetType}\",\"ActorGuid\":\"{guid}\",\"ActorClassID\":\"{targetClass}\",\"Round\":{round}");

    private static string PoisonedHit(string victim, string guid, string victimType, int taken, int health, int round = 1) =>
        Event("SEventActorDamaged", $"\"ActorClassID\":\"{victim}\",\"ActorType\":\"{victimType}\",\"ActorGuid\":\"{guid}\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"Attack\",\"Health\":{health},\"PoisonDamage\":1,\"Round\":{round}");

    [Fact]
    public void The_damage_tile_breaks_the_partys_poison_down_by_who_put_it_on()
    {
        var damage = Build(Segment(LiveAt(1, 10), Condition("Poison", "AxeID", "Player", "OozeID", "Enemy"), Applied("OozeID", "g1", "Enemy"), PoisonedHit("OozeID", "g1", "Enemy", 4, 6))).Tiles.Damage;

        var row = Assert.Single(damage.Conditions);
        Assert.Equal(("AxeID", "Axe Thrower", "Poison", 1, 1, 1), (row.Id, row.Name, row.Condition, row.PutOn, row.RoundsActive, row.Damage));
        Assert.Empty(damage.Taken);
    }

    [Fact]
    public void The_damage_tile_keeps_a_monsters_poison_on_your_side_apart_as_damage_taken()
    {
        var damage = Build(Segment(LiveAt(1, 10), Condition("Poison", "OozeID", "Enemy", "AxeID", "Player"), Applied("AxeID", "p1", "Player"), PoisonedHit("AxeID", "p1", "Player", 3, 5))).Tiles.Damage;

        var row = Assert.Single(damage.Taken);
        Assert.Equal(("OozeID", "Poison", 1, 1), (row.Id, row.Condition, row.PutOn, row.Damage));
        Assert.False(string.IsNullOrWhiteSpace(row.Name));
        Assert.Empty(damage.Conditions);
    }

    [Fact]
    public void The_damage_tile_names_an_applier_the_journal_does_not_say_as_unknown()
    {
        var damage = Build(Segment(LiveAt(1, 10), PoisonedHit("OozeID", "g1", "Enemy", 4, 6))).Tiles.Damage;

        var row = Assert.Single(damage.Conditions);
        Assert.Equal(("", "Unknown", 1), (row.Id, row.Name, row.Damage));
    }

    // ---- win chance ----

    private const string ResultWin = "{\"v\":1,\"kind\":\"result\",\"result\":\"win\",\"round\":1}";
    private const string ResultLose = "{\"v\":1,\"kind\":\"result\",\"result\":\"lose\",\"round\":1}";

    private static string LootObjective(int current, int target) =>
        $"{{\"type\":\"LootX\",\"result\":\"win\",\"complete\":false,\"unable\":false,\"optional\":false,\"enoughToWinAlone\":false,\"winsDespiteExhaustion\":false,\"current\":{current},\"target\":{target}}}";

    private static string ReachRoundObjective(int round, string result = "win") =>
        $"{{\"type\":\"ReachRound\",\"result\":\"{result}\",\"complete\":false,\"unable\":false,\"optional\":false,\"enoughToWinAlone\":false,\"winsDespiteExhaustion\":false,\"reachRound\":{round},\"countFromActivation\":false,\"roundActivatedOn\":0}}";

    private static string LiveAt(int round, int enemyHealth, string? objectives = null)
    {
        var line = Live(round, Select, [LivePlayer("AxeID", hand: 8)], [Monster("enemy", "OozeID", enemyHealth)]);
        return objectives is null ? line : line[..^1] + $",\"objectives\":[{objectives}]}}";
    }

    private static WinTile Win(params string[] lines) => Build(Segment(lines)).Tiles.Win;

    [Fact]
    public void The_win_tile_says_there_is_no_live_data_before_the_first_live_line()
    {
        var win = Win(PhaseLine(Select, 1));

        Assert.Equal(("no-live", null), (win.Availability, win.Chance));
    }

    [Fact]
    public void The_win_tile_waits_for_the_rules_data()
    {
        var win = Build(Segment(LiveAt(1, 6)), withRules: false).Tiles.Win;

        Assert.Equal(("loading", null), (win.Availability, win.Chance));
    }

    [Fact]
    public void The_win_tile_assumes_kill_everything_when_the_journal_has_no_objectives()
    {
        var win = Win(LiveAt(1, 6));

        Assert.Equal(("ok", 1, false), (win.Availability, win.Round, win.ObjectivesKnown));
        Assert.InRange(win.Chance!.Value, 0.0001, 0.9999);
        var row = Assert.Single(win.Objectives);
        Assert.Equal(("KillAllEnemies", "win", true), (row.Type, row.Result, row.Modelled));
    }

    [Fact]
    public void The_win_tile_names_what_the_race_rests_on()
    {
        var drivers = Win(LiveAt(1, 6)).Drivers!;

        Assert.Equal((6.0, null), (drivers.DamageNeeded, drivers.RoundsToSurvive));
        Assert.Equal(("health", "AxeID", "Axe Thrower"), (drivers.LimitKind, drivers.LimitedById, drivers.LimitedByName)); // 8 health at the prior 2.7 a round
        Assert.Equal(8 / OutlookSettings.Default.PriorDamageTaken, drivers.RoundsLeft, 3);
        Assert.True(drivers.PartyDamagePerRound > 0);
    }

    [Fact]
    public void The_win_tile_says_why_the_chance_is_what_it_is()
    {
        var win = Win(LiveAt(1, 6));

        var why = win.Why!;
        Assert.StartsWith("Needs 6 enemy health; the party deals ", why.Need);
        Assert.StartsWith("Health runs out first for the Axe Thrower (", why.Ends);
        Assert.Null(why.Change); // no earlier round start to compare with
    }

    [Fact]
    public void The_win_tile_says_which_way_the_chance_moved_since_the_last_round_start_and_why()
    {
        var win = Win(LiveAt(1, 20), Hit("OozeID", "g1", 12, 8, round: 1), LiveAt(2, 8));

        var change = win.Why!.Change!;
        Assert.StartsWith("+", change);
        Assert.Contains("% since round 1: ", change);
    }

    [Fact]
    public void The_win_tile_lists_what_would_raise_the_chance_best_first()
    {
        var win = Win(LiveAt(1, 30));

        Assert.InRange(win.Levers.Length, 1, WinLevers.Most);
        Assert.Equal(win.Levers.Select(lever => lever.Gain).OrderByDescending(gain => gain), win.Levers.Select(lever => lever.Gain));
        Assert.All(win.Levers, lever => Assert.True(lever.Gain >= WinLevers.LeastGain));
    }

    [Fact]
    public void The_win_tile_says_nothing_of_why_once_the_game_has_said_how_it_ended_or_when_there_is_no_chance()
    {
        var over = Win(LiveAt(1, 6), ResultWin);
        var unmodelled = Win(LiveAt(2, 6, LootObjective(2, 6)));

        Assert.All(new[] { over, unmodelled }, win =>
        {
            Assert.Null(win.Why);
            Assert.Empty(win.Levers);
        });
    }

    [Fact]
    public void The_win_tile_reads_the_objectives_the_plugin_wrote()
    {
        var win = Win(LiveAt(3, 6, ReachRoundObjective(10)));

        Assert.Equal(("ok", true), (win.Availability, win.ObjectivesKnown));
        var row = Assert.Single(win.Objectives);
        Assert.Equal(("ReachRound", "round 3 of 10", 0.2), (row.Type, row.Detail, row.Progress));
        Assert.Equal(8.0, win.Drivers!.RoundsToSurvive);
    }

    [Fact]
    public void The_win_tile_shows_progress_but_no_chance_for_objectives_it_cannot_judge()
    {
        var win = Win(LiveAt(2, 6, LootObjective(2, 6)));

        Assert.Equal(("unmodelled", null, null), (win.Availability, win.Chance, win.Drivers));
        var row = Assert.Single(win.Objectives);
        Assert.Equal((false, "2 of 6"), (row.Modelled, row.Detail));
    }

    [Fact]
    public void The_win_tile_gives_the_result_once_the_game_has_said_it()
    {
        var won = Win(LiveAt(1, 6), ResultWin);
        var lost = Win(LiveAt(1, 6), ResultLose);

        Assert.Equal(("over", "win", 1.0), (won.Availability, won.Result, won.Chance));
        Assert.Equal(("over", "lose", 0.0), (lost.Availability, lost.Result, lost.Chance));
    }

    private static string FinishedByGame(string scenarioResult) =>
        $"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventActorFinishedScenario\",\"ScenarioResult\":\"{scenarioResult}\",\"ActorClassID\":\"AxeID\",\"Round\":1}}}}";

    [Fact]
    public void The_win_tile_reads_the_result_from_the_games_own_finished_event_when_the_plugin_wrote_none()
    {
        var won = Win(LiveAt(1, 6), FinishedByGame("Win"));
        var lost = Win(LiveAt(1, 6), FinishedByGame("Lose"));

        Assert.Equal(("over", "win", 1.0), (won.Availability, won.Result, won.Chance));
        Assert.Equal(("over", "lose", 0.0), (lost.Availability, lost.Result, lost.Chance));
    }

    [Fact]
    public void The_win_tile_says_the_party_surrendered_and_gives_no_chance()
    {
        var withRules = Win(LiveAt(1, 6), FinishedByGame("Resign"));
        var withoutRules = Build(Segment(LiveAt(1, 6), FinishedByGame("Resign")), withRules: false).Tiles.Win;

        Assert.Equal(("over", "resign", null), (withRules.Availability, withRules.Result, withRules.Chance));
        Assert.Equal(("over", "resign", null), (withoutRules.Availability, withoutRules.Result, withoutRules.Chance));
    }

    [Fact]
    public void The_win_tile_keeps_the_chance_at_each_round_start_for_the_sparkline()
    {
        var win = Win(LiveAt(1, 20), Hit("OozeID", "g1", 12, 8, round: 1), LiveAt(2, 8), Hit("OozeID", "g1", 8, 0, round: 2), LiveAt(3, 0));

        Assert.Equal(1, win.FirstRound);
        Assert.Equal(3, win.ByRound.Length);
        Assert.True(win.ByRound[0] < win.ByRound[1]);
        Assert.Equal(1.0, win.ByRound[2]);
    }

    [Fact]
    public void The_win_tile_starts_the_history_at_the_first_round_with_a_chance()
    {
        var win = Win(LiveAt(1, 6, LootObjective(0, 6)), LiveAt(2, 6), LiveAt(3, 6));

        Assert.Equal(2, win.FirstRound);
        Assert.Equal(2, win.ByRound.Length);
    }

    [Fact]
    public void Rejects_a_missing_segment()
    {
        Assert.Throws<ArgumentNullException>(() => OverlayStateBuilder.Build(null!, null, RulesState.Loading));
    }
}
