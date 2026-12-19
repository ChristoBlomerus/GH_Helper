using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The <c>scenario</c> line (docs/phase-4-plan.md §4c, decision 5): the campaign's key and the scenario's ID, so a record can be kept per
/// campaign. The campaign key names no one; the party's own name, a member's name and the owner never reach the line.
/// </summary>
public sealed class ScenarioLineTests
{
    private enum FakeMode { Campaign, Guildmaster }

    private enum FakeDifficulty { Easy, Normal, Hard }

    private sealed class FakeScenarioState
    {
        public string ID { get; set; } = "Scenario_7";
        public int Level { get; set; } = 3;
    }

    private sealed class FakeAdventure
    {
        public string RunSessionID { get; set; } = "d41d8cd98f00b204e9800998ecf8427e";
        public FakeMode GameMode { get; set; } = FakeMode.Campaign;
        public FakeDifficulty Difficulty { get; set; } = FakeDifficulty.Normal;

        // Personal: these must never be written.
        public string PartyName { get; set; } = "Jane's Heroes";
        public string Name { get; set; } = "Jane";
        public string Owner { get; set; } = "jane@example.com";
        public string PartySaveName { get; set; } = "Jane Save 3";
    }

    private static JsonElement Line(object? scenarioState, object? adventure, bool? isOnline) =>
        JsonDocument.Parse(ScenarioLine.ToJson(scenarioState, adventure, isOnline)!).RootElement;

    [Fact]
    public void Writes_every_field_it_can_read()
    {
        var line = Line(new FakeScenarioState(), new FakeAdventure(), false);

        Assert.Equal("scenario", line.GetProperty("kind").GetString());
        Assert.Equal(1, line.GetProperty("v").GetInt32());
        Assert.Equal("d41d8cd98f00b204e9800998ecf8427e", line.GetProperty("campaign").GetString());
        Assert.Equal("Campaign", line.GetProperty("mode").GetString());
        Assert.Equal("Normal", line.GetProperty("difficulty").GetString());
        Assert.Equal("Scenario_7", line.GetProperty("scenario").GetString());
        Assert.Equal(3, line.GetProperty("level").GetInt32());
        Assert.False(line.GetProperty("online").GetBoolean());
    }

    [Fact]
    public void Writes_online_as_true_in_co_op()
    {
        Assert.True(Line(new FakeScenarioState(), new FakeAdventure(), true).GetProperty("online").GetBoolean());
    }

    [Fact]
    public void Never_writes_the_partys_name_a_name_or_the_owner()
    {
        var json = ScenarioLine.ToJson(new FakeScenarioState(), new FakeAdventure(), false)!;

        Assert.DoesNotContain("Jane", json);
        Assert.DoesNotContain("example.com", json);
        Assert.DoesNotContain("PartyName", json);
        Assert.DoesNotContain("Owner", json);
    }

    [Fact]
    public void Leaves_out_a_member_that_cant_be_read()
    {
        var line = Line(new object(), new { RunSessionID = "abc" }, null);

        Assert.Equal("abc", line.GetProperty("campaign").GetString());
        foreach (var missing in new[] { "mode", "difficulty", "scenario", "level", "online" })
            Assert.False(line.TryGetProperty(missing, out _), missing);
    }

    [Fact]
    public void Leaves_out_an_empty_campaign_key_and_a_negative_level()
    {
        var line = Line(new FakeScenarioState { Level = -1 }, new FakeAdventure { RunSessionID = "" }, false);

        Assert.False(line.TryGetProperty("campaign", out _));
        Assert.False(line.TryGetProperty("level", out _));
        Assert.Equal("Scenario_7", line.GetProperty("scenario").GetString());
    }

    [Fact]
    public void Writes_the_scenario_alone_when_no_campaign_is_open()
    {
        var line = Line(new FakeScenarioState(), null, null);

        Assert.Equal("Scenario_7", line.GetProperty("scenario").GetString());
        Assert.False(line.TryGetProperty("campaign", out _));
    }

    [Fact]
    public void Writes_nothing_when_none_of_it_can_be_read() =>
        Assert.Null(ScenarioLine.ToJson(null, null, null));

    [Fact]
    public void Reaches_the_open_campaign_through_the_save_data()
    {
        var adventure = new FakeAdventure();
        var saveData = new { Global = new { CurrentAdventureData = adventure } };

        Assert.Same(adventure, ScenarioLine.CurrentAdventure(saveData));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("no global")]
    public void No_campaign_is_open_when_a_link_in_the_chain_is_missing(string? saveData) =>
        Assert.Null(ScenarioLine.CurrentAdventure(saveData));

    [Fact]
    public void A_name_that_needs_escaping_is_written_safely()
    {
        var line = Line(new FakeScenarioState { ID = "Scen\"ario\\7" }, null, null);

        Assert.Equal("Scen\"ario\\7", line.GetProperty("scenario").GetString());
    }
}
