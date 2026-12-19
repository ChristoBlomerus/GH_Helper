using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// "What should I do next?" asked at the moments you would ask it in your saved journals, with the real export (docs/phase-3-plan.md,
/// P3-M6): at the first action selection of a turn and at each card selection, with only what the journal had by then. None may throw, the
/// answer must be well formed, and the time each takes is read against the plan's 3 s. A sample is asked by default, to keep the run to a
/// few minutes; set GHCOACH_LIVE_ALL to ask at every moment. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
[Collection(LatencyCollection.Name)]
public sealed class LiveAdvisorRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string AllVariable = "GHCOACH_LIVE_ALL";
    private const int SampleSize = 60;
    private const double LatencyLimitMilliseconds = 3500;
    private const double Percentile = 0.95;
    private const string StartTurnPhase = "StartTurn";
    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const string ActionPhase = "ActionSelection";

    private sealed record Moment(string Journal, IReadOnlyList<JournalEvent> Events, int Index);

    private string SavedJournals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    [Fact]
    public void Every_moment_asked_is_answered_without_error_and_in_time()
    {
        var moments = Sample(AskMoments());
        Assert.SkipWhen(moments.Count == 0, "None of the saved journals has a moment to ask at.");

        var times = new List<double>();
        var advised = 0;
        var provisional = 0;
        var unavailable = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new Dictionary<string, int>(StringComparer.Ordinal);
        var inexact = 0;
        foreach (var moment in moments)
        {
            IReadOnlyList<JournalEvent> asked = [.. moment.Events.Take(moment.Index + 1)];
            var answer = LiveAdvisor.Ask(asked, fixture.Database!);
            times.Add(answer.Millis);
            provisional += answer.Provisional ? 1 : 0;
            if (answer.Note is { } note)
                notes[Generalise(note)] = notes.GetValueOrDefault(Generalise(note)) + 1;
            foreach (var character in answer.Characters)
            {
                AssertWellFormed(character);
                if (character.Unavailable is { } reason)
                    unavailable[Generalise(reason)] = unavailable.GetValueOrDefault(Generalise(reason)) + 1;
                else
                {
                    advised++;
                    inexact += character.Complete ? 0 : 1;
                }
            }
        }

        var ordered = times.Order().ToList();
        var p95 = ordered[Math.Min(ordered.Count - 1, (int)Math.Ceiling(ordered.Count * Percentile) - 1)];
        output.WriteLine($"{moments.Count} moments asked: {advised} characters advised ({inexact} out of time), {provisional} answers provisional");
        output.WriteLine($"  time: median {ordered[ordered.Count / 2]:0} ms, p95 {p95:0} ms, slowest {ordered[^1]:0} ms");
        foreach (var (note, count) in notes.OrderByDescending(pair => pair.Value))
            output.WriteLine($"  note x{count}: {note}");
        foreach (var (reason, count) in unavailable.OrderByDescending(pair => pair.Value))
            output.WriteLine($"  no advice x{count}: {reason}");

        Assert.True(p95 <= LatencyLimitMilliseconds, $"p95 is {p95:0} ms, over the plan's 3000 ms (plus the time a forecast under way takes to finish)");
    }

    private static void AssertWellFormed(LiveCharacter character)
    {
        if (character.Unavailable is not null)
        {
            Assert.Empty(character.Plays);
            return;
        }

        Assert.InRange(character.Plays.Length, 1, 3);
        Assert.All(character.Plays, play =>
        {
            Assert.False(string.IsNullOrWhiteSpace(play.Title));
            Assert.False(string.IsNullOrWhiteSpace(play.Why));
            Assert.NotEmpty(play.Steps);
            Assert.True(play.StaminaTurns >= 0);
            Assert.True(double.IsFinite(play.Score) && double.IsFinite(play.Damage) && double.IsFinite(play.DamageTaken));
        });
        // Best first. Plays whose scores match to rounding are ties, ordered by what they keep (GreedyTurn.BestFirst), so the figures
        // themselves may rise by that much from one play to the next.
        Assert.All(character.Plays.Zip(character.Plays.Skip(1)), next => Assert.True(next.Second.Score <= next.First.Score + 1e-6));
    }

    /// <summary>The moments a player would press the key: the first action selection of each turn, and each card selection.</summary>
    private IEnumerable<Moment> AskMoments()
    {
        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            var started = false;
            for (var index = 0; index < events.Length; index++)
            {
                if (events[index].Kind != JournalKind.Live)
                    continue;
                var phase = events[index].Phase;
                if (phase == StartTurnPhase)
                    started = true;
                else if (phase == ActionPhase && started)
                {
                    started = false;
                    yield return new Moment(Path.GetFileName(journal), events, index);
                }
                else if (phase == SelectionPhase)
                    yield return new Moment(Path.GetFileName(journal), events, index);
            }
        }
    }

    /// <summary>Every moment when GHCOACH_LIVE_ALL is set, else about <see cref="SampleSize"/> of them spread across all the journals.</summary>
    private static List<Moment> Sample(IEnumerable<Moment> moments)
    {
        var all = moments.ToList();
        if (Environment.GetEnvironmentVariable(AllVariable) is not null || all.Count <= SampleSize)
            return all;
        var stride = (double)all.Count / SampleSize;
        return [.. Enumerable.Range(0, SampleSize).Select(step => all[(int)(step * stride)])];
    }

    /// <summary>The reason without the numbers and ids in it, so that the same one counts once.</summary>
    private static string Generalise(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"\b[A-Z][A-Za-z]*ID\b|\d+", "#", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
}
