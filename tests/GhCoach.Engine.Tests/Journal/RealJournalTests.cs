using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// Replays the plugin's journal of the 2-round run on 2026-11-19 (captures/raw, git-ignored). Skipped unless
/// GHCOACH_JOURNAL points at it. The expected numbers were read off the game's own event log; class IDs are not asserted by name.
/// </summary>
public sealed class RealJournalTests
{
    private static ScenarioReport? Load()
    {
        var path = Environment.GetEnvironmentVariable("GHCOACH_JOURNAL");
        if (string.IsNullOrEmpty(path))
            return null;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
            lines.Add(line);
        var result = JournalReader.Read(lines);
        Assert.Empty(result.BadLines);
        return ScenarioStats.From(result.Events);
    }

    [Fact]
    public void Damage_to_the_boss_adds_up_to_what_the_game_removed()
    {
        Assert.SkipWhen(Load() is null, "Set GHCOACH_JOURNAL to the saved journal to run this test.");
        var report = Load()!;

        Assert.Equal(42, report.TotalDamageDealt);
        Assert.Equal(new[] { 5, 7, 11, 19 }, report.Actors.Values.Where(a => a.DamageDealt > 0).Select(a => a.DamageDealt).Order());
        Assert.Equal(1, report.Actors.Values.Count(a => a.Key.Type == "HeroSummon" && a.DamageDealt == 19));
    }

    [Fact]
    public void Self_damage_prevention_and_healing_match_the_log()
    {
        Assert.SkipWhen(Load() is null, "Set GHCOACH_JOURNAL to the saved journal to run this test.");
        var report = Load()!;

        Assert.Equal(new[] { 4, 4, 6 }, report.Actors.Values.Where(a => a.SelfDamage > 0).Select(a => a.SelfDamage).Order());
        Assert.Equal(19, report.Actors.Values.Max(a => a.DamagePrevented));
        Assert.Equal(report.Actors.Values.Sum(a => a.HealingGiven), report.Actors.Values.Sum(a => a.HealingReceived));
        Assert.True(report.Actors.Values.Sum(a => a.Attacks) > 0, "attack-modifier events should be counted");
    }
}
