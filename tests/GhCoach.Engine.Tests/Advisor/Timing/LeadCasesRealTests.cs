using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// A card choice with nothing split comes out exactly as it did on one board, before both starting positions were checked
/// (docs/phase-3-plan.md §3l, L5). Skipped unless GHCOACH_JOURNAL_DIR holds the journal and GHCOACH_EXPORT_DIR the export.
/// </summary>
public sealed class LeadCasesRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string JournalFile = "2026-11-20-journal-1712.ndjson";

    [Fact]
    public void With_no_deck_split_the_pairs_come_out_exactly_as_they_did_on_one_board()
    {
        // The Soothsinger's choice in round 3: all five leads have a deck that may or may not come first, and none of those would move a
        // monster. Pinned from the build before §3l, weighed with no time limit.
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        var path = string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, JournalFile);
        Assert.SkipWhen(path is null || !File.Exists(path), $"Set {JournalVariable} to a folder holding {JournalFile} to run this test.");
        var events = JournalReader.Read(File.ReadLines(path!)).Events;
        var selection = RecordedSelections.Of(events).First(one => one.Round == 3 && one.Chosen.ContainsKey("SoothsingerID"));

        var advice = CardSelectionAdvisor.For(selection, "SoothsingerID", fixture.Database!, events, budget: TimeSpan.MaxValue);

        Assert.All(advice.Ranked.Pairs, pair => Assert.Empty(Assert.Single(pair.Cases).Splits));
        // Read again on 2026-12-08 with a Wound priced for the rounds it lasts (§3i, item 15): the pairs that wound with 355 are worth one
        // tick more, and 352+355 now wounds for one damage less, which the ticks outweigh. Everything else is as before §3l.
        // Read again on 2026-12-17 with §3q: Call to Action (352) is now priced, its ally attack and its Strengthen, so its four pairs
        // rose. The other six are unchanged.
        Assert.Equal(
            [
                "349+362@362 -4.063976 dmg 0.000000 kills 0.000000 heal 0.000000 take 12.311111 next 8.247135 before 0.666667",
                "349+369@349 -6.891543 dmg 5.923077 kills 0.230769 heal 0.000000 take 21.378966 next 8.564346 before 0.666667",
                "349+352@349 -7.383778 dmg 5.826087 kills 0.086957 heal 0.000000 take 21.576589 next 8.366724 before 0.666667",
                "349+355@349 -7.449043 dmg 3.000000 kills 0.000000 heal 0.000000 take 21.696177 next 11.247135 before 0.666667",
                "362+369@362 -9.359649 dmg 12.461538 kills 0.230769 heal 0.000000 take 29.234814 next 7.413627 before 0.666667",
                "355+362@362 -9.443312 dmg 10.000000 kills 0.000000 heal 0.000000 take 29.776646 next 10.333333 before 0.666667",
                "352+362@362 -9.556549 dmg 12.652174 kills 0.086957 heal 0.000000 take 29.572395 next 7.363671 before 0.666667",
                "352+369@352 -21.219244 dmg 5.826087 kills 0.086957 heal 0.000000 take 29.831413 next 2.786082 before 26.081413",
                "355+369@369 -21.714963 dmg 5.923077 kills 0.230769 heal 0.000000 take 29.631718 next 1.993678 before 19.222683",
                "352+355@352 -22.013326 dmg 5.826087 kills 0.086957 heal 0.000000 take 29.652842 next 1.813429 before 26.081413",
            ],
            advice.Ranked.Pairs.Select(Exactly));
    }

    private static string Exactly(CardPair pair) => string.Create(
        CultureInfo.InvariantCulture,
        $"{pair.First.Id}+{pair.Second.Id}@{pair.Lead.Id} {Rounded(pair.Score):+0.000000;-0.000000;0.000000} dmg {Rounded(pair.Best.Damage):0.000000} kills {Rounded(pair.Best.Kills):0.000000} heal {Rounded(pair.Best.Healing):0.000000} take {Rounded(pair.Best.Exposure):0.000000} next {Rounded(pair.Best.NextRound):0.000000} before {Rounded(pair.TakenBefore):0.000000}");

    /// <summary>To the six places compared, with a nothing that came out as a tiny negative read as nothing.</summary>
    private static double Rounded(double value) => Math.Round(value, 6) + 0.0;
}
