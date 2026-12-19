using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Review;

/// <summary>
/// The review of every choice and turn in your saved journals, with the real export (docs/phase-4-plan.md §4f): none may throw, and what is
/// not judged is counted by why, so a journal that stopped being readable shows here. The verdicts are reported, not asserted: a player has
/// reasons the score does not know. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set, like the other real tests.
/// </summary>
public sealed class ReviewRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(100);

    private string SavedJournals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    [Fact]
    public void Every_recorded_choice_and_turn_that_is_over_is_reviewed_without_error_and_what_is_left_out_is_counted()
    {
        var rules = fixture.Database!;
        var (choices, turns, halved, oneHalf) = (0, 0, 0, 0);
        var verdicts = new Dictionary<string, int>(StringComparer.Ordinal);
        var notJudged = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            var lines = Scenarios(events);
            foreach (var scenario in lines)
            {
                oneHalf += RecordedTurns.Of(RecordedHalfExtractor.Extract(scenario)).Count(turn => turn.Halves.Length != 2);
                foreach (var due in ReviewMoments.Due(scenario, rules))
                {
                    var moment = due.Compute(Budget);
                    if (due.Key.Kind == ReviewKind.Choice)
                        choices++;
                    else
                        turns++;
                    if (moment is null)
                        notJudged[due.Key.Kind] = notJudged.GetValueOrDefault(due.Key.Kind) + 1;
                    else
                        verdicts[$"{moment.Key.Kind} {moment.Verdict}"] = verdicts.GetValueOrDefault($"{moment.Key.Kind} {moment.Verdict}") + 1;
                    if (moment is not null && due.Key.Kind == ReviewKind.Turn)
                        halved++;
                }
            }
        }
        Assert.SkipWhen(choices + turns == 0, "None of the saved journals has a choice or turn that can be reviewed.");

        output.WriteLine($"moments due: {choices} choices, {turns} turns (two halves each); {oneHalf} turns with one half or three are not reviewed");
        output.WriteLine($"judged: {verdicts.Values.Sum()} ({halved} turns); not judged for want of advice: {string.Join(", ", notJudged.Select(pair => $"{pair.Value} {pair.Key}"))}");
        foreach (var (verdict, count) in verdicts.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            output.WriteLine($"  {verdict}: {count}");
    }

    /// <summary>The journal's lines split into the scenarios the host's pipeline would see, each with all of its lines.</summary>
    private static List<List<JournalEvent>> Scenarios(IReadOnlyList<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        var result = new List<List<JournalEvent>>();
        var lines = new List<JournalEvent>();
        foreach (var entry in events)
        {
            if (segmenter.Add(entry) is not null)
            {
                result.Add(lines);
                lines = [];
            }
            lines.Add(entry);
        }
        if (lines.Count > 0)
            result.Add(lines);
        return result;
    }
}
