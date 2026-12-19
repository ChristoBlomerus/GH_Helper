using GhCoach.Engine.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The records' rules (docs/phase-4-review-plan.md §4l, L3): what a scenario is as an attempt, which attempts count and how the figures compare.</summary>
public sealed class RecordsBookTests : IDisposable
{
    private const string Axe = "AxeID";
    private const string Ooze = "OozeID";
    private const string Campaign = "C1";
    private const string AttemptId = "journal-2.ndjson#1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghcoach-records-book-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Never created by the test.
        }
    }

    private static string J(string text) => text.Replace('\'', '"');

    private static string ScenarioLine(string? campaign = Campaign, string? scenario = "S1") =>
        J("{'v':1,'kind':'scenario'" + (campaign is null ? "" : $",'campaign':'{campaign}'") + (scenario is null ? "" : $",'scenario':'{scenario}'") + "}");

    private static string ResultLine(string result) => J($"{{'v':1,'kind':'result','result':'{result}','round':5}}");

    /// <summary>The game's own finished event, the only line that says the players resigned.</summary>
    private static string GameFinished(string scenarioResult) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorFinishedScenario','ScenarioResult':'{scenarioResult}','Round':5}}}}");

    private static string AxeHitsOoze(int round, int taken = 5, int health = 3, string guid = "o1") =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorDamaged','ActorClassID':'{Ooze}','ActorType':'Enemy','ActorGuid':'{guid}','ActedOnByClassID':'{Axe}','ActedOnType':'Player','DamageTaken':{taken},'CauseOfDamage':'PlayerAttack','Health':{health},'Round':{round}}}}}");

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static RecordAttempt Past(string id, string scenario, string? result, int damage = 0, int kills = 0, string classId = Axe) =>
        new(
            id,
            scenario,
            result,
            1000,
            new Dictionary<string, IReadOnlyDictionary<string, int>> { [classId] = new Dictionary<string, int> { ["damage"] = damage, ["kills"] = kills, ["biggestHit"] = damage } });

    private static RecordsFile History(params RecordAttempt[] attempts) => new(RecordsFile.Version, Campaign, attempts);

    private static RecordAttempt AttemptOf(RecordsFile history, ScenarioSegment segment) =>
        RecordsBook.AttemptOf(history, AttemptId, segment, OverlayStateBuilder.RecordFigures(segment, null), now: 5000);

    private static RecordsTile Tile(ScenarioSegment segment, RecordsFile history) =>
        OverlayStateBuilder.Build(segment, rules: null, RulesState.Loading, null, new RecordsInput(AttemptId, history)).Tiles.Records;

    private static RecordFigure Figure(RecordsTile tile, string stat) =>
        Assert.Single(Assert.Single(tile.Characters).Figures, figure => figure.Stat == stat);

    // ---- a scenario as an attempt ----

    [Fact]
    public void A_scenario_is_an_attempt_with_its_scenario_id_its_result_and_each_characters_figures()
    {
        var segment = Segment(ScenarioLine(scenario: "S4"), AxeHitsOoze(1, taken: 5, health: 3), AxeHitsOoze(2, taken: 8, health: -1, guid: "o2"), ResultLine("win"));

        var attempt = AttemptOf(History(), segment);

        Assert.Equal((AttemptId, "S4", "win", 5000L), (attempt.Id, attempt.ScenarioId, attempt.Result, attempt.When));
        Assert.Equal(12, attempt.Characters[Axe]["damage"]);
        Assert.Equal(7, attempt.Characters[Axe]["biggestHit"]);
        Assert.Equal(1, attempt.Characters[Axe]["kills"]);
        Assert.Null(attempt.Continues);
    }

    [Fact]
    public void A_scenario_still_going_has_no_result()
    {
        var attempt = AttemptOf(History(), Segment(ScenarioLine(), AxeHitsOoze(1)));

        Assert.Null(attempt.Result);
    }

    [Fact]
    public void A_scenario_line_without_a_scenario_makes_an_unknown_scenario()
    {
        var attempt = AttemptOf(History(), Segment(ScenarioLine(scenario: null), AxeHitsOoze(1)));

        Assert.Equal(RecordsBook.UnknownScenario, attempt.ScenarioId);
    }

    [Fact]
    public void A_scenario_saved_before_keeps_the_time_it_was_first_saved()
    {
        var before = Past(AttemptId, "S1", null, damage: 1) with { When = 123 };

        var attempt = AttemptOf(History(before), Segment(ScenarioLine(), AxeHitsOoze(1)));

        Assert.Equal(123L, attempt.When);
    }

    // ---- carrying on after the game was closed ----

    [Fact]
    public void A_scenario_read_from_its_middle_adds_the_figures_of_the_unfinished_attempt_of_the_same_scenario()
    {
        var earlier = Past("journal-1.ndjson#1", "S1", null, damage: 20, kills: 2);
        var segment = Segment(ScenarioLine(), AxeHitsOoze(4, taken: 5, health: 3));

        var attempt = AttemptOf(History(earlier), segment);

        Assert.Equal("journal-1.ndjson#1", attempt.Continues);
        Assert.Equal(25, attempt.Characters[Axe]["damage"]);
        Assert.Equal(2, attempt.Characters[Axe]["kills"]);
    }

    [Fact]
    public void The_biggest_hit_of_a_scenario_carried_on_stays_the_larger_of_the_two_parts()
    {
        var earlier = Past("journal-1.ndjson#1", "S1", null, damage: 20);
        var segment = Segment(ScenarioLine(), AxeHitsOoze(4, taken: 5, health: 3));

        Assert.Equal(20, AttemptOf(History(earlier), segment).Characters[Axe]["biggestHit"]);
    }

    [Fact]
    public void An_unfinished_attempt_at_another_scenario_is_not_carried_on()
    {
        var segment = Segment(ScenarioLine(), AxeHitsOoze(4));

        var attempt = AttemptOf(History(Past("journal-1.ndjson#1", "S2", null, damage: 20)), segment);

        Assert.Null(attempt.Continues);
        Assert.Equal(5, attempt.Characters[Axe]["damage"]);
    }

    [Fact]
    public void A_scenario_the_journal_did_not_name_is_never_taken_for_one_that_was_left_unfinished()
    {
        var earlier = Past("journal-1.ndjson#1", RecordsBook.UnknownScenario, null, damage: 20);

        var attempt = AttemptOf(History(earlier), Segment(ScenarioLine(scenario: null), AxeHitsOoze(4)));

        Assert.Null(attempt.Continues);
        Assert.Equal(5, attempt.Characters[Axe]["damage"]);
    }

    [Fact]
    public void A_scenario_read_from_its_first_round_carries_nothing_on()
    {
        var attempt = AttemptOf(History(Past("journal-1.ndjson#1", "S1", null, damage: 20)), Segment(ScenarioLine(), AxeHitsOoze(1)));

        Assert.Null(attempt.Continues);
    }

    [Fact]
    public void A_finished_attempt_is_not_carried_on()
    {
        var attempt = AttemptOf(History(Past("journal-1.ndjson#1", "S1", "win", damage: 20)), Segment(ScenarioLine(), AxeHitsOoze(4)));

        Assert.Null(attempt.Continues);
    }

    [Fact]
    public void Working_the_attempt_out_again_after_it_was_saved_gives_the_same_figures()
    {
        var earlier = Past("journal-1.ndjson#1", "S1", null, damage: 20);
        var segment = Segment(ScenarioLine(), AxeHitsOoze(4, taken: 5, health: 3));
        var saved = AttemptOf(History(earlier), segment);

        var again = AttemptOf(History(earlier with { Result = "resumed" }, saved), segment);

        Assert.Equal(saved.Continues, again.Continues);
        Assert.Equal(25, again.Characters[Axe]["damage"]);
    }

    // ---- the tile ----

    [Fact]
    public void Without_a_records_folder_the_tile_says_it_is_off()
    {
        var tile = OverlayStateBuilder.Build(Segment(ScenarioLine(), AxeHitsOoze(1)), rules: null, RulesState.Loading).Tiles.Records;

        Assert.Equal(RecordsTile.None("off"), tile);
    }

    [Fact]
    public void A_journal_with_no_campaign_says_so_and_a_journal_with_one_does_not()
    {
        var unnamed = Tile(Segment(AxeHitsOoze(1)), History());
        var named = Tile(Segment(ScenarioLine(), AxeHitsOoze(1)), History());

        Assert.Equal(("ok", false), (unnamed.Availability, unnamed.CampaignKnown));
        Assert.Equal(("ok", true), (named.Availability, named.CampaignKnown));
    }

    [Fact]
    public void A_journal_with_no_campaign_is_filed_under_no_campaign_and_a_named_one_under_its_key()
    {
        Assert.Equal("No campaign", RecordsBook.CampaignOf(Segment(AxeHitsOoze(1))));
        Assert.Equal(Campaign, RecordsBook.CampaignOf(Segment(ScenarioLine(), AxeHitsOoze(1))));
    }

    [Fact]
    public void A_figure_is_this_scenarios_figure_beside_the_best_of_the_finished_ones_and_the_best_of_this_scenario()
    {
        var history = History(Past("old#1", "S1", "win", damage: 4), Past("old#2", "S2", "lose", damage: 9));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1, taken: 5, health: 3)), history);

        var damage = Figure(tile, "damage");
        Assert.Equal(("ok", 2), (tile.Availability, tile.Played));
        Assert.Equal((5, 9, "S2", 4, false), (damage.Now, damage.Best, damage.BestScenario, damage.BestHere, damage.IsNew));
    }

    [Fact]
    public void A_figure_that_beats_the_best_is_a_new_record()
    {
        var history = History(Past("old#1", "S2", "win", damage: 3));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1, taken: 5, health: 3)), history);

        Assert.True(Figure(tile, "damage").IsNew);
    }

    [Fact]
    public void A_scenario_the_players_resigned_from_has_no_new_records_but_keeps_its_figures_beside_the_bests()
    {
        var history = History(Past("old#1", "S2", "win", damage: 3));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1, taken: 5, health: 3), GameFinished("Resign")), history);

        var damage = Figure(tile, "damage");
        Assert.Equal((5, 3, false), (damage.Now, damage.Best, damage.IsNew));
    }

    [Fact]
    public void A_figure_that_only_equals_the_best_is_not_a_new_record()
    {
        var history = History(Past("old#1", "S2", "win", damage: 5));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1, taken: 5, health: 3)), history);

        Assert.False(Figure(tile, "damage").IsNew);
    }

    [Fact]
    public void A_first_figure_is_not_a_record_because_there_was_nothing_to_beat()
    {
        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1)), History());

        var damage = Figure(tile, "damage");
        Assert.Equal((5, null, false), (damage.Now, damage.Best, damage.IsNew));
    }

    [Fact]
    public void A_best_of_nothing_is_not_a_record_to_beat()
    {
        var history = History(Past("old#1", "S2", "win", damage: 0, kills: 0));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1, taken: 5, health: -1)), history);

        var kills = Figure(tile, "kills");
        Assert.Equal((1, 0, false), (kills.Now, kills.Best, kills.IsNew));
    }

    [Fact]
    public void Attempts_that_never_finished_and_this_scenarios_own_saved_copy_set_no_best()
    {
        var history = History(Past("old#1", "S2", null, damage: 50), Past("old#2", "S2", "resumed", damage: 60), Past(AttemptId, "S1", "win", damage: 99));

        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1)), history);

        var damage = Figure(tile, "damage");
        Assert.Equal((0, null), (tile.Played, damage.Best));
    }

    [Fact]
    public void The_best_here_is_not_filled_in_for_a_scenario_the_journal_did_not_name()
    {
        var history = History(Past("old#1", RecordsBook.UnknownScenario, "win", damage: 4));

        var tile = Tile(Segment(ScenarioLine(scenario: null), AxeHitsOoze(1)), history);

        var damage = Figure(tile, "damage");
        Assert.Equal((4, null), (damage.Best, damage.BestHere));
    }

    [Fact]
    public void Every_character_of_the_party_has_a_figure_for_every_stat_in_the_pages_order()
    {
        var tile = Tile(Segment(ScenarioLine(), AxeHitsOoze(1)), History());

        Assert.Equal(RecordStat.All, Assert.Single(tile.Characters).Figures.Select(figure => figure.Stat));
    }

    // ---- keeping a scenario ----

    private RecordsStore Store() => new(Path.Combine(_root, "records"), TextWriter.Null);

    private static void Keep(RecordsStore store, ScenarioSegment segment) =>
        RecordsBook.Keep(store, AttemptId, segment, OverlayStateBuilder.RecordFigures(segment, null), now: 5000);

    [Fact]
    public void A_finished_scenario_is_kept_with_its_result()
    {
        var store = Store();

        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1), ResultLine("win")));

        var attempt = Assert.Single(store.Load(Campaign).Attempts);
        Assert.Equal((AttemptId, "win"), (attempt.Id, attempt.Result));
    }

    [Fact]
    public void A_scenario_still_going_is_kept_so_a_later_launch_can_carry_it_on()
    {
        var store = Store();

        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1)));

        Assert.Null(Assert.Single(store.Load(Campaign).Attempts).Result);
    }

    [Fact]
    public void Keeping_the_same_scenario_again_updates_it_instead_of_adding_another()
    {
        var store = Store();
        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1)));

        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1), AxeHitsOoze(2, guid: "o2"), ResultLine("lose")));

        var attempt = Assert.Single(store.Load(Campaign).Attempts);
        Assert.Equal(("lose", 10), (attempt.Result, attempt.Characters[Axe]["damage"]));
    }

    [Fact]
    public void A_scenario_the_players_resigned_from_is_not_kept()
    {
        var store = Store();
        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1)));

        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(1), GameFinished("Resign")));

        Assert.Empty(store.Load(Campaign).Attempts);
    }

    [Fact]
    public void A_scenario_carried_on_and_finished_leaves_one_counting_attempt_with_both_parts()
    {
        var store = Store();
        store.Save(Campaign, Past("journal-1.ndjson#1", "S1", null, damage: 20));

        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(4), ResultLine("win")));
        Keep(store, Segment(ScenarioLine(), AxeHitsOoze(4), ResultLine("win")));

        var counted = Assert.Single(store.Load(Campaign).Attempts, attempt => attempt.IsFinished);
        Assert.Equal(25, counted.Characters[Axe]["damage"]);
        Assert.Equal("resumed", store.Load(Campaign).Attempts.Single(attempt => attempt.Id == "journal-1.ndjson#1").Result);
    }

    [Fact]
    public void A_journal_that_names_no_campaign_is_kept_apart_from_every_named_one()
    {
        var store = Store();

        Keep(store, Segment(AxeHitsOoze(1), ResultLine("win")));

        Assert.Single(store.Load("No campaign").Attempts);
        Assert.Empty(store.Load(Campaign).Attempts);
    }
}
