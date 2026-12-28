using System.Diagnostics;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Team;

/// <summary>
/// On your saved journals (docs/phase-4-play-plan.md §4p, part B): the evidence lines are about two different characters of the party, every
/// kind of line is counted, and finding them again on a whole scenario (done at every publish) stays quick. The lines are written to the test
/// output so they can be read against what happened. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
public sealed class TeamEvidenceRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    /// <summary>Generous: a publish waits for this, and the median is about a millisecond. It catches a search that grew a loop, not load.</summary>
    private const double SlowestSegmentMilliseconds = 500;

    [Fact]
    public void The_evidence_in_the_saved_journals_names_two_different_characters_and_is_quick_to_find()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var lines = new List<string>();
        var problems = new List<string>();
        var times = new List<double>();
        var extractTimes = new List<double>();
        var findTimes = new List<double>();
        var halves = 0;
        var warm = false;
        var segmentCount = 0;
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
            {
                segmentCount++;
                if (!warm)
                {
                    // The first call of a run pays for the JIT; a publish in the app never does, so it is not timed.
                    TeamEvidence.HeldBackIn(segment.Lines, RecordedHalfExtractor.Extract(segment.Lines), fixture.Database);
                    warm = true;
                }

                var timer = Stopwatch.StartNew();
                var recorded = RecordedHalfExtractor.Extract(segment.Lines);
                extractTimes.Add(timer.Elapsed.TotalMilliseconds);
                var findTimer = Stopwatch.StartNew();
                var found = TeamEvidence.HeldBackIn(segment.Lines, recorded, fixture.Database);
                findTimes.Add(findTimer.Elapsed.TotalMilliseconds);
                times.Add(timer.Elapsed.TotalMilliseconds);
                halves += recorded.Count;
                foreach (var line in found)
                {
                    var label = $"{Path.GetFileName(journal)} scenario {segment.Index} round {line.Round}: {line.Kind}, {line.Actor} then {line.Other} ({line.Subject})";
                    lines.Add(label);
                    if (line.Actor == line.Other || string.IsNullOrEmpty(line.Actor) || string.IsNullOrEmpty(line.Other))
                        problems.Add(label);
                }
            }
        }

        Assert.SkipWhen(segmentCount == 0, "None of the saved journals has a scenario.");
        times.Sort();
        extractTimes.Sort();
        findTimes.Sort();
        var report = $"{segmentCount} scenarios, {halves} halves, {lines.Count} lines ({lines.Count(line => line.Contains("NoTargetLeft"))} no target left, {lines.Count(line => line.Contains("ElementTaken"))} element taken); "
            + $"time per scenario (read the halves, then find the lines), warm: median {times[times.Count / 2]:0.0} ms, p95 {times[(int)(times.Count * 0.95)]:0.0} ms, max {times[^1]:0.0} ms; "
            + $"reading the halves alone: median {extractTimes[extractTimes.Count / 2]:0.0} ms, max {extractTimes[^1]:0.0} ms; finding the lines alone: median {findTimes[findTimes.Count / 2]:0.0} ms, max {findTimes[^1]:0.0} ms";
        output.WriteLine(report);
        foreach (var line in lines)
            output.WriteLine("  " + line);

        Assert.Empty(problems);
        Assert.True(times[^1] < SlowestSegmentMilliseconds, $"The slowest scenario took {times[^1]:0.0} ms.");
    }
}
