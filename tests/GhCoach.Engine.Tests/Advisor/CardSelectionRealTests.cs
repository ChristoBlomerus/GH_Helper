using System.Diagnostics;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The card-selection advisor on every selection in your saved journals, with the real export (docs/phase-3-plan.md, P3-M5): none may throw,
/// the time each takes is reported against the plan's 3 s limit, and the pair you took is read against the ranking. Agreement with a player
/// is not accuracy (a player has reasons the score does not know, like the lost pile), so it is reported and not asserted. Skipped unless
/// GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set, like the other real tests.
/// </summary>
[Collection(LatencyCollection.Name)]
public sealed class CardSelectionRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const double LatencyLimitMilliseconds = 3000;
    private const double Percentile = 0.95;
    private const double AsGoodAs = 0.05;
    private const int Examples = 5;
    private const int BiggestHands = 3;
    private const int Slowest = 3;
    private const string BenchmarkVariable = "GHCOACH_BENCHMARKS";

    private sealed record Row(int Round, string ClassId, double Milliseconds, int Possible, int Cut, bool Complete, int? ChosenRank, CardPair? Chosen, CardPair Best);

    private string SavedJournals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    [Fact]
    public void Every_recorded_selection_is_advised_without_error_and_the_pair_you_took_is_read_against_it()
    {
        var rows = new List<Row>();
        var unavailable = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var recorded in Recorded())
            Advise(recorded, rows, unavailable);
        Assert.SkipWhen(rows.Count == 0, "None of the saved journals has a selection that can be advised.");

        Report(rows, unavailable);
        var times = rows.Select(row => row.Milliseconds).Order().ToList();
        var p95 = times[Math.Min(times.Count - 1, (int)Math.Ceiling(times.Count * Percentile) - 1)];
        Assert.True(p95 <= LatencyLimitMilliseconds, $"p95 is {p95:0} ms, over the plan's {LatencyLimitMilliseconds:0} ms");
    }

    /// <summary>One character's selection in a journal: the line, who chose, the two cards they took, and the journal it is in.</summary>
    private sealed record Recording(RecordedSelection Selection, string ClassId, System.Collections.Immutable.ImmutableArray<int> Chosen, IReadOnlyList<JournalEvent> Events)
    {
        public int HandSize => LiveState.From(Selection.Line).Players.First(player => player.ClassId == ClassId).HandCards.Length;
    }

    private IEnumerable<Recording> Recorded()
    {
        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            foreach (var selection in RecordedSelections.Of(events))
            {
                foreach (var (classId, chosen) in selection.Chosen)
                    yield return new Recording(selection, classId, chosen, events);
            }
        }
    }

    /// <summary>
    /// Where the time of the biggest hands goes: the search alone (the monsters are told to do nothing, so nothing is forecast), the least the
    /// advisor can do with the forecast (one turn for each pair), and the advisor as it runs. Reported only; set GHCOACH_BENCHMARKS to run it.
    /// </summary>
    [Fact]
    public void The_time_of_the_biggest_hands_is_split_between_the_search_and_the_forecast()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable(BenchmarkVariable) is null, $"Set {BenchmarkVariable} to report timings.");
        var biggest = Recorded().Where(recording => recording.HandSize >= 2).OrderByDescending(recording => recording.HandSize).Take(BiggestHands).ToList();
        Assert.SkipWhen(biggest.Count == 0, "None of the saved journals has a selection to time.");

        foreach (var recording in biggest)
        {
            Func<LiveBoard, MonsterReply> nothing = board => MonsterReply.Total(System.Collections.Immutable.ImmutableDictionary<string, double>.Empty);
            var search = Timed(recording, nothing, TimeSpan.MaxValue);
            var surveyOnly = Timed(recording, nothing, TimeSpan.Zero);
            var floor = Timed(recording, null, TimeSpan.Zero);
            var asRun = Timed(recording, null, CardSelectionAdvisor.DefaultBudget);
            output.WriteLine(
                $"round {recording.Selection.Round} {recording.ClassId}: {recording.HandSize} cards, {search.Advice.Ranked.Possible} pairs: all turns, no forecast {search.Milliseconds:0} ms; " +
                $"one turn a pair, no forecast {surveyOnly.Milliseconds:0} ms; one turn a pair with the forecast {floor.Milliseconds:0} ms; as run {asRun.Milliseconds:0} ms ({asRun.Advice.Ranked.Cut} cut)");
        }
    }

    /// <summary>
    /// Which cards make a hand slow: every pair of a hand that was slow in the report, searched alone for one turn with no forecast, and the
    /// cards the slowest pairs have in common. Reported only; set GHCOACH_BENCHMARKS to run it.
    /// </summary>
    [Fact]
    public void The_pairs_of_a_slow_hand_are_timed_one_by_one()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable(BenchmarkVariable) is null, $"Set {BenchmarkVariable} to report timings.");
        const int SlowHand = 9;
        var slow = Recorded().Where(recording => recording.HandSize == SlowHand && recording.Selection.Round == 2 && recording.ClassId == "PlagueheraldID").ToList();
        Assert.SkipWhen(slow.Count == 0, "None of the saved journals has the slow hand.");

        var asRunTimes = slow.Select(recording => Timed(recording, null, CardSelectionAdvisor.DefaultBudget)).ToList();
        var worst = asRunTimes.IndexOf(asRunTimes.MaxBy(timed => timed.Milliseconds));
        foreach (var (recording, position) in slow.Select((recording, position) => (recording, position)))
        {
            var asRun = asRunTimes[position];
            var buildClock = Stopwatch.StartNew();
            var boardReply = TurnAdvisor.MonstersReply(fixture.Database!, recording.Selection.Map!, recording.Events.Take(recording.Selection.EntriesBefore).ToList(), recording.Selection.Round);
            var buildMilliseconds = buildClock.Elapsed.TotalMilliseconds;
            buildClock.Restart();
            boardReply(recording.Selection.Board);
            var coldMilliseconds = buildClock.Elapsed.TotalMilliseconds;
            buildClock.Restart();
            boardReply(recording.Selection.Board);
            output.WriteLine(
                $"hand {position + 1} of {slow.Count}: as run {asRun.Milliseconds:0} ms, {asRun.Advice.Ranked.Cut} of {asRun.Advice.Ranked.Possible} pairs cut, " +
                $"{recording.Selection.Board.Figures.Count(figure => figure.Role == FigureRole.Monster)} monsters, {recording.Selection.EntriesBefore} lines of journal before it; " +
                $"the decks took {buildMilliseconds:0} ms, the board's forecast {coldMilliseconds:0} ms the first time and {buildClock.Elapsed.TotalMilliseconds:0} ms the second");
            if (position != worst)
                continue;

            var player = LiveState.From(recording.Selection.Line).Players.First(candidate => candidate.ClassId == recording.ClassId);
            var hand = player.HandCards.Select(id => fixture.Database!.AbilityCards[id]).ToList();
            var deck = player.ModifierDeck is { } modifiers ? DeckSummarizer.DrawGroups(modifiers, fixture.Database!.Modifiers) : [];
            var actor = recording.Selection.Board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == recording.ClassId);
            var start = TurnState.For(recording.Selection.Map!, recording.Selection.Board, actor);
            var commands = CommandRules.From(fixture.Database!);
            Func<LiveBoard, MonsterReply> nothing = board => MonsterReply.Total(System.Collections.Immutable.ImmutableDictionary<string, double>.Empty);

            var timed = new List<(int First, int Second, double Milliseconds)>();
            for (var i = 0; i < hand.Count; i++)
            {
                for (var j = i + 1; j < hand.Count; j++)
                {
                    var clock = Stopwatch.StartNew();
                    TurnSearch.RankWithin(start, hand[i], hand[j], deck, nothing, TimeSpan.Zero, commands);
                    timed.Add((hand[i].Id, hand[j].Id, clock.Elapsed.TotalMilliseconds));
                }
            }

            var reply = TurnAdvisor.MonstersReply(fixture.Database!, recording.Selection.Map!, recording.Events.Take(recording.Selection.EntriesBefore).ToList(), recording.Selection.Round);
            var forecastClock = Stopwatch.StartNew();
            reply(recording.Selection.Board);
            var cold = forecastClock.Elapsed.TotalMilliseconds;
            forecastClock.Restart();
            reply(recording.Selection.Board);
            output.WriteLine(
                $"the board as it stands has {recording.Selection.Board.Figures.Count(figure => figure.Role == FigureRole.Monster)} monsters; forecast of it {cold:0} ms the first time and {forecastClock.Elapsed.TotalMilliseconds:0} ms the second");
            var withForecast = Stopwatch.StartNew();
            var shared = new GreedyTurn.ExposureCache(reply);
            foreach (var (first, second) in new[] { (hand[0], hand[1]), (hand[2], hand[3]), (hand[4], hand[5]) })
            {
                withForecast.Restart();
                var ranked = TurnSearch.RankWithin(start, first, second, deck, shared.ReplyOf, TimeSpan.Zero, commands);
                output.WriteLine($"  {first.Id}+{second.Id} with the forecast: {withForecast.Elapsed.TotalMilliseconds:0} ms ({ranked.Weighed} of {ranked.Possible} turns)");
            }

            output.WriteLine($"round {recording.Selection.Round} {recording.ClassId}: {timed.Count} pairs, {timed.Sum(pair => pair.Milliseconds):0} ms one after the other, {timed.Count(pair => pair.Milliseconds > 100)} over 100 ms");
            foreach (var pair in timed.OrderByDescending(pair => pair.Milliseconds).Take(6))
                output.WriteLine($"  {pair.First}+{pair.Second}: {pair.Milliseconds:0} ms");
            foreach (var card in hand.Select(card => card.Id).OrderByDescending(id => timed.Where(pair => pair.First == id || pair.Second == id).Average(pair => pair.Milliseconds)).Take(4))
                output.WriteLine($"  card {card}: {timed.Where(pair => pair.First == card || pair.Second == card).Average(pair => pair.Milliseconds):0} ms a pair on average");
        }
    }

    private (SelectionAdvice Advice, double Milliseconds) Timed(Recording recording, Func<LiveBoard, MonsterReply>? reply, TimeSpan budget)
    {
        var clock = Stopwatch.StartNew();
        var advice = CardSelectionAdvisor.For(recording.Selection, recording.ClassId, fixture.Database!, recording.Events, reply, budget);
        return (advice, clock.Elapsed.TotalMilliseconds);
    }

    private void Advise(Recording recording, List<Row> rows, Dictionary<string, int> unavailable)
    {
        var (selection, classId, chosen, _) = recording;
        var clock = Stopwatch.StartNew();
        var advice = CardSelectionAdvisor.For(selection, classId, fixture.Database!, recording.Events);
        clock.Stop();
        if (advice.Unavailable is not null)
        {
            var reason = advice.Unavailable.Replace(classId, "<class>", StringComparison.Ordinal);
            unavailable[reason] = unavailable.GetValueOrDefault(reason) + 1;
            return;
        }

        var pairs = advice.Ranked.Pairs;
        // A hand of one card or none has no pair to read the choice against: only its rests are advised (§3r).
        if (pairs.IsEmpty)
        {
            unavailable["rests only"] = unavailable.GetValueOrDefault("rests only") + 1;
            return;
        }

        var index = pairs.ToList().FindIndex(pair => Same(pair, chosen));
        rows.Add(new Row(selection.Round, classId, clock.Elapsed.TotalMilliseconds, advice.Ranked.Possible, advice.Ranked.Cut, advice.Ranked.Complete, index < 0 ? null : index + 1, index < 0 ? null : pairs[index], pairs[0]));
    }

    private static bool Same(CardPair pair, System.Collections.Immutable.ImmutableArray<int> chosen) =>
        chosen.Length == 2 && new[] { pair.First.Id, pair.Second.Id }.Order().SequenceEqual(chosen.Order());

    private void Report(List<Row> rows, Dictionary<string, int> unavailable)
    {
        var times = rows.Select(row => row.Milliseconds).Order().ToList();
        output.WriteLine($"{rows.Count} selections advised: median {times[times.Count / 2]:0} ms, p95 {times[Math.Min(times.Count - 1, (int)Math.Ceiling(times.Count * Percentile) - 1)]:0} ms, slowest {times[^1]:0} ms; {rows.Count(row => row.Complete)} weighed every pair in full, {rows.Count(row => row.Cut > 0)} had some pairs cut short ({rows.Sum(row => row.Cut)} of {rows.Sum(row => row.Possible)} pairs)");
        output.WriteLine($"  pairs per hand: {rows.Min(row => row.Possible)} to {rows.Max(row => row.Possible)}, {rows.Average(row => row.Possible):0.0} on average");

        var weighed = rows.Where(row => row.Chosen is not null).ToList();
        output.WriteLine($"  the pair you took was weighed in {weighed.Count} of them: first in {weighed.Count(row => row.ChosenRank == 1)}, in the top three in {weighed.Count(row => row.ChosenRank <= 3)}; on average rank {(weighed.Count == 0 ? 0 : weighed.Average(row => row.ChosenRank!.Value)):0.0} of {(weighed.Count == 0 ? 0 : weighed.Average(row => row.Possible)):0.0}");
        output.WriteLine($"  its score is within {AsGoodAs} of the best in {weighed.Count(row => row.Best.Score - row.Chosen!.Score <= AsGoodAs)}; the gap to the best averages {(weighed.Count == 0 ? 0 : weighed.Average(row => row.Best.Score - row.Chosen!.Score)):0.00}");
        foreach (var row in rows.OrderByDescending(row => row.Milliseconds).Take(Slowest))
            output.WriteLine($"  slow: round {row.Round} {row.ClassId}: {row.Milliseconds:0} ms for {row.Possible} pairs, {row.Cut} cut short");
        foreach (var reason in unavailable.OrderByDescending(pair => pair.Value))
            output.WriteLine($"  not advised {reason.Value,3}: {reason.Key}");

        foreach (var row in weighed.OrderByDescending(row => row.Best.Score - row.Chosen!.Score).Take(Examples))
        {
            output.WriteLine($"  round {row.Round} {row.ClassId}: took {Describe(row.Chosen!)} (rank {row.ChosenRank} of {row.Possible}, score {row.Chosen!.Score:+0.0;-0.0})");
            output.WriteLine($"{"",31}best {Describe(row.Best)} (score {row.Best.Score:+0.0;-0.0})");
        }
    }

    private static string Describe(CardPair pair) =>
        $"{pair.First.Id}+{pair.Second.Id} at initiative {pair.Initiative}: " +
        string.Join("; ", pair.Best.Halves.Select(half => $"{half.CardId} {half.Slot}: {string.Join(", ", half.Steps.Concat(half.Commanded.SelectMany(commanded => commanded.Steps)))}"));
}
