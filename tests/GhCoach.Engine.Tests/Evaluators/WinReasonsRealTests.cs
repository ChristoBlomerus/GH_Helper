using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>
/// The reasons and levers of the win chance at every round start of your saved journals (docs/phase-4-review-plan.md §4h, "Measured before it
/// ships"): each point with a chance has reasons, every lever is sorted, at most three, at least one percent and no more than there is left to
/// gain, and the work of saying all that costs a few milliseconds at most. The figures are reported, so the output can be read and judged.
/// Skipped unless GHCOACH_EXPORT_DIR and GHCOACH_JOURNAL_DIR are set, like the other real tests.
/// </summary>
public sealed class WinReasonsRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const int Repeats = 20;

    /// <summary>Generous: the plan asks for 5 ms, and a loaded machine swings two to three times either way.</summary>
    private const double MostMillisecondsPerPoint = 25;

    private RulesDatabase Rules()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        return fixture.Database;
    }

    private static string SavedJournals()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    private static List<ScenarioSegment> Segments(IEnumerable<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        var segments = new List<ScenarioSegment>();
        foreach (var entry in events)
        {
            if (segmenter.Add(entry) is { } closed)
                segments.Add(closed);
        }
        if (segmenter.Current is { } last)
            segments.Add(last);
        return segments;
    }

    [Fact]
    public void Every_round_start_with_a_chance_has_reasons_and_its_levers_are_sound_and_cheap()
    {
        var rules = Rules();
        var settings = OutlookSettings.Default;
        var points = 0;
        var withChance = 0;
        var withLevers = 0;
        var withChange = 0;
        var times = new List<double>();

        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var segment in Segments(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                RoundPoint? previous = null;
                foreach (var start in ScenarioOutlook.RoundPoints(segment, rules))
                {
                    points++;
                    var point = start.Point;
                    var clock = Stopwatch.StartNew();
                    WinWhy? why = null;
                    var levers = default(ImmutableArray<WinLever>);
                    for (var repeat = 0; repeat < Repeats; repeat++)
                    {
                        why = WinReasons.Of(point, previous, settings, Name);
                        levers = WinLevers.Of(point, settings, Name, Name);
                    }
                    times.Add(clock.Elapsed.TotalMilliseconds / Repeats);

                    if (point.Outlook.Chance is { } chance)
                    {
                        withChance++;
                        Assert.True(why is not null, $"{Path.GetFileName(journal)} round {start.Round}: a chance of {chance:P1} has no reasons");
                        Assert.False(string.IsNullOrWhiteSpace(why!.Need) || string.IsNullOrWhiteSpace(why.Ends));
                        withChange += why.Change is null ? 0 : 1;

                        Assert.True(levers.Length <= WinLevers.Most);
                        var gains = levers.Select(lever => lever.Gain).ToArray();
                        Assert.Equal(gains.OrderByDescending(gain => gain).ToArray(), gains);
                        Assert.All(levers, lever =>
                        {
                            Assert.True(lever.Gain >= WinLevers.LeastGain, $"a lever under one percent is shown: {lever.Text}");
                            Assert.True(lever.Gain <= 1 - chance + 0.01, $"{lever.Text} adds {lever.Gain:P0} to a chance of {chance:P1}");
                            Assert.False(string.IsNullOrWhiteSpace(lever.Text));
                        });
                        withLevers += levers.IsEmpty ? 0 : 1;
                    }
                    else
                    {
                        Assert.Null(why);
                    }
                    previous = start;
                }
            }
        }

        Assert.SkipWhen(points == 0, "None of the saved journals has a round start.");
        times.Sort();
        var median = times[times.Count / 2];
        output.WriteLine($"{points} round starts, {withChance} with a chance, {withLevers} with at least one lever, {withChange} with a change line");
        output.WriteLine($"reasons and levers per round start: median {median:0.000} ms, 90th percentile {times[(int)(times.Count * 0.9)]:0.000} ms, slowest {times[^1]:0.000} ms");
        Assert.True(times[^1] <= MostMillisecondsPerPoint, $"the slowest round start took {times[^1]:0.0} ms");
    }

    /// <summary>The class id itself: the names do not matter to the checks, and the rules' own naming has its own tests.</summary>
    private static string Name(string classId) => classId;
}
