using GhCoach.Host;

namespace GhCoach.Host.Tests;

/// <summary><c>GhCoach.Host outlook</c> prints the win chance per round of a recorded journal (docs/phase-2-m5-plan.md §3.5).</summary>
public sealed class OutlookCommandTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-outlook-" + Guid.NewGuid().ToString("N"));

    public OutlookCommandTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static (int Code, string Output, string Error) Run(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = OutlookCommand.Run(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Theory]
    [InlineData]
    [InlineData("--journal", "x.ndjson")]
    [InlineData("--rules", "folder")]
    [InlineData("--journal", "x.ndjson", "--rules")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--list", "3")]
    [InlineData("--journal", "x.ndjson", "--rules", "folder", "--ruleset", "frosthaven")]
    [InlineData("journal", "x.ndjson", "rules", "folder")]
    public void Wrong_arguments_print_the_usage_and_exit_with_two(params string[] args)
    {
        var (code, output, error) = Run(args);

        Assert.Equal(2, code);
        Assert.Contains("Usage: GhCoach.Host outlook", error);
        Assert.Equal("", output);
    }

    [Fact]
    public void A_journal_that_does_not_exist_is_a_runtime_error_not_a_crash()
    {
        var (code, _, error) = Run("--journal", Path.Combine(_directory, "missing.ndjson"), "--rules", _directory);

        Assert.Equal(1, code);
        Assert.Contains("outlook failed", error);
    }

    [Fact]
    public void A_missing_rules_folder_is_a_runtime_error_not_a_crash()
    {
        var journal = Path.Combine(_directory, "journal.ndjson");
        File.WriteAllText(journal, "{\"v\":1,\"kind\":\"start\"}\n");

        var (code, _, error) = Run("--journal", journal, "--rules", Path.Combine(_directory, "no-such-export"));

        Assert.Equal(1, code);
        Assert.Contains("outlook failed", error);
    }
}
