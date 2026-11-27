using System.Text.Json;
using GhCoach.Contracts;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The journal's start, phase and event lines carry <c>t</c>, the Unix time in milliseconds when the plugin saw them, so the host can
/// measure how far behind the game the overlay is (docs/phase-1-plan.md D8).
/// </summary>
public sealed class JournalLineTests
{
    private const long Stamp = 1_763_546_400_123;

    private static JsonElement Parse(string line)
    {
        using var document = JsonDocument.Parse(line);
        return document.RootElement.Clone();
    }

    [Fact]
    public void Start_names_the_plugin_version_and_the_time()
    {
        var line = Parse(JournalLine.Start("0.2.0", Stamp));

        Assert.Equal(1, line.GetProperty("v").GetInt32());
        Assert.Equal("start", line.GetProperty("kind").GetString());
        Assert.Equal("0.2.0", line.GetProperty("plugin").GetString());
        Assert.Equal(Stamp, line.GetProperty("t").GetInt64());
    }

    [Fact]
    public void Phase_names_the_phase_the_round_and_the_time()
    {
        var line = Parse(JournalLine.Phase("SelectAbilityCardsOrLongRest", 7, Stamp));

        Assert.Equal("phase", line.GetProperty("kind").GetString());
        Assert.Equal("SelectAbilityCardsOrLongRest", line.GetProperty("phase").GetString());
        Assert.Equal(7, line.GetProperty("round").GetInt32());
        Assert.Equal(Stamp, line.GetProperty("t").GetInt64());
    }

    [Fact]
    public void Result_names_the_outcome_the_round_and_the_time()
    {
        var line = JournalLine.Result("win", 7, 1_795_187_825_098);

        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        Assert.Equal(("result", "win", 7, 1_795_187_825_098), (root.GetProperty("kind").GetString(), root.GetProperty("result").GetString(), root.GetProperty("round").GetInt32(), root.GetProperty("t").GetInt64()));
        Assert.Equal(1, root.GetProperty("v").GetInt32());
    }

    [Theory]
    [InlineData("draw")]
    [InlineData("")]
    public void Result_accepts_only_win_or_lose(string outcome) =>
        Assert.Throws<ArgumentException>(() => JournalLine.Result(outcome, 1, 0));

    [Fact]
    public void Phase_escapes_text_that_would_break_the_json()
    {
        var line = Parse(JournalLine.Phase("odd \"name\"\\\n", -1, Stamp));

        Assert.Equal("odd \"name\"\\\n", line.GetProperty("phase").GetString());
        Assert.Equal(-1, line.GetProperty("round").GetInt32());
    }

    [Fact]
    public void Event_wraps_the_events_json_unchanged_and_adds_the_time()
    {
        const string data = "{\"$type\":\"SEventRound\",\"Round\":3,\"Nested\":{\"a\":[1,2]}}";

        var line = Parse(JournalLine.Event(data, Stamp));

        Assert.Equal("event", line.GetProperty("kind").GetString());
        Assert.Equal(Stamp, line.GetProperty("t").GetInt64());
        Assert.Equal(data, line.GetProperty("data").GetRawText());
    }

    [Fact]
    public void Writes_the_time_as_a_plain_integer_whatever_the_culture()
    {
        // Real cultures can't be built here (the runtime is globalization-invariant), so use one with a negative sign and separators JSON can't take.
        var hostile = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        hostile.NumberFormat.NegativeSign = "~";
        hostile.NumberFormat.NumberGroupSeparator = " ";
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = hostile;
        try
        {
            var line = JournalLine.Phase("Action", -1, Stamp);

            Assert.Contains("\"t\":1763546400123}", line);
            Assert.Contains("\"round\":-1,", line);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Each_line_is_a_single_line()
    {
        Assert.DoesNotContain('\n', JournalLine.Start("0.2.0", Stamp));
        Assert.DoesNotContain('\n', JournalLine.Phase("a\nb", 1, Stamp));
        Assert.DoesNotContain('\n', JournalLine.Event("{\"a\":1}", Stamp));
    }

    [Fact]
    public void Rejects_missing_text()
    {
        Assert.Throws<ArgumentNullException>(() => JournalLine.Start(null!, Stamp));
        Assert.Throws<ArgumentNullException>(() => JournalLine.Phase(null!, 1, Stamp));
        Assert.Throws<ArgumentNullException>(() => JournalLine.Event(null!, Stamp));
    }
}
