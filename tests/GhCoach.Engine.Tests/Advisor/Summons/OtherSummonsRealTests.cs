using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// Other characters' summons on the saved journals (docs/phase-3-plan.md §3j, A7). A recorded turn starts when its character's turn does, so
/// everyone ahead of them has had theirs: if another's summon still seemed to be coming ahead of them, an initiative was read wrongly.
/// Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
public sealed class OtherSummonsRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const int CardsInATurn = 2;

    [Fact]
    public void At_the_start_of_a_recorded_turn_no_other_summon_is_still_to_act_ahead_of_you()
    {
        Assert.SkipWhen(fixture.Database is null, "GHCOACH_EXPORT_DIR is not set.");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrEmpty(directory), $"{JournalVariable} is not set.");
        var rules = fixture.Database!;
        var commands = CommandRules.From(rules);
        var wrong = new List<string>();
        var stillComing = 0;

        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(events)))
            {
                var start = turn.Start;
                var actor = start.Before.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == turn.Actor);
                if (start.Map is not { } map || actor < 0 || start.Before.Figures[actor].CardsPlayed.Length != CardsInATurn)
                    continue;
                var before = events.Take(start.EntriesBefore).ToList();
                var waiting = OtherSummons.InTurn(TurnState.For(map, start.Before, actor), commands, before, start.Round);
                stillComing += waiting.Length;
                var first = TurnAdvisor.FirstInTurn(rules, start.Before, actor);
                wrong.AddRange(waiting
                    .Select(index => start.Before.Figures[index].ClassId)
                    .Where(summon => first(commands.Owners[summon]) > 0)
                    .Select(summon => $"{Path.GetFileName(journal)} round {start.Round}, {turn.Actor}'s turn: {summon}"));
            }
        }

        Assert.SkipWhen(stillComing == 0, "No saved journal has a turn with another character's summon still to act.");
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }
}
