using System.Text.Json;
using GhCoach.Engine.Journal;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// Lines in, scenario segments and session dumps out: counting, change tracking, lag and when a scenario's file is written
/// (docs/phase-1-plan.md §3.1).
/// </summary>
public sealed class JournalPipelineTests : IDisposable
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    private readonly string _sessions = Path.Combine(Path.GetTempPath(), "ghcoach-pipeline-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_sessions, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
    }

    private static string Phase(string name, int round, long? t = null) =>
        $"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}{(t is { } time ? $",\"t\":{time}" : "")}}}";

    private static string Event(string type, int round, long? t = null) =>
        $"{{\"v\":1,\"kind\":\"event\",{(t is { } time ? $"\"t\":{time}," : "")}\"data\":{{\"$type\":\"{type}\",\"Round\":{round}}}}}";

    private string[] Dumps() => Directory.Exists(_sessions) ? [.. Directory.EnumerateFiles(_sessions).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)] : [];

    private JournalPipeline Create(bool rulesReady = true, RecordsStore? records = null)
    {
        JournalPipeline? pipeline = null;
        var rules = new RulesHolder(() => pipeline?.RulesSettled());
        if (rulesReady)
            rules.LoadAsync(Path.Combine(_sessions, "no-export"), RulesHolder.DefaultLoad("campaign"), TextWriter.Null, CancellationToken.None).GetAwaiter().GetResult(); // missing folder: settled at once
        pipeline = new JournalPipeline(rules, new SessionDumper(_sessions, TextWriter.Null), _time, records);
        _rules = rules;
        return pipeline;
    }

    private RecordsStore Records() => new(Path.Combine(_sessions, "records"), TextWriter.Null);

    private const string CampaignLine = "{\"v\":1,\"kind\":\"scenario\",\"campaign\":\"C1\",\"scenario\":\"S1\"}";
    private const string WonLine = "{\"v\":1,\"kind\":\"result\",\"result\":\"win\",\"round\":2}";

    private static string AxeHitsOoze(int taken, int round = 1) =>
        $"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"OozeID\",\"ActorType\":\"Enemy\",\"ActorGuid\":\"o1\",\"ActedOnByClassID\":\"AxeID\",\"ActedOnType\":\"Player\",\"DamageTaken\":{taken},\"CauseOfDamage\":\"PlayerAttack\",\"Health\":3,\"Round\":{round}}}}}";

    [Fact]
    public void A_finished_scenario_is_put_into_the_records_of_its_campaign()
    {
        var records = Records();
        var pipeline = Create(records: records);
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5), WonLine]);

        var attempt = Assert.Single(records.Load("C1").Attempts);
        Assert.Equal(("journal-1.ndjson#1", "S1", "win", 5), (attempt.Id, attempt.ScenarioId, attempt.Result, attempt.Characters["AxeID"]["damage"]));
    }

    [Fact]
    public void A_scenario_that_is_not_finished_is_put_into_the_records_when_the_host_ends()
    {
        var records = Records();
        var pipeline = Create(records: records);
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5)]);
        Assert.Empty(records.Load("C1").Attempts);

        pipeline.Complete();

        Assert.Null(Assert.Single(records.Load("C1").Attempts).Result);
    }

    [Fact]
    public void A_scenario_held_until_the_rules_settle_reaches_the_records_when_it_is_written()
    {
        var records = Records();
        var pipeline = Create(rulesReady: false, records: records);
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5), WonLine]);
        Assert.Empty(records.Load("C1").Attempts);

        pipeline.Complete();

        Assert.Equal("win", Assert.Single(records.Load("C1").Attempts).Result);
    }

    [Fact]
    public void The_state_shows_this_scenario_beside_the_campaigns_finished_ones()
    {
        var records = Records();
        records.Save("C1", new RecordAttempt("old#1", "S0", "win", 1, new Dictionary<string, IReadOnlyDictionary<string, int>> { ["AxeID"] = new Dictionary<string, int> { ["damage"] = 3 } }));
        var pipeline = Create(records: records);
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5)]);

        Assert.True(pipeline.TryBuildState(out var state, out _));

        var tile = state!.Tiles.Records;
        var damage = Assert.Single(Assert.Single(tile.Characters).Figures, figure => figure.Stat == "damage");
        Assert.Equal(("ok", 1, 5, 3, true), (tile.Availability, tile.Played, damage.Now, damage.Best, damage.IsNew));
    }

    [Fact]
    public void Without_a_records_store_the_state_says_records_are_off_and_nothing_is_written()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5), WonLine]);

        Assert.True(pipeline.TryBuildState(out var state, out _));

        Assert.Equal("off", state!.Tiles.Records.Availability);
        Assert.False(Directory.Exists(Path.Combine(_sessions, "records")));
    }

    [Fact]
    public void A_store_with_no_folder_is_the_same_as_none()
    {
        var pipeline = Create(records: new RecordsStore(null, TextWriter.Null));
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), CampaignLine, AxeHitsOoze(5), WonLine]);

        Assert.True(pipeline.TryBuildState(out var state, out _));

        Assert.Equal("off", state!.Tiles.Records.Availability);
    }

    private RulesHolder _rules = null!;

    private const string MapLine = "{\"v\":1,\"kind\":\"map\",\"round\":1,\"width\":1,\"height\":1,\"hexes\":[],\"props\":[]}";

    private static string LiveLine(string phase, int round = 1) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[]}}";

    [Fact]
    public void The_input_of_an_ask_is_the_scenarios_events_then_its_latest_map_and_live_lines()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), MapLine, Event("SEventRound", 1), LiveLine("ActionSelection"), Event("SEventPhase", 1)]);

        Assert.True(pipeline.TryGetAskInput(out var input));
        Assert.NotNull(input);

        Assert.Equal([JournalKind.Event, JournalKind.Event, JournalKind.Map, JournalKind.Live], input.Select(entry => entry.Kind));
        Assert.Equal("ActionSelection", input[^1].Phase);
    }

    [Fact]
    public void There_is_no_input_for_an_ask_until_a_live_line_has_come()
    {
        var pipeline = Create();

        Assert.False(pipeline.TryGetAskInput(out _));

        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), MapLine, Event("SEventRound", 1)]);

        Assert.False(pipeline.TryGetAskInput(out var input));
        Assert.Null(input);
    }

    [Fact]
    public void The_input_of_an_ask_is_a_copy_that_later_lines_do_not_change()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([LiveLine("ActionSelection"), Event("SEventRound", 1)]);
        Assert.True(pipeline.TryGetAskInput(out var input));
        Assert.NotNull(input);
        var before = input.Count;

        pipeline.LinesRead([Event("SEventRound", 1), LiveLine("Action")]);

        Assert.Equal(before, input.Count);
        Assert.Equal("ActionSelection", input[^1].Phase);
    }

    [Fact]
    public void The_input_of_a_review_is_every_line_of_the_scenario_in_order()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), MapLine, LiveLine("ActionSelection"), Event("SEventRound", 1)]);
        pipeline.LinesRead([LiveLine("EndTurn"), Event("SEventRound", 1)]);

        Assert.True(pipeline.TryGetReviewInput(out var input));

        Assert.NotNull(input);
        Assert.Equal(("journal-1.ndjson", 1), (input.File, input.Scenario));
        Assert.Equal(
            [JournalKind.Phase, JournalKind.Map, JournalKind.Live, JournalKind.Event, JournalKind.Live, JournalKind.Event],
            input.Lines.Select(entry => entry.Kind));
    }

    [Fact]
    public void The_input_of_a_review_starts_again_with_the_next_scenario_and_with_the_next_file()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 5), Event("SEventRound", 5), Phase(Select, 6)]);

        pipeline.LinesRead([Event("SEventRound", 1)]); // the round dropped: a new scenario, whose first line this is

        Assert.True(pipeline.TryGetReviewInput(out var next));
        Assert.Equal((2, 1), (next!.Scenario, next.Lines.Count));

        pipeline.FileOpened("journal-2.ndjson");
        Assert.False(pipeline.TryGetReviewInput(out _));
    }

    [Fact]
    public void The_input_of_a_review_is_a_copy_that_later_lines_do_not_change()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1)]);
        Assert.True(pipeline.TryGetReviewInput(out var input));

        pipeline.LinesRead([Event("SEventRound", 1)]);

        Assert.Single(input!.Lines);
    }

    [Fact]
    public void The_state_carries_the_review_the_pipeline_holds_for_the_scenario()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([LiveLine("ActionSelection")]);
        pipeline.Review.SetPending("journal-1.ndjson", 1, 4);

        pipeline.MarkDirty();
        Assert.True(pipeline.TryBuildState(out var state, out _));

        // The test rules folder is missing, so the tile says why it has nothing; the pending count only shows once the rules are there.
        Assert.Equal(RulesState.Missing.ToUnavailableWire(), state!.Tiles.Review.Availability);
    }

    [Fact]
    public void Starts_with_no_file_and_no_lines()
    {
        var status = Create().Status;

        Assert.Equal((null, 0L, 0L, null), (status.File, status.Lines, status.BadLines, status.LagMs));
    }

    [Fact]
    public void Counts_lines_bad_lines_and_dropped_lines_for_the_open_file()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead([Phase(Select, 1), "garbage", "{broken", Event("SEventRound", 1)]);
        pipeline.LinesDropped(2);

        var status = pipeline.Status;
        Assert.Equal(("journal-1.ndjson", 6L, 4L), (status.File, status.Lines, status.BadLines));
    }

    [Fact]
    public void Starts_the_counts_again_when_another_file_opens()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1), "garbage"]);

        pipeline.FileOpened("journal-2.ndjson");

        Assert.Equal(("journal-2.ndjson", 0L, 0L), (pipeline.Status.File, pipeline.Status.Lines, pipeline.Status.BadLines));
    }

    [Fact]
    public void Builds_a_state_only_when_something_changed_and_a_scenario_exists()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        Assert.False(pipeline.TryBuildState(out _, out _)); // no lines yet

        pipeline.LinesRead([Phase(Select, 3)]);
        Assert.True(pipeline.TryBuildState(out var state, out _));
        Assert.Equal((1, 3), (state!.Scenario.Segment, state.Scenario.Round));
        Assert.False(pipeline.TryBuildState(out _, out _)); // nothing new

        pipeline.LinesRead([Phase("Action", 3)]);
        Assert.True(pipeline.TryBuildState(out state, out _));
        Assert.Equal("Action", state!.Scenario.Phase);

        pipeline.MarkDirty();
        Assert.True(pipeline.TryBuildState(out _, out _));
    }

    [Fact]
    public void Writes_a_scenarios_file_when_the_next_scenario_starts()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead([Phase(Select, 5), Event("SEventRound", 5), Phase(Select, 6)]);
        Assert.Empty(Dumps());

        pipeline.LinesRead([Event("SEventRound", 1)]); // the round dropped: a new scenario
        Assert.Equal(["journal-1-s1.json"], Dumps());
    }

    [Fact]
    public void Writes_the_open_scenario_when_a_new_journal_opens_and_when_the_host_completes()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 2)]);

        pipeline.FileOpened("journal-2.ndjson");
        Assert.Equal(["journal-1-s1.json"], Dumps());

        pipeline.LinesRead([Phase(Select, 4)]);
        pipeline.Complete();
        Assert.Equal(["journal-1-s1.json", "journal-2-s1.json"], Dumps());
    }

    [Fact]
    public void Numbers_scenarios_again_for_each_journal_file()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 5), Phase(Select, 6), Event("SEventRound", 1)]);
        pipeline.FileOpened("journal-2.ndjson");
        pipeline.LinesRead([Phase(Select, 1)]);
        pipeline.Complete();

        Assert.Equal(["journal-1-s1.json", "journal-1-s2.json", "journal-2-s1.json"], Dumps());
    }

    [Fact]
    public void Writes_a_finished_scenario_at_once_but_only_once_until_it_ends()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead([Phase(Select, 4), Event("SEventActorFinishedScenario", 4)]);
        Assert.Equal(["journal-1-s1.json"], Dumps());

        File.Delete(Path.Combine(_sessions, "journal-1-s1.json"));
        pipeline.LinesRead([Event("SEventRound", 4)]);
        Assert.Empty(Dumps()); // not rewritten for every later line

        pipeline.Complete();
        Assert.Equal(["journal-1-s1.json"], Dumps()); // but the final state is
    }

    [Fact]
    public async Task Holds_files_back_while_the_rules_load_and_writes_them_when_they_settle()
    {
        var pipeline = Create(rulesReady: false);
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 5), Phase(Select, 6), Event("SEventRound", 1)]);
        Assert.Empty(Dumps());

        await _rules.LoadAsync(Path.Combine(_sessions, "no-export"), RulesHolder.DefaultLoad("campaign"), TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(["journal-1-s1.json"], Dumps());
        Assert.True(pipeline.TryBuildState(out _, out _)); // and the tiles are redrawn with names
    }

    [Fact]
    public void Writes_held_files_at_completion_even_if_the_rules_never_settled()
    {
        var pipeline = Create(rulesReady: false);
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 5), Phase(Select, 6), Event("SEventRound", 1)]);

        pipeline.Complete();

        Assert.Equal(["journal-1-s1.json", "journal-1-s2.json"], Dumps());
    }

    [Fact]
    public void Writes_a_held_scenario_only_once_when_it_was_held_twice()
    {
        var pipeline = Create(rulesReady: false);
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 4), Event("SEventActorFinishedScenario", 4)]); // held as finished
        pipeline.LinesRead([Phase(Select, 4)]); // starts the next scenario, so it's held again as closed

        pipeline.Complete();

        Assert.Equal(["journal-1-s1.json", "journal-1-s2.json"], Dumps());
    }

    [Fact]
    public void Uses_the_rules_state_in_the_dump()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 2)]);
        pipeline.Complete();

        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(_sessions, "journal-1-s1.json")));
        Assert.Equal("no-live", json.RootElement.GetProperty("tiles").GetProperty("deck").GetProperty("availability").GetString());
    }

    [Fact]
    public void Measures_lag_from_the_oldest_new_line_stamped_by_the_plugin()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1, t: 9_400), Event("SEventRound", 1, t: 9_900), Event("SEventRound", 1)]);

        Assert.True(pipeline.TryBuildState(out _, out var lag));
        Assert.Equal(600, lag);
        Assert.Equal(600, pipeline.Status.LagMs);

        _time.Advance(TimeSpan.FromMilliseconds(500));
        pipeline.LinesRead([Event("SEventRound", 1, t: 10_450)]);
        Assert.True(pipeline.TryBuildState(out _, out lag));
        Assert.Equal(50, lag);
    }

    [Fact]
    public void Has_no_lag_for_lines_without_a_timestamp()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1)]);

        Assert.True(pipeline.TryBuildState(out _, out var lag));
        Assert.Null(lag);
        Assert.Null(pipeline.Status.LagMs);
    }

    [Fact]
    public void Never_reports_a_negative_lag_when_the_clocks_disagree()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");
        pipeline.LinesRead([Phase(Select, 1, t: 12_000)]);

        Assert.True(pipeline.TryBuildState(out _, out var lag));
        Assert.Equal(0, lag);
    }

    [Fact]
    public void Does_not_count_unknown_kinds_or_blank_lines_as_bad()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead(["{\"v\":1,\"kind\":\"heartbeat\",\"t\":1}", "   ", Phase(Select, 1)]);

        Assert.Equal((3L, 0L), (pipeline.Status.Lines, pipeline.Status.BadLines));
    }

    [Fact]
    public void Ignores_a_journal_that_only_has_its_start_line_so_a_launch_without_a_scenario_leaves_nothing_behind()
    {
        var pipeline = Create();
        pipeline.FileOpened("journal-1.ndjson");

        pipeline.LinesRead(["{\"v\":1,\"kind\":\"start\",\"plugin\":\"0.2.0\",\"t\":1}"]);
        pipeline.Complete();

        Assert.False(pipeline.TryBuildState(out _, out _));
        Assert.Empty(Dumps());
    }

    [Fact]
    public void Needs_a_file_before_lines()
    {
        Assert.Throws<InvalidOperationException>(() => Create().LinesRead([Phase(Select, 1)]));
    }
}
