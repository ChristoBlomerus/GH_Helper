using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Team;

/// <summary>
/// On your saved journals (docs/phase-4-play-plan.md §4p, part A): every turn the judge scores is in range, one it leaves out says why, what
/// it says is much the same when it is asked again, and the playouts it adds to the advisor's search stay within what the background can
/// spare. The report is written to the test output. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
public sealed class TeamMomentsRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    /// <summary>The plan's gate is a p95 of 1 s; this is twice that, so that a busy machine does not fail it but a loop that grew does.</summary>
    private const double SlowestPlayoutP95Milliseconds = 2000;

    /// <summary>A turn judged again may differ by this much in what it cost the team before it counts as having changed, in health.</summary>
    private const double SameWithin = 0.5;

    /// <summary>Of the turns judged again, how many may have changed: a search that runs out of time is not exact, and the figure is the model's.</summary>
    private const double MostThatMayChange = 0.15;

    [Fact]
    public void The_turns_judged_in_the_saved_journals_are_in_range_say_why_when_they_are_not_and_repeat()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var problems = new List<string>();
        var judged = new List<(string Label, DueTeamTurn Turn, TeamJudgement Judgement)>();
        var playouts = new List<double>();
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var segmenter = new ScenarioSegmenter();
            var segments = new List<ScenarioSegment>();
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
                if (segmenter.Add(entry) is { } closed)
                    segments.Add(closed);
            if (segmenter.StartNewJournal() is { } last)
                segments.Add(last);

            foreach (var segment in segments)
                foreach (var due in TeamMoments.Due(segment.Lines, fixture.Database!))
                {
                    var label = $"{Path.GetFileName(journal)} scenario {segment.Index} round {due.Key.Round} {due.Key.ClassId}";
                    var outcome = due.Judge(TimeSpan.FromSeconds(2));
                    if (outcome.Playout > TimeSpan.Zero)
                        playouts.Add(outcome.Playout.TotalMilliseconds);
                    if (outcome.Judgement is not { } judgement)
                    {
                        reasons[outcome.Why ?? ""] = reasons.GetValueOrDefault(outcome.Why ?? "") + 1;
                        if (string.IsNullOrEmpty(outcome.Why))
                            problems.Add($"{label}: not judged, and no reason given");
                        continue;
                    }

                    judged.Add((label, due, judgement));
                    if (judgement.Gain < 0 || judgement.Gain > judgement.Possible + 1e-9 || judgement.Cost < 0 || judgement.Possible <= TeamScoring.Tie)
                        problems.Add($"{label}: gain {judgement.Gain:0.00}, possible {judgement.Possible:0.00}, cost {judgement.Cost:0.00}");
                    if (judgement.Selfish && judgement.Cost <= TeamScoring.SelfishCost)
                        problems.Add($"{label}: called selfish at a cost of {judgement.Cost:0.00}");
                    if (string.IsNullOrWhiteSpace(judgement.Played) || string.IsNullOrWhiteSpace(judgement.BestForTeam))
                        problems.Add($"{label}: no title");
                }
        }

        Assert.SkipWhen(judged.Count == 0, "None of the saved journals has a turn that can be judged.");
        // Judged again, every few turns: the same turn gives the same answer within half a point, nearly always.
        var again = judged.Where((_, index) => index % 5 == 0).ToList();
        var changed = again
            .Where(entry => entry.Turn.Compute(TimeSpan.FromSeconds(2)) is not { } second || Math.Abs(second.Cost - entry.Judgement.Cost) > SameWithin || Math.Abs(second.Possible - entry.Judgement.Possible) > SameWithin)
            .Select(entry => entry.Label)
            .ToList();

        playouts.Sort();
        var selfish = judged.Where(entry => entry.Judgement.Selfish).Select(entry => entry.Label).ToList();
        output.WriteLine($"{judged.Count} turns judged ({selfish.Count} selfish, {judged.Count(entry => !entry.Judgement.AimMatched)} with the aim not matched); party {TeamScoring.Share(judged.Select(entry => entry.Judgement)):P0}");
        foreach (var (reason, count) in reasons)
            output.WriteLine($"  {count} not judged: {reason}");
        output.WriteLine($"playouts: median {playouts[playouts.Count / 2]:0} ms, p95 {playouts[(int)(playouts.Count * 0.95)]:0} ms, longest {playouts[^1]:0} ms over {playouts.Count}");
        output.WriteLine($"judged again: {again.Count}, changed by more than {SameWithin}: {changed.Count}");
        foreach (var label in selfish)
            output.WriteLine("  selfish: " + label);
        foreach (var label in changed)
            output.WriteLine("  changed: " + label);

        Assert.Empty(problems);
        Assert.True(changed.Count <= again.Count * MostThatMayChange, $"{changed.Count} of {again.Count} turns judged again came out differently: {string.Join("; ", changed)}");
        Assert.True(playouts[(int)(playouts.Count * 0.95)] < SlowestPlayoutP95Milliseconds, "The playouts' p95 is over the limit.");
    }
}
