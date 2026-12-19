using GhCoach.Host;

namespace GhCoach.Host.Tests;

/// <summary><c>GhCoach.Host advise</c> prints the top turns for a recorded round (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class AdviseCommandTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-advise-" + Guid.NewGuid().ToString("N"));

    public AdviseCommandTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = AdviseCommand.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Theory]
    [InlineData]
    [InlineData("--journal", "x.ndjson", "--rules", "folder")]
    [InlineData("--journal", "x.ndjson", "--round", "3")]
    [InlineData("--rules", "folder", "--round", "3")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "three")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "0")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "3", "--top", "0")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "3", "--ruleset", "frosthaven")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "3", "--list", "3")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--round", "3", "--greedy", "yes")]
    [InlineData("journal", "x.ndjson", "rules", "folder", "round", "3")]
    public void Wrong_arguments_print_the_usage_and_exit_with_two(params string[] args)
    {
        var (code, output, error) = Run(args);

        Assert.Equal(2, code);
        Assert.Contains("Usage: GhCoach.Host advise", error);
        Assert.Equal("", output);
    }

    [Fact]
    public void A_journal_that_does_not_exist_is_a_runtime_error_not_a_crash()
    {
        var (code, _, error) = Run("--journal", Path.Combine(_directory, "missing.ndjson"), "--rules", _directory, "--round", "3");

        Assert.Equal(1, code);
        Assert.Contains("advise failed", error);
    }

    [Fact]
    public void A_missing_rules_folder_is_a_runtime_error_not_a_crash()
    {
        var journal = Path.Combine(_directory, "journal.ndjson");
        File.WriteAllText(journal, "{\"v\":1,\"kind\":\"start\"}\n");

        var (code, _, error) = Run("--journal", journal, "--rules", Path.Combine(_directory, "no-such-export"), "--round", "3");

        Assert.Equal(1, code);
        Assert.Contains("advise failed", error);
    }

    [Fact]
    public void A_round_nobody_played_in_says_so()
    {
        var journal = Path.Combine(_directory, "journal.ndjson");
        File.WriteAllText(journal, "{\"v\":1,\"kind\":\"start\"}\n");

        var (code, output, _) = Run("--journal", journal, "--rules", _directory, "--round", "3");

        Assert.Equal(0, code);
        Assert.Contains("no turns", output);
        Assert.DoesNotContain("greedy", output);
    }

    [Fact]
    public void The_greedy_baseline_is_asked_for_with_a_flag_and_the_output_says_it_ranked_the_turns()
    {
        var journal = Path.Combine(_directory, "journal.ndjson");
        File.WriteAllText(journal, "{\"v\":1,\"kind\":\"start\"}\n");

        var (code, output, _) = Run("--journal", journal, "--rules", _directory, "--round", "3", "--greedy");

        Assert.Equal(0, code);
        Assert.Contains("ranked by the greedy baseline", output);
    }

    [Fact]
    public void The_flag_may_come_anywhere_among_the_options()
    {
        var journal = Path.Combine(_directory, "journal.ndjson");
        File.WriteAllText(journal, "{\"v\":1,\"kind\":\"start\"}\n");

        var (code, output, _) = Run("--greedy", "--journal", journal, "--rules", _directory, "--round", "3");

        Assert.Equal(0, code);
        Assert.Contains("ranked by the greedy baseline", output);
    }

    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":4,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1]],"props":[]}""";

    private static string Live(string phase, int round, params string[] players) =>
        $$"""{"v":1,"kind":"live","phase":"{{phase}}","round":{{round}},"players":[{{string.Join(",", players)}}],"monsters":[],"heroSummons":[]}""";

    private static string Player(string classId, string hand, string chosen = "", bool resting = false) =>
        $$"""{"class":"{{classId}}","tile":[0,0],"conditions":[],"longResting":{{(resting ? "true" : "false")}},"hand":[{{hand}}],"round":[{{chosen}}]}""";

    /// <summary>Round 1: the axe takes cards 1 and 2 from four, the bow rests.</summary>
    private string SelectionJournal()
    {
        var path = Path.Combine(_directory, "selection.ndjson");
        File.WriteAllLines(
            path,
            [
                Corridor,
                Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3,4"), Player("BowID", "5,6,7")),
                Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "3,4", "1,2"), Player("BowID", "5,6,7", "", resting: true)),
            ]);
        return path;
    }

    [Fact]
    public void The_cards_chosen_in_a_round_are_advised_with_a_flag_and_whoever_rested_is_named()
    {
        var (code, output, _) = Run("--select", "--journal", SelectionJournal(), "--rules", _directory, "--round", "1");

        Assert.Equal(0, code);
        Assert.Contains("round 1 card selection, AxeID", output);
        Assert.Contains("no advice: card 1 is not in the rules", output); // the rules folder is empty
        Assert.Contains("round 1 card selection, BowID: rested", output);
    }

    [Fact]
    public void A_round_in_which_no_cards_were_chosen_says_so()
    {
        var (code, output, _) = Run("--select", "--journal", SelectionJournal(), "--rules", _directory, "--round", "3");

        Assert.Equal(0, code);
        Assert.Contains("no card selection recorded in round 3", output);
    }

    [Fact]
    public void One_character_can_be_asked_for_with_the_actor_option()
    {
        var (code, output, _) = Run("--select", "--actor", "AxeID", "--journal", SelectionJournal(), "--rules", _directory, "--round", "1");

        Assert.Equal(0, code);
        Assert.Contains("AxeID", output);
        Assert.DoesNotContain("BowID", output);
    }

    [Fact]
    public void The_party_plan_of_a_card_choice_is_asked_for_with_a_flag()
    {
        var (code, output, _) = Run("--select", "--plan", "--journal", SelectionJournal(), "--rules", _directory, "--round", "1");

        Assert.Equal(0, code);
        Assert.Contains("round 1 card selection, AxeID", output);
        // With an empty rules folder nobody has advice, so there is nothing to plan.
        Assert.Contains("round 1, no party plan", output);
    }

    [Theory]
    [InlineData("--plan")]
    [InlineData("--select", "--plan", "--actor", "AxeID")]
    public void A_party_plan_is_a_card_choices_and_every_characters(params string[] flags)
    {
        var (code, output, error) = Run([.. flags, "--journal", SelectionJournal(), "--rules", _directory, "--round", "1"]);

        Assert.Equal(2, code);
        Assert.Contains("Usage: GhCoach.Host advise", error);
        Assert.Equal("", output);
    }

    [Fact]
    public void The_greedy_baseline_does_not_apply_to_card_selection()
    {
        var (code, output, error) = Run("--select", "--greedy", "--journal", SelectionJournal(), "--rules", _directory, "--round", "1");

        Assert.Equal(2, code);
        Assert.Contains("Usage: GhCoach.Host advise", error);
        Assert.Equal("", output);
    }
}
