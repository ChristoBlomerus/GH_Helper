using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// On the boards in your saved journals, with the real export (docs/phase-3-plan.md §3h, Step 2): forecasting one monster alone gives
/// exactly its row of the whole forecast, and a Stun, Disarm, Immobilize or Muddle on it changes no other monster's row, which is what lets
/// the advisor forecast only the monster a card changes. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.
/// </summary>
public sealed class ForecastAloneRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const int BoardsPerJournal = 6;
    private const int MonstersChangedPerBoard = 2;
    private const double Exact = 1e-12;

    private static readonly string[] Conditions = ["Stun", "Disarm", "Immobilize", "Muddle"];

    [Fact]
    public void Each_monster_alone_is_its_row_of_the_whole_forecast_with_or_without_a_condition_on_it()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        int boards = 0, rows = 0, changed = 0;
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var (map, board, decks) in SampleBoards(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                var whole = Forecast(map, board, decks);
                if (whole.Monsters.IsEmpty)
                    continue;
                boards++;

                foreach (var row in whole.Monsters)
                {
                    AssertSameShare(row, Assert.Single(Forecast(map, board, decks, row.Figure).Monsters));
                    rows++;
                }

                foreach (var row in whole.Monsters.Take(MonstersChangedPerBoard))
                {
                    foreach (var condition in Conditions)
                    {
                        var figure = board.Figures[row.Figure];
                        if (figure.Has(condition))
                            continue;
                        var conditioned = board with { Figures = board.Figures.SetItem(row.Figure, figure with { Conditions = figure.Conditions.Add(condition) }) };
                        var after = Forecast(map, conditioned, decks);
                        var alone = Forecast(map, conditioned, decks, row.Figure);

                        foreach (var other in whole.Monsters.Where(other => other.Figure != row.Figure))
                            AssertSameShare(other, after.Monsters.Single(candidate => candidate.Figure == other.Figure));
                        var own = after.Monsters.Where(candidate => candidate.Figure == row.Figure).ToList();
                        Assert.Equal(own.Count, alone.Monsters.Length);
                        for (var index = 0; index < own.Count; index++)
                            AssertSameShare(own[index], alone.Monsters[index]);
                        changed++;
                    }
                }
            }
        }

        Assert.SkipWhen(boards == 0, "None of the saved journals has a board with a monster that reaches someone.");
        output.WriteLine($"{boards} boards, {rows} rows forecast alone, {changed} boards with a condition on one monster");
    }

    [Fact]
    public void Health_changes_nothing_the_advisor_reads_on_the_boards_in_your_journals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var boards = 0;
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var (map, board, decks) in SampleBoards(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                var before = Forecast(map, board, decks);
                if (before.Monsters.IsEmpty)
                    continue;
                boards++;

                var after = Forecast(map, board with { Figures = [.. board.Figures.Select(figure => figure with { Health = 1 })] }, decks);

                Assert.Equal(before.Targets.Select(target => (target.ClassId, target.Expected)), after.Targets.Select(target => (target.ClassId, target.Expected)));
                Assert.Equal(before.Monsters.Length, after.Monsters.Length);
                foreach (var (row, same) in before.Monsters.Zip(after.Monsters))
                    AssertSameShare(row, same);
            }
        }

        Assert.SkipWhen(boards == 0, "None of the saved journals has a board with a monster that reaches someone.");
        output.WriteLine($"{boards} boards forecast again with every figure on 1 health");
    }

    [Fact]
    public void A_condition_on_the_party_other_than_Poison_changes_nothing_the_advisor_reads_on_the_boards_in_your_journals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        string[] conditions = ["Strengthen", "Muddle", "Stun", "Disarm", "Immobilize", "Wound", "Invisible"];
        var boards = 0;
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var (map, board, decks) in SampleBoards(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                var before = Forecast(map, board, decks);
                if (before.Monsters.IsEmpty)
                    continue;
                boards++;

                var conditioned = board with
                {
                    Figures = [.. board.Figures.Select(figure => figure.Role == FigureRole.Monster
                        ? figure
                        : figure with { Conditions = [.. figure.Conditions.Union(conditions)] })],
                };
                var after = Forecast(map, conditioned, decks);

                Assert.Equal(before.Targets.Select(target => (target.ClassId, target.Expected)), after.Targets.Select(target => (target.ClassId, target.Expected)));
                Assert.Equal(before.Monsters.Length, after.Monsters.Length);
                foreach (var (row, same) in before.Monsters.Zip(after.Monsters))
                    AssertSameShare(row, same);
            }
        }

        Assert.SkipWhen(boards == 0, "None of the saved journals has a board with a monster that reaches someone.");
        output.WriteLine($"{boards} boards forecast again with {string.Join(", ", conditions)} on every player and summon");
    }

    [Fact]
    public void Each_monsters_card_parts_average_to_its_share_on_the_boards_in_your_journals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        int boards = 0, monsters = 0;
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var (map, board, decks) in SampleBoards(JournalReader.Read(File.ReadLines(journal)).Events))
            {
                var forecast = Forecast(map, board, decks);
                if (forecast.Monsters.IsEmpty)
                    continue;
                boards++;

                var shares = forecast.Monsters.ToDictionary(share => share.Figure);
                foreach (var monster in forecast.ByCard)
                {
                    monsters++;
                    var share = shares.GetValueOrDefault(monster.Figure);
                    var classes = monster.Parts.SelectMany(part => part.Expected.Keys).Union(share?.Expected.Keys ?? []);
                    foreach (var classId in classes)
                        Assert.Equal(share?.Expected.GetValueOrDefault(classId) ?? 0, monster.Parts.Average(part => part.Expected.GetValueOrDefault(classId)), 1e-9);
                    foreach (var (classId, byDistance) in share?.Attacks ?? System.Collections.Immutable.ImmutableDictionary<string, System.Collections.Immutable.ImmutableDictionary<int, double>>.Empty)
                    {
                        foreach (var (distance, count) in byDistance)
                            Assert.Equal(count, monster.Parts.Average(part => part.Attacks.TryGetValue(classId, out var found) ? found.GetValueOrDefault(distance) : 0), 1e-9);
                    }
                }
                Assert.All(shares.Keys, figure => Assert.Contains(forecast.ByCard, monster => monster.Figure == figure));
            }
        }

        Assert.SkipWhen(boards == 0, "None of the saved journals has a board with a monster that reaches someone.");
        output.WriteLine($"{boards} boards, {monsters} monsters' card parts average to their shares");
    }

    private ThreatForecast Forecast(BoardMap map, LiveBoard board, MonsterDeckTracker decks, int? only = null) =>
        ThreatForecaster.Forecast(fixture.Database!, map, board, decks, MonsterRules.Observed, only: only is { } monster ? new HashSet<int> { monster } : null);

    /// <summary>Up to <see cref="BoardsPerJournal"/> live lines spread through the journal, each with the map before it and the decks as they stand there.</summary>
    private IEnumerable<(BoardMap Map, LiveBoard Board, MonsterDeckTracker Decks)> SampleBoards(IReadOnlyList<JournalEvent> events)
    {
        var lives = new List<(int At, int MapAt)>();
        var mapAt = -1;
        for (var index = 0; index < events.Count; index++)
        {
            if (events[index].Kind == JournalKind.Map)
                mapAt = index;
            else if (events[index].Kind == JournalKind.Live && mapAt >= 0)
                lives.Add((index, mapAt));
        }

        var step = Math.Max(1, lives.Count / BoardsPerJournal);
        for (var pick = step / 2; pick < lives.Count; pick += step)
        {
            var (at, map) = lives[pick];
            var board = LiveBoard.From(events[at]);
            yield return (BoardMap.From(events[map]), board, MonsterDeckTracker.From(fixture.Database!, [.. events.Take(at)], board.Round));
        }
    }

    private static void AssertSameShare(MonsterShare expected, MonsterShare actual)
    {
        Assert.Equal((expected.Figure, expected.ClassId), (actual.Figure, actual.ClassId));
        Assert.Equal(expected.Expected.Keys.Order(), actual.Expected.Keys.Order());
        foreach (var (target, damage) in expected.Expected)
            Assert.Equal(damage, actual.Expected[target], Exact);
        Assert.Equal(expected.Attacks.Keys.Order(), actual.Attacks.Keys.Order());
        foreach (var (target, byDistance) in expected.Attacks)
        {
            Assert.Equal(byDistance.Keys.Order(), actual.Attacks[target].Keys.Order());
            foreach (var (distance, count) in byDistance)
                Assert.Equal(count, actual.Attacks[target][distance], Exact);
        }
    }
}
