using System.Text.Json;
using GhCoach.Host.Protocol;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The per-scenario file the host leaves behind (docs/phase-1-plan.md §3.1, D6): named after the journal, written whole, never fatal.</summary>
public sealed class SessionDumperTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-session-tests", Guid.NewGuid().ToString("N"), "sessions");

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_directory)!, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Never created by the test.
        }
    }

    private static OverlayState State(int segment, string availability = "no-live") =>
        new(
            new ScenarioInfo(segment, 5, "Action", null, false),
            new TileSet(new BoardTile(false, [], [], []), new DamageTile([], 0, []), new SupportTile([]), new PaceTile([]), new DeckTile(availability, null, []), new ThreatTile("no-live", 0, 0, 1.0, []), new WinTile("no-live", 0, null, null, false, 0, [], [], null), new CardsTile("no-live", []), ReviewTile.None(), GoalTile.None(), MomentsTile.None(), RecordsTile.None(), TeamTile.None()));

    [Fact]
    public void Writes_the_scenario_and_tiles_to_a_file_named_after_the_journal_and_segment()
    {
        new SessionDumper(_directory, TextWriter.Null).Write("journal-20261119-100000-1.ndjson", State(2));

        var file = Path.Combine(_directory, "journal-20261119-100000-1-s2.json");
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("v").GetInt32());
        Assert.Equal("journal-20261119-100000-1.ndjson", root.GetProperty("journal").GetString());
        Assert.Equal(2, root.GetProperty("scenario").GetProperty("segment").GetInt32());
        Assert.Equal("no-live", root.GetProperty("tiles").GetProperty("deck").GetProperty("availability").GetString());
    }

    [Fact]
    public void Ignores_any_folder_in_the_journal_name_so_a_dump_always_lands_in_the_sessions_folder()
    {
        new SessionDumper(_directory, TextWriter.Null).Write(@"..\..\elsewhere\journal-1.ndjson", State(1));

        Assert.Equal(["journal-1-s1.json"], Directory.EnumerateFiles(_directory).Select(Path.GetFileName));
    }

    [Fact]
    public void Replaces_an_earlier_dump_of_the_same_segment_and_leaves_no_temporary_file()
    {
        var dumper = new SessionDumper(_directory, TextWriter.Null);

        dumper.Write("journal-1.ndjson", State(1, "no-live"));
        dumper.Write("journal-1.ndjson", State(1, "ok"));

        var file = Assert.Single(Directory.EnumerateFiles(_directory));
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal("ok", json.RootElement.GetProperty("tiles").GetProperty("deck").GetProperty("availability").GetString());
    }

    [Fact]
    public void Logs_and_carries_on_when_the_file_cannot_be_written()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_directory)!);
        File.WriteAllText(_directory, "a file where the sessions folder should be");
        using var log = new StringWriter();

        new SessionDumper(_directory, log).Write("journal-1.ndjson", State(1));

        Assert.Contains("journal-1-s1.json", log.ToString());
    }

    [Fact]
    public void Logs_and_carries_on_for_a_sessions_folder_name_that_cannot_exist()
    {
        using var log = new StringWriter();

        new SessionDumper("bad\0folder", log).Write("journal-1.ndjson", State(1));

        Assert.Contains("journal-1-s1.json", log.ToString());
    }

    [Fact]
    public void Gives_up_after_a_few_tries_when_the_file_is_held_open_and_leaves_no_temporary_file()
    {
        using var log = new StringWriter();
        var dumper = new SessionDumper(_directory, log);
        dumper.Write("journal-1.ndjson", State(1));
        var target = Path.Combine(_directory, "journal-1-s1.json");

        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
            dumper.Write("journal-1.ndjson", State(1, "ok"));

        Assert.Contains("journal-1-s1.json", log.ToString());
        Assert.Equal([target], Directory.EnumerateFiles(_directory));
    }

    [Fact]
    public void Rejects_missing_arguments()
    {
        var dumper = new SessionDumper(_directory, TextWriter.Null);

        Assert.Throws<ArgumentException>(() => dumper.Write(" ", State(1)));
        Assert.Throws<ArgumentNullException>(() => dumper.Write("journal-1.ndjson", null!));
    }
}
