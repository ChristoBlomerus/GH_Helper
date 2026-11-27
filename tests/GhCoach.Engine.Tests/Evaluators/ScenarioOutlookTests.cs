using System.Collections.Immutable;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>
/// The win chance of a whole scenario segment (docs/phase-2-m5-plan.md §3.4 and §3.5): what the journal says about each living character
/// and the objectives, turned into the damage race. Class IDs are invented; the field names are the game's.
/// </summary>
public sealed class ScenarioOutlookTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";
    private static readonly OutlookSettings Settings = OutlookSettings.Default;

    private static string PlayerJson(string classId, int health = 10, int hand = 8, int discard = 0) =>
        $"{{\"class\":\"{classId}\",\"health\":{health},\"maxHealth\":10,\"longResting\":false,\"hand\":[{Ids(hand)}],\"round\":[],\"discard\":[{Ids(discard)}],\"lost\":[]}}";

    private static string Ids(int count) => string.Join(",", Enumerable.Range(1, count));

    private static string Foe(string classId, int health, int maxHealth = 10, string faction = "enemy") =>
        $"{{\"faction\":\"{faction}\",\"class\":\"{classId}\",\"health\":{health},\"maxHealth\":{maxHealth},\"summon\":false}}";

    private static string Live(int round, string[] players, string[] monsters, string? objectives = null) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{Select}\",\"round\":{round},\"players\":[{string.Join(",", players)}],\"monsters\":[{string.Join(",", monsters)}],\"heroSummons\":[],\"elements\":{{}}{(objectives is null ? "" : $",\"objectives\":{objectives}")}}}";

    /// <summary>One hit by <paramref name="attacker"/> on an enemy, leaving it at 0 health or more (so no overkill).</summary>
    private static string Hit(int taken, int round, string attacker = "AxeID", string attackerType = "Player") =>
        "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"OozeID\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"g1\",\"ActedOnByClassID\":\""
        + attacker + "\",\"ActedOnType\":\"" + attackerType + "\",\"DamageTaken\":" + taken + ",\"Shielded\":0,\"CauseOfDamage\":\"EnemyAttack\",\"Round\":" + round + ",\"Health\":3}}";

    private static string Wound(int taken, int round, string victim = "AxeID") =>
        "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"" + victim + "\",\"ActorType\":\"Player\",\"ActorGuid\":\"" + victim
        + "-g\",\"ActedOnByClassID\":\"OozeID\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":" + taken + ",\"CauseOfDamage\":\"EnemyAttack\",\"Round\":" + round + "}}";

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add("AxeID", new CharacterClass("AxeID", "$AxeName$", 10, [], null, "PupID")),
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    [Fact]
    public void Nothing_can_be_said_before_the_first_live_line()
    {
        var segment = Segment("{\"v\":1,\"kind\":\"phase\",\"phase\":\"" + Select + "\",\"round\":1}");

        Assert.Null(ScenarioOutlook.Now(segment, Rules(), Settings));
        Assert.Empty(ScenarioOutlook.RoundChances(segment, Rules(), Settings));
    }

    [Fact]
    public void Without_objectives_in_the_journal_the_kill_everything_win_is_assumed()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 6)]));

        var point = ScenarioOutlook.Now(segment, Rules(), Settings)!;

        Assert.Equal((false, 6.0), (point.ObjectivesKnown, point.Outlook.DamageNeeded));
        Assert.True(point.Assessment.Assumed);
    }

    [Fact]
    public void Objectives_in_the_journal_replace_the_assumption()
    {
        var objectives = "[{\"type\":\"ReachRound\",\"result\":\"win\",\"complete\":false,\"unable\":false,\"optional\":false,\"enoughToWinAlone\":false,\"winsDespiteExhaustion\":false,\"reachRound\":5,\"countFromActivation\":false,\"roundActivatedOn\":0}]";
        var segment = Segment(Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 6)], objectives));

        var point = ScenarioOutlook.Now(segment, Rules(), Settings)!;

        Assert.Equal((true, 4.0), (point.ObjectivesKnown, point.Outlook.RoundsToSurvive));
    }

    [Fact]
    public void Only_enemies_that_are_alive_and_not_allies_are_work_to_do()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 6), Foe("GhoulID", 4), Foe("PriestID", 9, faction: "ally"), Foe("DeadID", 0)]));

        var point = ScenarioOutlook.Now(segment, Rules(), Settings)!;

        Assert.Equal(10.0, point.Outlook.DamageNeeded);
    }

    [Fact]
    public void Characters_that_are_down_leave_the_race()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID", health: 0)], [Foe("OozeID", 6)]));

        var point = ScenarioOutlook.Now(segment, Rules(), Settings)!;

        Assert.Equal(0.0, point.Outlook.Chance);
    }

    [Fact]
    public void The_observed_damage_pulls_the_rate_away_from_the_prior()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]));

        var rate = ScenarioOutlook.Now(segment, Rules(), Settings)!.Outlook.DamagePerRound;

        Assert.Equal((12 + 2 * Settings.PriorDamagePerRound) / 3, rate, 9);
    }

    [Fact]
    public void Damage_in_the_round_under_way_is_not_counted_until_the_round_is_over()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]), Hit(30, 2));

        var rate = ScenarioOutlook.Now(segment, Rules(), Settings)!.Outlook.DamagePerRound;

        Assert.Equal((12 + 2 * Settings.PriorDamagePerRound) / 3, rate, 9);
    }

    [Fact]
    public void A_summons_damage_counts_for_its_owner()
    {
        var withPup = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1, "PupID", "HeroSummon"), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]));
        var byAxe = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]));

        var pup = ScenarioOutlook.Now(withPup, Rules(), Settings)!.Outlook.DamagePerRound;
        var axe = ScenarioOutlook.Now(byAxe, Rules(), Settings)!.Outlook.DamagePerRound;

        Assert.Equal(axe, pup, 9);
    }

    [Fact]
    public void Damage_taken_shortens_what_a_characters_health_lasts()
    {
        var calm = Segment(Live(1, [PlayerJson("AxeID", health: 6)], [Foe("OozeID", 20)]), Live(2, [PlayerJson("AxeID", health: 6)], [Foe("OozeID", 20)]));
        var battered = Segment(Live(1, [PlayerJson("AxeID", health: 6)], [Foe("OozeID", 20)]), Wound(8, 1), Live(2, [PlayerJson("AxeID", health: 6)], [Foe("OozeID", 20)]));

        var calmRounds = ScenarioOutlook.Now(calm, Rules(), Settings)!.Outlook.RoundsLeft;
        var batteredRounds = ScenarioOutlook.Now(battered, Rules(), Settings)!.Outlook.RoundsLeft;

        Assert.True(batteredRounds < calmRounds);
    }

    [Fact]
    public void A_characters_cards_last_for_the_rounds_they_pay_for_long_rests_included()
    {
        var healthy = Segment(Live(1, [PlayerJson("AxeID", health: 200, hand: 8)], [Foe("OozeID", 20)]));

        var outlook = ScenarioOutlook.Now(healthy, Rules(), Settings)!.Outlook;

        // 8 cards pay for 16 turns and 6 long rests between them: the damage per round it is set against counts the rest rounds too.
        Assert.Equal((22.0, "cards"), (outlook.RoundsLeft, outlook.LimitKind));
    }

    [Fact]
    public void There_is_one_chance_per_round_start_and_it_rises_as_the_enemies_fall()
    {
        var segment = Segment(
            Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]),
            Hit(12, 1),
            Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]),
            Hit(8, 2),
            Live(3, [PlayerJson("AxeID")], [Foe("OozeID", 0)]));

        var chances = ScenarioOutlook.RoundChances(segment, Rules(), Settings);

        Assert.Equal([1, 2, 3], chances.Select(c => c.Round));
        Assert.True(chances[0].Chance < chances[1].Chance);
        Assert.Equal(1.0, chances[2].Chance);
    }

    [Fact]
    public void The_chance_at_a_round_start_does_not_change_as_the_scenario_goes_on()
    {
        var early = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]));
        var late = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]), Hit(8, 2), Live(3, [PlayerJson("AxeID")], [Foe("OozeID", 0)]));
        var rules = Rules();

        var then = ScenarioOutlook.RoundChances(early, rules, Settings);
        var later = ScenarioOutlook.RoundChances(late, rules, Settings);

        Assert.Equal(then.Select(c => c.Chance), later.Take(2).Select(c => c.Chance));
    }

    [Fact]
    public void Asking_again_gives_the_same_answer()
    {
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 20)]), Hit(12, 1), Live(2, [PlayerJson("AxeID")], [Foe("OozeID", 8)]));
        var rules = Rules();

        Assert.Equal(
            ScenarioOutlook.RoundChances(segment, rules, Settings).Select(c => (c.Round, c.Chance)),
            ScenarioOutlook.RoundChances(segment, rules, Settings).Select(c => (c.Round, c.Chance)));
        Assert.Equal(ScenarioOutlook.Now(segment, rules, Settings)!.Outlook, ScenarioOutlook.Now(segment, rules, Settings)!.Outlook);
    }

    [Fact]
    public void A_round_whose_objectives_have_no_model_has_no_chance()
    {
        var objectives = "[{\"type\":\"LootX\",\"result\":\"win\",\"complete\":false,\"unable\":false,\"optional\":false,\"enoughToWinAlone\":false,\"winsDespiteExhaustion\":false,\"current\":1,\"target\":6}]";
        var segment = Segment(Live(1, [PlayerJson("AxeID")], [Foe("OozeID", 6)], objectives));

        Assert.Null(ScenarioOutlook.Now(segment, Rules(), Settings)!.Outlook.Chance);
        Assert.Null(Assert.Single(ScenarioOutlook.RoundChances(segment, Rules(), Settings)).Chance);
    }
}
