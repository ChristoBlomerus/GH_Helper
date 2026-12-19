using System.Diagnostics;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Journal.Moments;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>
/// The key moments of your saved journals (docs/phase-4-review-plan.md §4k, "Measured before it ships"): every moment is printed so the output can be
/// read and judged, each one is sound (sized at or over the least, in the order of its round, an exhaustion for every character the game says was
/// exhausted), and finding and sizing them all for a scenario costs a few milliseconds. Skipped unless GHCOACH_EXPORT_DIR and GHCOACH_JOURNAL_DIR are set,
/// like the other real tests.
/// </summary>
public sealed class MomentsRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const int Repeats = 5;

    /// <summary>Generous: a loaded machine swings two to three times either way, and the plan asks for ten milliseconds more at p95 of a publish.</summary>
    private const double MostMillisecondsPerScenario = 100;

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
    public void Every_moment_in_the_saved_journals_is_printed_and_sound_and_cheap_to_find()
    {
        var rules = Rules();
        var scenarios = 0;
        var byKind = new SortedDictionary<MomentKind, int>();
        var times = new List<double>();

        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var segment in Segments(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                scenarios++;

                // The win tile has already worked the round starts out (and kept what the rounds before showed), so that is not the moments' cost.
                ScenarioOutlook.RoundPoints(segment, rules);
                var clock = Stopwatch.StartNew();
                var moments = default(System.Collections.Immutable.ImmutableArray<KeyMoment>);
                for (var repeat = 0; repeat < Repeats; repeat++)
                    moments = MomentImpact.Size(MomentFinder.Find(segment.Events), ScenarioOutlook.RoundPoints(segment, rules));
                times.Add(clock.Elapsed.TotalMilliseconds / Repeats);

                var exhausted = segment.Events.Count(e => e.Type == "SEventActor" && e.Str("ActorSubType") == "ActorOnDeath" && e.Str("ActorType") == "Player");
                Assert.Equal(exhausted, moments.Count(moment => moment.Kind == MomentKind.Exhaustion));
                Assert.Equal(moments.OrderBy(moment => moment.Round).Select(moment => moment.Round), moments.Select(moment => moment.Round));
                Assert.All(moments.Where(moment => moment.Kind != MomentKind.Exhaustion), moment =>
                    Assert.True(moment.Size >= (moment.Unit == MomentUnit.Points ? MomentImpact.LeastPoints : MomentImpact.LeastHealth), $"{moment}"));

                foreach (var moment in moments)
                {
                    byKind[moment.Kind] = byKind.GetValueOrDefault(moment.Kind) + 1;
                    output.WriteLine($"{Path.GetFileNameWithoutExtension(journal)} s{segment.Index} round {moment.Round}: {moment.Kind} {moment.Actor}>{moment.Subject} amount {moment.Amount:0.#} size {moment.Size:0.#} {moment.Unit}"
                        + (moment.Later is { } later ? $" later {later}" : "")
                        + (moment.Kind == MomentKind.RoundSwing ? $" chance {moment.ChanceBefore:P0} to {moment.ChanceAfter:P0}" : ""));
                }
            }
        }

        Assert.SkipWhen(scenarios == 0, "None of the saved journals has a scenario.");
        times.Sort();
        output.WriteLine($"{scenarios} scenarios: {string.Join(", ", byKind.Select(pair => $"{pair.Key} {pair.Value}"))}");
        output.WriteLine($"finding and sizing every moment of a scenario: median {times[times.Count / 2]:0.0} ms, slowest {times[^1]:0.0} ms");
        Assert.True(times[^1] <= MostMillisecondsPerScenario, $"the slowest scenario took {times[^1]:0.0} ms");
    }
}
