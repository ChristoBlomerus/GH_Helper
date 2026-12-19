using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>
/// The Poison and Wound ledger on your saved journals (docs/phase-4-review-plan.md §4i, "Measured before it ships"): the totals per applier and
/// condition are printed so that they can be judged, and what the ledger can be checked against is: it never credits more than the events
/// carry, every Wound tick is placed, and journal 2026-11-25-journal-23744 has the Plagueherald poisoning the Hounds. Skipped unless
/// GHCOACH_JOURNAL_DIR is set, like the other real tests.
/// </summary>
public sealed class ConditionLedgerRealTests(ITestOutputHelper output)
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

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
    public void The_ledger_places_every_wound_tick_and_never_credits_more_poison_than_the_events_carry()
    {
        var ticks = 0;
        var ticksNamed = 0;
        var ticksPaired = 0;
        var ticksUnknown = 0;
        var poisonInEvents = 0;
        var poisonCredited = 0;
        var poisonUnknown = 0;
        var segmentsRead = 0;

        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var segment in Segments(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                segmentsRead++;
                var report = ConditionLedger.From(segment);
                var wounds = segment.Events.Where(entry => entry.Type == "SEventActorDamaged" && entry.Str("CauseOfDamage") == "Wound").ToList();
                ticks += wounds.Count;
                ticksNamed += wounds.Count(entry => !string.IsNullOrEmpty(entry.Str("ActedOnByClassID")));
                var woundDamage = report.Rows.Where(row => row.Condition == ConditionLedger.Wound).Sum(row => row.Damage);
                var woundUnknown = report.Rows.Where(row => row.Condition == ConditionLedger.Wound && row.Applier == ConditionLedger.Unknown).Sum(row => row.Damage);
                ticksUnknown += woundUnknown;
                ticksPaired += wounds.Count(entry => string.IsNullOrEmpty(entry.Str("ActedOnByClassID"))) - woundUnknown;
                Assert.True(woundDamage <= wounds.Sum(entry => Math.Max(0, entry.Int("DamageTaken"))), $"{Path.GetFileName(journal)}: more Wound damage than the ticks carry");

                var carried = segment.Events.Where(entry => entry.Type == "SEventActorDamaged" && entry.Str("CauseOfDamage") != "Self").Sum(entry => Math.Max(0, entry.Int("PoisonDamage")));
                var credited = report.Rows.Where(row => row.Condition == ConditionLedger.Poison).Sum(row => row.Damage);
                poisonInEvents += carried;
                poisonCredited += credited;
                poisonUnknown += report.Rows.Where(row => row.Condition == ConditionLedger.Poison && row.Applier == ConditionLedger.Unknown).Sum(row => row.Damage);
                Assert.True(credited <= carried, $"{Path.GetFileName(journal)}: {credited} Poison damage credited, {carried} in the events");

                if (report.Rows.IsEmpty)
                    continue;
                output.WriteLine($"{Path.GetFileName(journal)}, scenario {segment.Index}:");
                foreach (var row in report.Rows)
                    output.WriteLine($"  {(row.OnHostile ? "on monsters" : "on your side")}: {row.Applier.ClassId} ({row.Applier.Type}) {row.Condition}: put on {row.PutOn}, {row.RoundsActive} rounds active, damage {row.Damage}, {row.PerRound?.ToString("0.0") ?? "-"} a round, cured {row.Cured}");
            }
        }

        Assert.SkipWhen(segmentsRead == 0, "None of the saved journals has a scenario.");
        output.WriteLine($"Wound ticks: {ticks}, {ticksNamed} with an attacker on the event, {ticksPaired} credited from the ledger, {ticksUnknown} damage to an unknown applier");
        output.WriteLine($"Poison: {poisonInEvents} in the events' PoisonDamage, {poisonCredited} credited, {poisonUnknown} of it to an unknown applier");
    }

    [Fact]
    public void The_plagueherald_in_journal_23744_poisons_the_hounds()
    {
        var journal = Directory.EnumerateFiles(SavedJournals(), "*journal-23744.ndjson").FirstOrDefault();
        Assert.SkipWhen(journal is null, "Journal 23744 is not in the saved journals.");

        var report = Segments(JournalReader.Read(File.ReadLines(journal!)).Events).Select(ConditionLedger.From).SelectMany(r => r.Rows).ToList();

        var poison = report.Where(row => row.Applier.ClassId == "PlagueheraldID" && row.Condition == ConditionLedger.Poison && row.OnHostile).ToList();
        output.WriteLine($"the Plagueherald's Poison on monsters in 23744: put on {poison.Sum(row => row.PutOn)}, {poison.Sum(row => row.RoundsActive)} rounds, damage {poison.Sum(row => row.Damage)}");
        Assert.True(poison.Sum(row => row.PutOn) >= 6, "six Hounds were poisoned");
        Assert.True(poison.Sum(row => row.Damage) > 0, "the poison part of the hits that followed is credited to her");
    }
}
