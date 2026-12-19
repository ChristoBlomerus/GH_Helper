using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

public sealed class JournalReaderTests
{
    [Fact]
    public void Reads_events_phases_and_the_start_line()
    {
        var result = JournalReader.Read(
        [
            "{\"v\":1,\"kind\":\"start\",\"plugin\":\"0.1.0\"}",
            "{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":2}",
            "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventRound\",\"Round\":2,\"MonsterCount\":1,\"Name\":\"x\",\"Flag\":true}}",
        ]);

        Assert.Empty(result.BadLines);
        Assert.Equal(new[] { JournalKind.Start, JournalKind.Phase, JournalKind.Event }, result.Events.Select(e => e.Kind));
        var phase = result.Events[1];
        Assert.Equal(("Action", 2), (phase.Phase, phase.Round));
        var round = result.Events[2];
        Assert.Equal(("SEventRound", 2), (round.Type, round.Round));
        Assert.Equal(1, round.Int("MonsterCount"));
        Assert.Equal("x", round.Str("Name"));
        Assert.True(round.Bool("Flag"));
        Assert.Equal(0, round.Int("Missing"));
        Assert.Null(round.Str("Missing"));
    }

    [Fact]
    public void Reports_bad_lines_by_number_and_keeps_going()
    {
        var result = JournalReader.Read(["{\"v\":1,\"kind\":\"start\"}", "{not json", "", "[1,2]", "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventRound\",\"Round\":1}}"]);

        Assert.Equal(2, result.Events.Length);
        Assert.Equal(new[] { 2, 4 }, result.BadLines);
    }

    [Fact]
    public void Skips_unknown_kinds()
    {
        var result = JournalReader.Read(["{\"v\":1,\"kind\":\"future\"}"]);

        Assert.Empty(result.Events);
        Assert.Empty(result.BadLines);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"kind\":5}")]
    [InlineData("{\"x\":1}")]
    public void Reports_lines_with_a_missing_or_non_text_kind_as_bad(string line)
    {
        var result = JournalReader.Read([line]);

        Assert.Empty(result.Events);
        Assert.Equal(new[] { 1 }, result.BadLines);
    }

    [Fact]
    public void Reports_a_line_with_a_lone_surrogate_as_bad_instead_of_throwing()
    {
        var result = JournalReader.Read(["{\"kind\":\"event\",\"data\":{\"Name\":\"\uD800\"}}"]);

        Assert.Equal(new[] { 1 }, result.BadLines);
    }

    [Fact]
    public void Treats_numbers_that_are_not_whole_as_zero()
    {
        var round = JournalReader.Read(["{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"T\",\"Ratio\":1.5,\"Big\":99999999999,\"Text\":\"7\"}}"]).Events.Single();

        Assert.Equal(0, round.Int("Ratio"));
        Assert.Equal(0, round.Int("Big"));
        Assert.Equal(0, round.Int("Text"));
    }

    [Fact]
    public void Rejects_a_null_sequence() =>
        Assert.Throws<ArgumentNullException>(() => JournalReader.Read(null!));

    [Fact]
    public void Reads_a_live_line_with_its_whole_body_so_the_actors_can_be_read_later()
    {
        var live = JournalReader.Read(["{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":4,\"players\":[{\"class\":\"AxeID\",\"health\":7}]}"]).Events.Single();

        Assert.Equal((JournalKind.Live, "Action", 4), (live.Kind, live.Phase, live.Round));
        Assert.Equal("AxeID", live.Data.GetProperty("players")[0].GetProperty("class").GetString());
    }

    [Fact]
    public void Reads_a_map_line_with_its_whole_body_so_the_board_can_be_read_later()
    {
        var map = JournalReader.Read(["{\"v\":1,\"kind\":\"map\",\"round\":3,\"width\":17,\"height\":18,\"houseRules\":\"None\",\"hexes\":[[2,11,9,0,-1]],\"props\":[[4,9,\"Door\"]]}"]).Events.Single();

        Assert.Equal((JournalKind.Map, 3), (map.Kind, map.Round));
        Assert.Equal(17, map.Int("width"));
        Assert.Equal("Door", map.Data.GetProperty("props")[0][2].GetString());
    }

    [Fact]
    public void Reads_a_result_line_with_its_outcome_and_round()
    {
        var result = JournalReader.Read(["{\"v\":1,\"kind\":\"result\",\"result\":\"lose\",\"round\":9,\"t\":1763546400123}"]).Events.Single();

        Assert.Equal((JournalKind.Result, 9, "lose", 1763546400123), (result.Kind, result.Round, result.Str("result"), result.Time));
    }

    [Fact]
    public void Reads_a_snapshot_line_for_its_round_and_scenario_level_only()
    {
        var snapshot = JournalReader.Read(["{\"v\":1,\"kind\":\"snapshot\",\"phase\":\"StartTurn\",\"round\":3,\"level\":6,\"players\":[]}"]).Events.Single();

        Assert.Equal((JournalKind.Snapshot, "StartTurn", 3, 6), (snapshot.Kind, snapshot.Phase, snapshot.Round, snapshot.ScenarioLevel));
        Assert.Equal(System.Text.Json.JsonValueKind.Undefined, snapshot.Data.ValueKind); // big, and nothing else of it is read
    }

    [Theory]
    [InlineData("{\"v\":1,\"kind\":\"snapshot\",\"phase\":\"StartTurn\",\"round\":3}")]
    [InlineData("{\"v\":1,\"kind\":\"snapshot\",\"phase\":\"StartTurn\",\"round\":3,\"level\":-1}")] // the plugin couldn't tell
    public void A_snapshot_line_that_does_not_say_the_scenario_level_has_none(string line)
    {
        Assert.Null(JournalReader.Read([line]).Events.Single().ScenarioLevel);
    }

    [Theory]
    [InlineData("{\"v\":1,\"kind\":\"start\",\"t\":1763500000123}")]
    [InlineData("{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":1,\"t\":1763500000123}")]
    [InlineData("{\"v\":1,\"kind\":\"event\",\"t\":1763500000123,\"data\":{\"$type\":\"SEventRound\",\"Round\":1}}")]
    [InlineData("{\"v\":1,\"kind\":\"live\",\"t\":1763500000123,\"phase\":\"Action\",\"round\":1}")]
    public void Reads_the_plugins_timestamp_in_milliseconds_on_every_kind(string line)
    {
        Assert.Equal(1763500000123L, JournalReader.Read([line]).Events.Single().Time);
    }

    [Theory]
    [InlineData("{\"v\":1,\"kind\":\"start\"}")]
    [InlineData("{\"v\":1,\"kind\":\"start\",\"t\":\"soon\"}")]
    [InlineData("{\"v\":1,\"kind\":\"start\",\"t\":1.5}")]
    public void Has_no_time_when_the_timestamp_is_missing_or_not_a_whole_number(string line)
    {
        Assert.Null(JournalReader.Read([line]).Events.Single().Time);
    }

    [Fact]
    public void Parses_one_line_at_a_time_the_way_the_host_follows_a_growing_file()
    {
        Assert.True(JournalReader.TryParseLine("{\"v\":1,\"kind\":\"phase\",\"phase\":\"Action\",\"round\":2}", out var phase));
        Assert.Equal("Action", phase?.Phase);

        Assert.True(JournalReader.TryParseLine("   ", out var blank));
        Assert.Null(blank);

        Assert.True(JournalReader.TryParseLine("{\"v\":1,\"kind\":\"future\"}", out var unknown));
        Assert.Null(unknown);

        Assert.False(JournalReader.TryParseLine("{\"v\":1,\"kind\":\"ev", out var cutOff));
        Assert.Null(cutOff);
    }
}
