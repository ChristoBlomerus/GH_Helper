namespace GhCoach.Host.Tests;

/// <summary>The command line of docs/phase-1-plan.md §3.1: two modes, a few shared options, exit code 2 on misuse.</summary>
public sealed class HostOptionsTests
{
    private const string Profile = @"C:\Users\someone";
    private const string LocalAppData = @"C:\Users\someone\AppData\Local";

    private static HostOptions? Parse(out string? error, params string[] args) =>
        HostOptions.TryParse(args, Profile, LocalAppData, out var options, out error) ? options : null;

    [Fact]
    public void Live_mode_follows_a_journal_folder_and_uses_the_default_rules_and_sessions_folders()
    {
        var options = Parse(out var error, "live", "--journal-dir", @"D:\BepInEx\GhCoach")!;

        Assert.Null(error);
        Assert.Equal(HostMode.Live, options.Mode);
        Assert.Equal(@"D:\BepInEx\GhCoach", options.JournalDirectory);
        Assert.Equal(Path.Combine(Profile, "AppData", "LocalLow", "FlamingFowlStudios", "Gloomhaven", "ModdingExport"), options.RulesDirectory);
        Assert.Equal(Path.Combine(LocalAppData, "GhCoach", "sessions"), options.SessionsDirectory);
        Assert.Equal("campaign", options.Ruleset);
    }

    [Fact]
    public void Replay_mode_takes_a_journal_file_and_defaults_to_a_phase_delay_of_300_ms()
    {
        var options = Parse(out _, "replay", "--journal", @"C:\captures\j.ndjson")!;

        Assert.Equal(HostMode.Replay, options.Mode);
        Assert.Equal(@"C:\captures\j.ndjson", options.JournalFile);
        Assert.False(options.Instant);
        Assert.Equal(300, options.PhaseDelayMs);
    }

    [Fact]
    public void Replay_can_run_instantly_or_with_a_chosen_delay()
    {
        Assert.True(Parse(out _, "replay", "--journal", "j", "--instant")!.Instant);
        Assert.Equal(50, Parse(out _, "replay", "--journal", "j", "--phase-delay-ms", "50")!.PhaseDelayMs);
        Assert.Equal(0, Parse(out _, "replay", "--journal", "j", "--phase-delay-ms", "0")!.PhaseDelayMs);
    }

    [Fact]
    public void Shared_options_override_the_defaults()
    {
        var options = Parse(out _, "live", "--journal-dir", "j", "--rules", "R", "--ruleset", "guildmaster", "--sessions-dir", "S")!;

        Assert.Equal(("R", "guildmaster", "S"), (options.RulesDirectory, options.Ruleset, options.SessionsDirectory));
    }

    [Fact]
    public void Records_are_off_unless_a_records_folder_is_given()
    {
        Assert.Null(Parse(out _, "live", "--journal-dir", "j")!.RecordsDirectory);
        Assert.Equal("Rec", Parse(out _, "live", "--journal-dir", "j", "--records-dir", "Rec")!.RecordsDirectory);
    }

    [Fact]
    public void The_records_folder_needs_a_value()
    {
        Assert.Null(Parse(out var error, "live", "--journal-dir", "j", "--records-dir"));

        Assert.Equal("--records-dir needs a value.", error);
    }

    [Theory]
    [InlineData]
    [InlineData("sideways")]
    [InlineData("live")]
    [InlineData("replay")]
    [InlineData("live", "--journal-dir")]
    [InlineData("live", "--journal-dir", "j", "--journal", "f")]
    [InlineData("live", "--journal-dir", "j", "--instant")]
    [InlineData("live", "--journal-dir", "j", "--phase-delay-ms", "5")]
    [InlineData("replay", "--journal", "f", "--journal-dir", "j")]
    [InlineData("replay", "--journal", "f", "--instant", "--phase-delay-ms", "5")]
    [InlineData("replay", "--journal", "f", "--phase-delay-ms", "soon")]
    [InlineData("replay", "--journal", "f", "--phase-delay-ms", "-1")]
    [InlineData("replay", "--journal", "f", "--phase-delay-ms", "60001")]
    [InlineData("live", "--journal-dir", "j", "--ruleset", "frosthaven")]
    [InlineData("live", "--journal-dir", "j", "--bogus", "1")]
    [InlineData("replay", "--journal", "--instant")]
    [InlineData("live", "--journal-dir", "")]
    public void Rejects_misuse_with_a_message(params string[] args)
    {
        var options = Parse(out var error, args);

        Assert.Null(options);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Explains_the_usage()
    {
        Assert.Contains("live --journal-dir", HostOptions.Usage);
        Assert.Contains("replay --journal", HostOptions.Usage);
    }
}
