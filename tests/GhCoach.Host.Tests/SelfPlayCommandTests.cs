using GhCoach.Host;

namespace GhCoach.Host.Tests;

/// <summary><c>GhCoach.Host selfplay</c> plays the recorded room starts with each player (docs/phase-3-party-plan.md §3x, X4).</summary>
public sealed class SelfPlayCommandTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-selfplay-" + Guid.NewGuid().ToString("N"));

    public SelfPlayCommandTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = SelfPlayCommand.Run(args, output, error, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>A journal with one room: a corridor, a knight and a rat.</summary>
    private string Journals()
    {
        const string corridor = """{"v":1,"kind":"map","round":1,"width":4,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1]],"props":[]}""";
        static string Live(string phase) =>
            $$"""{"v":1,"kind":"live","phase":"{{phase}}","round":1,"players":[{"class":"KnightID","health":8,"maxHealth":8,"tile":[0,0],"conditions":[],"longResting":false,"hand":[1,2,3],"round":[]}],"monsters":[{"faction":"enemy","class":"RatID","level":1,"tile":[3,0],"conditions":[],"guid":"r","health":3,"maxHealth":3}],"heroSummons":[]}""";
        File.WriteAllLines(Path.Combine(_directory, "evening.ndjson"), [corridor, Live("SelectAbilityCardsOrLongRest"), Live("ActionSelection")]);
        return _directory;
    }

    [Theory]
    [InlineData]
    [InlineData("--rules", "folder")]
    [InlineData("--journals", "folder")]
    [InlineData("--rules", "folder", "--journals", "folder", "--seeds", "0")]
    [InlineData("--rules", "folder", "--journals", "folder", "--parallel", "many")]
    [InlineData("--rules", "folder", "--journals", "folder", "--players", "nobody")]
    [InlineData("--rules", "folder", "--journals", "folder", "--seeds")]
    [InlineData("--rules", "folder", "--journals", "folder", "--ruleset", "frosthaven")]
    public void Wrong_arguments_print_the_usage_and_exit_with_two(params string[] args)
    {
        var (code, output, error) = Run(args);

        Assert.Equal(2, code);
        Assert.Contains("Usage: GhCoach.Host selfplay", error);
        Assert.Equal("", output);
    }

    [Fact]
    public void The_room_starts_of_the_journals_are_listed_with_their_boards()
    {
        var (code, output, _) = Run("--list", "--journals", Journals(), "--rules", _directory);

        Assert.Equal(0, code);
        Assert.Contains("1 room starts", output);
        Assert.Contains("evening round 1", output);
        Assert.Contains("at (3,0)", output);
    }

    [Fact]
    public void A_folder_with_no_journal_is_a_runtime_error_not_a_crash()
    {
        var (code, _, error) = Run("--list", "--journals", Path.Combine(_directory, "nothing-here"), "--rules", _directory);

        Assert.Equal(1, code);
        Assert.Contains("selfplay failed", error);
    }

    [Fact]
    public void A_room_that_cannot_be_played_is_reported_as_broken_rather_than_ending_the_run()
    {
        // With an empty rules folder none of the cards are known.
        var (code, output, _) = Run("--journals", Journals(), "--rules", _directory, "--seeds", "1", "--parallel", "1", "--players", "greedy");

        Assert.Equal(1, code);
        Assert.Contains("1 episodes broke", output);
    }
}
