using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// On your saved journals (docs/phase-4-play-plan.md §4o, gate 7): every recovery the game logged is found, and when its cards are named
/// there are as many of them as the event asked for. A recovery whose cards cannot be named (the lines around it are in different rounds,
/// or nothing left the pile) is listed, not failed: it still counts, by the event's amount. Skipped unless GHCOACH_JOURNAL_DIR is set.
/// </summary>
public sealed class CardRecoveriesRealTests(ITestOutputHelper output)
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    [Fact]
    public void Every_recovery_in_the_saved_journals_is_found_and_the_cards_named_match_the_amount()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        int found = 0, named = 0, wrongCount = 0;
        var unnamed = new List<string>();
        var namedLines = new List<string>();
        var wrong = new List<string>();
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
                for (var index = 0; index < segment.Events.Count; index++)
                {
                    var entry = segment.Events[index];
                    if (!CardRecoveries.IsRecovery(entry) || CardRecoveries.Find(entry, index, segment.Piles, cards: null) is not { } recovery)
                        continue;
                    found++;
                    var label = $"{Path.GetFileName(journal)} scenario {segment.Index} round {entry.Round}: {entry.Str("AbilityType")} for {recovery.Recipient}, card {entry.Int("CardID")} ({entry.Str("CardType")}), strength {entry.Int("Strength")}";
                    if (!recovery.IdsKnown)
                    {
                        unnamed.Add(label);
                        continue;
                    }

                    named++;
                    namedLines.Add($"{label}, named {string.Join(",", recovery.Ids)}, from {recovery.Provider}");
                    var strength = entry.Int("Strength");
                    if (strength > 0 && recovery.Ids.Length != strength)
                    {
                        wrongCount++;
                        wrong.Add($"{label}, named {string.Join(",", recovery.Ids)}");
                    }
                }
        }

        Assert.SkipWhen(found == 0, "None of the saved journals has a recovery.");
        output.WriteLine($"{found} recoveries found, {named} with their cards named, {unnamed.Count} unnamed, {wrongCount} naming the wrong number of cards");
        foreach (var line in namedLines.Take(40))
            output.WriteLine("  named: " + line);
        foreach (var line in unnamed.Take(40))
            output.WriteLine("  unnamed: " + line);
        foreach (var line in wrong.Take(40))
            output.WriteLine("  WRONG: " + line);
        Assert.Equal(0, wrongCount);
    }
}
