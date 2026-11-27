using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host.Tests.Rules;

/// <summary>Loading the rules export in the background and reporting how it went (docs/phase-1-plan.md §3.1).</summary>
public sealed class RulesHolderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-rules-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Never created by the test.
        }
    }

    [Fact]
    public void Starts_out_loading()
    {
        var snapshot = new RulesHolder().Current;

        Assert.Equal((RulesState.Loading, null, 0), (snapshot.State, snapshot.Database, snapshot.Issues));
    }

    [Fact]
    public async Task Reports_a_missing_export_folder()
    {
        var changes = 0;
        var holder = new RulesHolder(() => changes++);

        await holder.LoadAsync(_directory, RulesHolder.DefaultLoad("campaign"), TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(RulesState.Missing, holder.Current.State);
        Assert.Null(holder.Current.Database);
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData("campaign")]
    [InlineData("guildmaster")]
    public async Task Loads_an_export_folder_and_counts_the_importers_issues(string ruleset)
    {
        Directory.CreateDirectory(_directory); // an empty export still loads, with the base language file reported as missing
        var holder = new RulesHolder();

        await holder.LoadAsync(_directory, RulesHolder.DefaultLoad(ruleset), TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(RulesState.Loaded, holder.Current.State);
        Assert.NotNull(holder.Current.Database);
        Assert.True(holder.Current.Issues > 0);
    }

    [Fact]
    public async Task Reports_a_failed_read_and_logs_why_without_throwing()
    {
        Directory.CreateDirectory(_directory);
        using var log = new StringWriter();
        var changes = 0;
        var holder = new RulesHolder(() => changes++);

        await holder.LoadAsync(_directory, _ => throw new IOException("share went away"), log, TestContext.Current.CancellationToken);

        Assert.Equal(RulesState.Failed, holder.Current.State);
        Assert.Contains("share went away", log.ToString());
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task A_failing_change_callback_does_not_turn_loaded_rules_into_failed()
    {
        Directory.CreateDirectory(_directory);
        var holder = new RulesHolder(() => throw new InvalidOperationException("callback failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            holder.LoadAsync(_directory, RulesHolder.DefaultLoad("campaign"), TextWriter.Null, TestContext.Current.CancellationToken));

        Assert.Equal(RulesState.Loaded, holder.Current.State);
    }

    [Fact]
    public async Task Lets_cancellation_through()
    {
        Directory.CreateDirectory(_directory);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new RulesHolder().LoadAsync(_directory, RulesHolder.DefaultLoad("campaign"), TextWriter.Null, cancellation.Token));
    }

    [Fact]
    public async Task Rejects_missing_arguments()
    {
        var holder = new RulesHolder();

        await Assert.ThrowsAsync<ArgumentNullException>(() => holder.LoadAsync(_directory, null!, TextWriter.Null, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<ArgumentNullException>(() => holder.LoadAsync(_directory, RulesHolder.DefaultLoad("campaign"), null!, TestContext.Current.CancellationToken));
    }
}
