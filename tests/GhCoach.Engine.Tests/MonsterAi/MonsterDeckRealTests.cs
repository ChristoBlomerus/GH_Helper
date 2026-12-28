using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// On your saved journals, with the real export (docs/phase-4-play-plan.md §4m M2): the card a monster class is taken to be playing this
/// round is always one of its own deck's cards. A death attack of a Cultist hurt a Living Bones, and the damage event (whose actor is the
/// victim) carrying the Cultist's card once made the whole Living Bones deck look as though it had acted, so the Threat tile said no
/// monsters were left to act. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
public sealed class MonsterDeckRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    [Fact]
    public void The_card_a_class_is_playing_this_round_is_one_of_its_own()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        var rules = fixture.Database!;

        int checkedStates = 0, wrong = 0;
        var kinds = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var segmenter = new ScenarioSegmenter();
            ScenarioSegment? segment = null;
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
            {
                segmenter.Add(entry);
                if (entry.Kind != JournalKind.Live || segmenter.Current is not { } current)
                    continue;
                segment = current;
                var decks = MonsterDeckTracker.From(rules, segment.Events, segment.Round);
                foreach (var monster in rules.Monsters.Values.Where(monster => !monster.AbilityCardIds.IsDefaultOrEmpty))
                {
                    if (decks.StateOf(monster.Id)?.DrawnThisRound is not { } card)
                        continue;
                    checkedStates++;
                    if (monster.AbilityCardIds.Contains(card))
                        continue;
                    wrong++;
                    kinds.Add($"{monster.Id} taken to be playing card {card} (not in its deck), first seen in {Path.GetFileName(journal)} round {segment.Round}");
                }
            }
        }

        Assert.SkipWhen(checkedStates == 0, "None of the saved journals has a monster that has acted.");
        output.WriteLine($"{checkedStates} class states checked, {wrong} wrong");
        foreach (var kind in kinds.Take(30))
            output.WriteLine("  " + kind);
        Assert.Equal(0, wrong);
    }
}
