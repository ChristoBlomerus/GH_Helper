using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The file each campaign's records are kept in (docs/phase-4-review-plan.md §4l, L1): written whole, read back, never fatal.</summary>
public sealed class RecordsStoreTests : IDisposable
{
    private const string Campaign = "campaign-key-1";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghcoach-records-tests", Guid.NewGuid().ToString("N"));

    private string Directory_ => Path.Combine(_root, "records");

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

    private static RecordAttempt Attempt(string id, string? result = "win", int damage = 10, string scenario = "S1", string? continues = null) =>
        new(id, scenario, result, 1000, new Dictionary<string, IReadOnlyDictionary<string, int>> { ["AxeID"] = new Dictionary<string, int> { ["damage"] = damage } }, continues);

    private RecordsStore Store(TextWriter? log = null) => new(Directory_, log ?? TextWriter.Null);

    [Fact]
    public void A_campaign_with_no_file_has_no_attempts()
    {
        var file = Store().Load(Campaign);

        Assert.Equal(Campaign, file.Campaign);
        Assert.Empty(file.Attempts);
    }

    [Fact]
    public void A_saved_attempt_is_there_for_another_store_reading_the_same_folder()
    {
        Store().Save(Campaign, Attempt("a#1", damage: 14));

        var attempt = Assert.Single(Store().Load(Campaign).Attempts);

        Assert.Equal(("a#1", "S1", "win", 14), (attempt.Id, attempt.ScenarioId, attempt.Result, attempt.Characters["AxeID"]["damage"]));
    }

    [Fact]
    public void Saving_an_attempt_with_an_id_that_is_there_replaces_it_and_leaves_no_temporary_file()
    {
        var store = Store();

        store.Save(Campaign, Attempt("a#1", result: null, damage: 5));
        store.Save(Campaign, Attempt("a#1", damage: 9));

        var attempt = Assert.Single(store.Load(Campaign).Attempts);
        Assert.Equal(("win", 9), (attempt.Result, attempt.Characters["AxeID"]["damage"]));
        Assert.Single(Directory.EnumerateFiles(Directory_));
    }

    [Fact]
    public void Saving_an_attempt_that_carries_on_an_unfinished_one_marks_the_unfinished_one_resumed()
    {
        var store = Store();
        store.Save(Campaign, Attempt("a#1", result: null, damage: 5));

        store.Save(Campaign, Attempt("b#1", damage: 12, continues: "a#1"));

        Assert.Equal([("a#1", "resumed"), ("b#1", "win")], store.Load(Campaign).Attempts.Select(attempt => (attempt.Id, attempt.Result)));
    }

    [Fact]
    public void A_finished_attempt_is_not_marked_resumed_by_a_later_one()
    {
        var store = Store();
        store.Save(Campaign, Attempt("a#1", result: "lose"));

        store.Save(Campaign, Attempt("b#1", continues: "a#1"));

        Assert.Equal("lose", store.Load(Campaign).Attempts.First().Result);
    }

    [Fact]
    public void Removing_attempts_drops_them_and_ignores_an_id_it_does_not_have()
    {
        var store = Store();
        store.Save(Campaign, Attempt("a#1"));
        store.Save(Campaign, Attempt("a#2"));

        store.Remove(Campaign, ["a#1", "nothing"]);

        Assert.Equal(["a#2"], Store().Load(Campaign).Attempts.Select(attempt => attempt.Id));
    }

    [Fact]
    public void Two_campaigns_have_two_files()
    {
        var store = Store();

        store.Save("first-campaign", Attempt("a#1"));
        store.Save("second-campaign", Attempt("a#2"));

        Assert.Equal(2, Directory.EnumerateFiles(Directory_).Count());
        Assert.Equal(["a#2"], Store().Load("second-campaign").Attempts.Select(attempt => attempt.Id));
    }

    [Fact]
    public void A_campaign_key_that_is_not_a_safe_file_name_still_stays_in_the_folder()
    {
        Store().Save(@"..\..\elsewhere/key:*?", Attempt("a#1"));

        var name = Path.GetFileName(Assert.Single(Directory.EnumerateFiles(Directory_)));
        Assert.StartsWith("elsewherekey-", name, StringComparison.Ordinal);
        Assert.EndsWith(".json", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Keys_that_look_alike_do_not_share_a_file()
    {
        Assert.NotEqual(RecordsStore.FileNameOf("a-b"), RecordsStore.FileNameOf("ab"));
    }

    [Fact]
    public void A_store_with_no_folder_is_off_and_writes_nothing()
    {
        var store = new RecordsStore(null, TextWriter.Null);

        store.Save(Campaign, Attempt("a#1"));

        Assert.False(store.IsOn);
        Assert.Empty(store.Load(Campaign).Attempts);
        Assert.False(Directory.Exists(Directory_));
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_set_aside_and_the_records_start_again()
    {
        Directory.CreateDirectory(Directory_);
        var path = Path.Combine(Directory_, RecordsStore.FileNameOf(Campaign));
        File.WriteAllText(path, "{ this is not json");
        using var log = new StringWriter();
        var store = Store(log);

        Assert.Empty(store.Load(Campaign).Attempts);
        store.Save(Campaign, Attempt("a#1"));

        Assert.Contains("Couldn't read the records file", log.ToString(), StringComparison.Ordinal);
        Assert.True(File.Exists(path + ".unreadable"));
        Assert.Single(Store().Load(Campaign).Attempts);
    }

    [Fact]
    public void A_file_written_for_another_version_is_set_aside_too()
    {
        Directory.CreateDirectory(Directory_);
        var path = Path.Combine(Directory_, RecordsStore.FileNameOf(Campaign));
        File.WriteAllText(path, "{\"v\":99,\"campaign\":\"" + Campaign + "\",\"attempts\":[]}");

        Assert.Empty(Store().Load(Campaign).Attempts);

        Assert.True(File.Exists(path + ".unreadable"));
    }

    [Fact]
    public void A_write_that_fails_is_logged_and_does_not_stop_anything()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Directory_, "a file where the folder should be");
        using var log = new StringWriter();

        Store(log).Save(Campaign, Attempt("a#1"));

        Assert.Contains("Couldn't write the records file", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_holds_class_ids_and_scenario_ids_and_nothing_that_names_anyone()
    {
        Store().Save(Campaign, Attempt("journal-1.ndjson#2", scenario: "scenario-7"));

        var text = File.ReadAllText(Assert.Single(Directory.EnumerateFiles(Directory_)));

        Assert.Contains("\"scenarioId\": \"scenario-7\"", text, StringComparison.Ordinal);
        Assert.Contains("\"AxeID\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"name\"", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("owner", text, StringComparison.OrdinalIgnoreCase);
    }
}
