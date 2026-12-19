using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// What plugin 0.4.0 adds to the journal (docs/phase-4-plan.md §4c) as the engine reads it: the <c>scenario</c> line and the key it gives a
/// segment, what a live line says was shared and whose each character is, and the moves, pushes and condition names of events. Every field
/// is optional, so a journal from before 0.4.0 reads as it always did.
/// </summary>
public sealed class ScenarioAndSharingReaderTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";
    private const string ScenarioStart = "StartScenarioEffects";

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent Start() => Line("{\"v\":1,\"kind\":\"start\"}");

    private static JournalEvent Phase(string name, int round) => Line($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round}}}");

    private static JournalEvent Scenario(string campaign, string scenario, int level = 3) =>
        Line($"{{\"v\":1,\"kind\":\"scenario\",\"campaign\":\"{campaign}\",\"mode\":\"Campaign\",\"difficulty\":\"Normal\",\"scenario\":\"{scenario}\",\"level\":{level},\"online\":false}}");

    private static JournalEvent EventWith(string members) =>
        Line("{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAbilityMove\",\"Round\":2," + members + "}}");

    private static (ScenarioSegmenter Segmenter, List<ScenarioSegment> Closed) Feed(params JournalEvent[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        var closed = new List<ScenarioSegment>();
        foreach (var line in lines)
        {
            if (segmenter.Add(line) is { } done)
                closed.Add(done);
        }
        return (segmenter, closed);
    }

    // The scenario line and its key.

    [Fact]
    public void A_scenario_line_is_read_with_every_field()
    {
        var line = Scenario("abc123", "Scenario_7");

        Assert.Equal((JournalKind.Scenario, -1), (line.Kind, line.Round));
        Assert.Equal(new ScenarioKey("abc123", "Campaign", "Normal", "Scenario_7", 3, false), ScenarioKey.From(line));
    }

    [Fact]
    public void A_scenario_line_without_fields_has_a_key_of_nothing()
    {
        Assert.Equal(new ScenarioKey(null, null, null, null, null, null), ScenarioKey.From(Line("{\"v\":1,\"kind\":\"scenario\"}")));
    }

    [Fact]
    public void An_empty_text_or_a_field_of_the_wrong_type_is_left_out_of_the_key()
    {
        var line = Line("{\"v\":1,\"kind\":\"scenario\",\"campaign\":\"\",\"scenario\":5,\"level\":\"3\",\"online\":\"yes\"}");

        Assert.Equal(new ScenarioKey(null, null, null, null, null, null), ScenarioKey.From(line));
    }

    [Fact]
    public void Only_a_scenario_line_gives_a_key()
    {
        Assert.Throws<ArgumentException>(() => ScenarioKey.From(Phase(Select, 1)));
    }

    // The segment that holds it.

    [Fact]
    public void Each_scenario_gets_the_key_its_own_line_gave()
    {
        var (segmenter, closed) = Feed(
            Start(), Scenario("abc123", "S1"), Phase(Select, 1),
            Phase(ScenarioStart, 1), Scenario("abc123", "S2"), Phase(Select, 1));

        Assert.Equal("S1", Assert.Single(closed).Scenario!.ScenarioId);
        Assert.Equal("S2", segmenter.Current!.Scenario!.ScenarioId);
        Assert.Equal("abc123", segmenter.Current.Scenario.Campaign);
    }

    [Fact]
    public void The_latest_scenario_line_of_a_segment_wins()
    {
        var (segmenter, _) = Feed(Start(), Scenario("abc123", "S1"), Scenario("abc123", "S1again", level: 4));

        Assert.Equal(("S1again", 4), (segmenter.Current!.Scenario!.ScenarioId, segmenter.Current.Scenario.Level));
    }

    [Fact]
    public void A_journal_from_before_the_line_has_no_key()
    {
        var (segmenter, _) = Feed(Start(), Phase(Select, 1));

        Assert.Null(segmenter.Current!.Scenario);
    }

    [Fact]
    public void A_scenario_line_neither_starts_a_scenario_nor_moves_the_round()
    {
        var (segmenter, closed) = Feed(Start(), Phase(Select, 3), Scenario("abc123", "S1"));

        Assert.Empty(closed);
        Assert.Equal(3, segmenter.Current!.Round);
    }

    // What a live line says was shared, and whose each character is.

    private static LiveState Live(string sharing, string players) =>
        LiveState.From(Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"StartTurn\",\"round\":2{sharing},\"players\":[{players}]}}"));

    private const string Listed = "\"modifierDeck\":{\"available\":{\"AMC_P1\":5},\"discarded\":{}}";

    [Fact]
    public void Reads_what_was_shared_and_whose_each_character_is()
    {
        var live = Live(",\"sharing\":\"all\"", $"{{\"class\":\"AxeID\",\"yours\":true,{Listed}}},{{\"class\":\"BearID\",\"yours\":false,{Listed}}}");

        Assert.Equal("all", live.Sharing);
        Assert.True(live.AllHandsShared);
        Assert.Equal([true, false], live.Players.Select(player => player.Yours));
    }

    [Fact]
    public void A_line_from_before_the_fields_leaves_them_unknown_and_goes_by_the_cards()
    {
        var live = Live("", $"{{\"class\":\"AxeID\",{Listed}}},{{\"class\":\"BearID\",\"handCount\":4}}");

        Assert.Null(live.Sharing);
        Assert.False(live.AllHandsShared);
        Assert.All(live.Players, player => Assert.Null(player.Yours));
        Assert.Equal([true, false], live.Players.Select(player => player.IsMine));
    }

    [Theory]
    [InlineData(",\"sharing\":\"everyone\"")]
    [InlineData(",\"sharing\":5")]
    [InlineData(",\"sharing\":null")]
    public void A_word_that_is_not_a_mode_is_not_read(string sharing)
    {
        var live = Live(sharing, "{\"class\":\"AxeID\"}");

        Assert.Null(live.Sharing);
        Assert.False(live.AllHandsShared);
    }

    [Theory]
    [InlineData("yours")]
    [InlineData("none")]
    public void The_other_modes_do_not_share_every_hand(string sharing)
    {
        var live = Live($",\"sharing\":\"{sharing}\"", "{\"class\":\"AxeID\"}");

        Assert.Equal(sharing, live.Sharing);
        Assert.False(live.AllHandsShared);
    }

    [Fact]
    public void A_line_that_says_whose_character_it_is_outranks_whether_its_cards_are_listed()
    {
        var live = Live(",\"sharing\":\"all\"", $"{{\"class\":\"AllyID\",\"yours\":false,{Listed}}},{{\"class\":\"AxeID\",\"yours\":true,\"handCount\":4}}");

        Assert.False(live.Players[0].CardsHidden);
        Assert.False(live.Players[0].IsMine);
        Assert.True(live.Players[1].CardsHidden);
        Assert.True(live.Players[1].IsMine);
    }

    // The moves, pushes and conditions of events.

    [Fact]
    public void Reads_a_hex_written_as_x_and_y()
    {
        var move = EventWith("\"MovedFromPoint\":[2,5],\"MovedToPoint\":[4,5]");

        Assert.Equal((2, 5), move.Hex("MovedFromPoint")!.Value);
        Assert.Equal((4, 5), move.Hex("MovedToPoint")!.Value);
    }

    [Theory]
    [InlineData("\"MovedFromPoint\":[1]")]
    [InlineData("\"MovedFromPoint\":[1,\"a\"]")]
    [InlineData("\"MovedFromPoint\":[1,2,3]")]
    [InlineData("\"MovedFromPoint\":\"x\"")]
    [InlineData("\"Other\":[1,2]")]
    public void A_hex_of_the_wrong_shape_or_a_missing_one_is_null(string members)
    {
        Assert.Null(EventWith(members).Hex("MovedFromPoint"));
    }

    [Fact]
    public void Reads_the_text_items_of_a_list_and_skips_the_rest()
    {
        var line = EventWith("\"NegativeConditions\":[\"Poison\",\"Wound\",5,null]");

        Assert.Equal(["Poison", "Wound"], line.Strings("NegativeConditions"));
    }

    [Theory]
    [InlineData("\"Other\":[\"Poison\"]")]
    [InlineData("\"NegativeConditions\":\"Poison\"")]
    [InlineData("\"NegativeConditions\":[]")]
    public void A_list_that_is_missing_or_not_a_list_has_no_items(string members)
    {
        Assert.Empty(EventWith(members).Strings("NegativeConditions"));
    }

    [Fact]
    public void Reads_the_figures_a_push_moved_and_skips_an_item_of_another_shape()
    {
        var line = EventWith("\"ActorsDistanceMoved\":[[1,[3,3],[4,3]],[2,null,[6,3]],[3,[1,1]],\"x\",[\"a\",null,null]]");

        Assert.Equal(
            [new PushedFigure(1, (3, 3), (4, 3)), new PushedFigure(2, null, (6, 3))],
            line.Pushes("ActorsDistanceMoved"));
    }

    [Fact]
    public void A_push_that_is_missing_has_no_figures()
    {
        Assert.Empty(EventWith("\"Other\":1").Pushes("ActorsDistanceMoved"));
    }
}
