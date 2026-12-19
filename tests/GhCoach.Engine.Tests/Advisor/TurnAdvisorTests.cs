using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Advising on a turn the journal recorded: its two cards, the board it started on, the modifier deck, the monsters' reply (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class TurnAdvisorTests
{
    private const int Strike = 11;
    private const int Step = 12;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase, string round = "[11,12]", int oozeHealth = 2, int oozeAt = 1) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'KnightID','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],"
            + $"'longResting':false,'round':{round}}}],'heroSummons':[],"
            + $"'monsters':[{{'faction':'enemy','class':'OozeID','level':1,'tile':[{oozeAt},0],'conditions':[],'guid':'g1','health':{oozeHealth},'maxHealth':5}}]}}");

    private static string Started(int card) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{card},"
            + "'ActorClassID':'KnightID','ActorType':'Player','AbilityType':'Move','Round':1}}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static RulesDatabase Rules(params AbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: cards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static readonly AbilityCard StrikeCard = new(Strike, "KnightID", "$strike$", "1", 30, CardPile.Discard, CardPile.Discard, Half("Attack", 2), Half("Move", 1));

    private static readonly AbilityCard StepCard = new(Step, "KnightID", "$step$", "1", 40, CardPile.Discard, CardPile.Discard, Half("Attack", 1), Half("Move", 2));

    private static RecordedTurn TurnOf(params string[] lines)
    {
        var history = JournalReader.Read(lines).Events;
        return Assert.Single(RecordedTurns.Of(RecordedHalfExtractor.Extract(history)));
    }

    private static IReadOnlyList<JournalEvent> History(params string[] lines) => JournalReader.Read(lines).Events;

    private static string[] Journal(string live) => [Corridor, live, Started(Strike), Live("EndTurn")];

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    [Fact]
    public void A_recorded_turn_is_advised_from_the_two_cards_the_character_chose_and_the_board_it_started_on()
    {
        var lines = Journal(Live("ActionSelection"));

        var advice = TurnAdvisor.For(TurnOf(lines), Rules(StrikeCard, StepCard), History(lines), NoReply);

        Assert.Null(advice.Unavailable);
        Assert.Equal([Strike, Step], advice.Cards.Select(card => card.Id));
        var best = advice.Options[0];
        Assert.Equal((2.0, 1.0), (best.Damage, best.Kills));
        Assert.Contains(best.Halves, half => half.CardId == Strike && half.Slot == HalfSlot.Top);
    }

    [Fact]
    public void The_monsters_reply_is_asked_of_the_board_the_turn_would_leave()
    {
        var lines = Journal(Live("ActionSelection"));
        var boards = new List<LiveBoard>();

        MonsterReply Reply(LiveBoard board)
        {
            boards.Add(board);
            return MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("KnightID", 2.0 * board.Figures.Count(f => f.Role == FigureRole.Monster)));
        }

        var advice = TurnAdvisor.For(TurnOf(lines), Rules(StrikeCard, StepCard), History(lines), Reply);

        Assert.NotEmpty(boards);
        Assert.Equal(0.0, advice.Options[0].Exposure, precision: 9); // the ooze it kills has no reply
        Assert.Contains(advice.Options, option => option.Exposure > 0);
    }

    [Fact]
    public void The_search_moves_for_an_attack_the_greedy_baseline_leaves_out_of_reach()
    {
        // The ooze is three hexes away: only the Step card's Move 2 followed by the Strike card's Attack 2 reaches it.
        var lines = Journal(Live("ActionSelection", oozeHealth: 9, oozeAt: 3));
        var turn = TurnOf(lines);
        var rules = Rules(StrikeCard, StepCard);

        var searched = TurnAdvisor.For(turn, rules, History(lines), NoReply);
        var greedy = TurnAdvisor.For(turn, rules, History(lines), NoReply, greedy: true);

        Assert.Equal(0.0, greedy.Options[0].Damage, precision: 9);
        Assert.Equal(2.0, searched.Options[0].Damage, precision: 9);
    }

    [Fact]
    public void Without_a_map_line_there_is_no_advice_and_it_says_why()
    {
        var lines = new[] { Live("ActionSelection"), Started(Strike), Live("EndTurn") };

        var advice = TurnAdvisor.For(TurnOf(lines), Rules(StrikeCard, StepCard), History(lines), NoReply);

        Assert.Empty(advice.Options);
        Assert.Contains("map", advice.Unavailable);
    }

    [Fact]
    public void A_card_the_rules_do_not_have_is_named()
    {
        var lines = Journal(Live("ActionSelection"));

        var advice = TurnAdvisor.For(TurnOf(lines), Rules(StrikeCard), History(lines), NoReply);

        Assert.Empty(advice.Options);
        Assert.Contains($"card {Step}", advice.Unavailable);
    }

    [Fact]
    public void A_turn_with_other_than_two_cards_chosen_is_not_advised()
    {
        var lines = Journal(Live("ActionSelection", round: "[11]"));

        var advice = TurnAdvisor.For(TurnOf(lines), Rules(StrikeCard, StepCard), History(lines), NoReply);

        Assert.Empty(advice.Options);
        Assert.Contains("two", advice.Unavailable);
    }
}

/// <summary>
/// The advisor on every turn in your saved journals, with the real export: none may throw, and the time each takes is reported against the
/// plan's 3 s limit (docs/phase-3-plan.md §4). Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set, like the golden test.
/// </summary>
[Collection(LatencyCollection.Name)]
public sealed class TurnAdvisorRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const double LatencyLimitMilliseconds = 3000;
    private const double Percentile = 0.95;

    private const double WorthMentioning = 0.05;
    private const double SameScore = 1e-6;

    /// <summary>The folder of saved journals; the test is skipped when it, or the real export, is not there.</summary>
    private string SavedJournals()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        return directory!;
    }

    [Fact]
    public void The_search_is_read_against_the_greedy_baseline_on_every_recorded_turn()
    {
        var pairs = new List<(TurnAdvice Searched, TurnAdvice Greedy)>();
        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(events)))
            {
                // No clock: both weigh every option, so the comparison is the same on every run and every machine.
                var searched = TurnAdvisor.For(turn, fixture.Database!, events, budget: TimeSpan.MaxValue);
                if (searched.Unavailable is not null)
                    continue;
                pairs.Add((searched, TurnAdvisor.For(turn, fixture.Database!, events, budget: TimeSpan.MaxValue, greedy: true)));
            }
        }
        Assert.SkipWhen(pairs.Count == 0, "None of the saved journals has a turn that can be advised.");

        var finished = pairs.Where(pair => pair.Searched.Complete && pair.Greedy.Complete).ToList();
        var changed = pairs.Where(pair => TopTurn(pair.Searched) != TopTurn(pair.Greedy)).ToList();
        var better = finished.Where(pair => Top(pair.Searched).Score > Top(pair.Greedy).Score + WorthMentioning).ToList();
        var worse = finished.Where(pair => Top(pair.Searched).Score < Top(pair.Greedy).Score - SameScore).ToList();

        output.WriteLine($"{pairs.Count} turns, each weighed in full by both; the top turn changed in {changed.Count}");
        output.WriteLine($"  search scores more by {WorthMentioning}+ in {better.Count} of the {finished.Count} (on average {(better.Count == 0 ? 0 : better.Average(pair => Top(pair.Searched).Score - Top(pair.Greedy).Score)):0.00}), less in {worse.Count}");
        output.WriteLine($"  damage and healing: search finds more in {pairs.Count(pair => Benefit(Top(pair.Searched)) > Benefit(Top(pair.Greedy)) + WorthMentioning)}, less in {pairs.Count(pair => Benefit(Top(pair.Searched)) < Benefit(Top(pair.Greedy)) - WorthMentioning)}");
        foreach (var pair in pairs.OrderByDescending(pair => Top(pair.Searched).Score - Top(pair.Greedy).Score).Take(5))
        {
            output.WriteLine($"  round {pair.Searched.Turn.Round} {pair.Searched.Turn.Actor}: search {Top(pair.Searched).Score:+0.0;-0.0}: {TopTurn(pair.Searched)}");
            output.WriteLine($"{"",31}greedy {Top(pair.Greedy).Score:+0.0;-0.0}: {TopTurn(pair.Greedy)}");
        }

        Assert.True(worse.Count == 0, $"{worse.Count} turns the search scored lower than the baseline though both weighed every option");
    }

    /// <summary>
    /// What weighing the kills is worth on your recorded turns: the best turn with each monster counted for the chance it is alive, against the
    /// best turn when the board only shows the likelier outcome of each attack. Report only: neither is the right answer, they differ in how
    /// they treat a monster the turn may kill.
    /// </summary>
    [Fact]
    public void Weighing_the_kills_is_read_against_the_likelier_board_on_every_recorded_turn()
    {
        var pairs = new List<(TurnAdvice Weighed, TurnAdvice Likelier)>();
        foreach (var journal in Directory.EnumerateFiles(SavedJournals(), "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(events)))
            {
                if (turn.Start.Map is not { } map)
                    continue;
                var reply = TurnAdvisor.MonstersReply(fixture.Database!, map, events.Take(turn.Start.EntriesBefore).ToList(), turn.Round);
                var weighed = TurnAdvisor.For(turn, fixture.Database!, events, reply, TimeSpan.MaxValue);
                if (weighed.Unavailable is not null)
                    continue;
                var likelier = TurnAdvisor.For(turn, fixture.Database!, events, board => reply(board) with { ByMonster = null }, TimeSpan.MaxValue);
                pairs.Add((weighed, likelier));
            }
        }
        Assert.SkipWhen(pairs.Count == 0, "None of the saved journals has a turn that can be advised.");

        var differ = pairs.Where(pair => TopTurn(pair.Weighed) != TopTurn(pair.Likelier)).ToList();
        output.WriteLine($"{pairs.Count} turns, each weighed in full both ways; the best turn differs in {differ.Count}");
        foreach (var pair in differ.Take(6))
        {
            output.WriteLine($"  round {pair.Weighed.Turn.Round} {pair.Weighed.Turn.Actor}: kills weighed {Top(pair.Weighed).Score:+0.0;-0.0}: {TopTurn(pair.Weighed)}");
            output.WriteLine($"{"",31}likelier board {Top(pair.Likelier).Score:+0.0;-0.0}: {TopTurn(pair.Likelier)}");
        }
    }

    private static TurnOption Top(TurnAdvice advice) => advice.Options[0];

    private static double Benefit(TurnOption option) => option.Damage + option.Healing;

    private static string TopTurn(TurnAdvice advice) =>
        string.Join("; ", Top(advice).Halves.Select(half => $"{half.CardId} {half.Slot}: {string.Join(", ", half.Steps.Concat(half.Commanded.SelectMany(commanded => commanded.Steps)))}"));

    [Fact]
    public void Every_recorded_turn_is_advised_without_error_and_within_the_time_limit()
    {
        var directory = SavedJournals();

        var timings = new List<Timing>();
        var unavailable = new List<string>();
        foreach (var journal in Directory.EnumerateFiles(directory, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            var advised = 0;
            foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(events)))
            {
                var timing = Advise(turn, events);
                if (timing.Advice.Unavailable is { } reason)
                {
                    unavailable.Add(reason.StartsWith("card ", StringComparison.Ordinal) ? "a card is not in the rules" : reason.Contains("cards chosen", StringComparison.Ordinal) ? "not two cards chosen" : reason);
                    continue;
                }
                Assert.NotEmpty(timing.Advice.Options);
                advised++;
                timings.Add(timing);
            }
            output.WriteLine($"{Path.GetFileName(journal)}: {advised} turns advised");
        }

        Assert.SkipWhen(timings.Count == 0, "None of the saved journals has a turn that can be advised.");
        var times = timings.Select(timing => timing.Total).Order().ToList();
        var p95 = times[Math.Min(times.Count - 1, (int)Math.Ceiling(Percentile * times.Count) - 1)];
        output.WriteLine($"{times.Count} turns: median {times[times.Count / 2]:0} ms, p95 {p95:0} ms, slowest {times[^1]:0} ms");
        var cut = timings.Where(timing => !timing.Advice.Complete).ToList();
        output.WriteLine($"  {timings.Count - cut.Count} turns weighed every option; {cut.Count} ran out of time after {(cut.Count == 0 ? 0 : cut.Average(timing => timing.Advice.Options.Length)):0.#} of {(cut.Count == 0 ? 0 : cut.Average(timing => timing.Advice.Possible)):0.#} options on average");
        ReportWhatTheBestTurnsRestOn(timings.Select(timing => timing.Advice).ToList());
        foreach (var slow in timings.OrderByDescending(timing => timing.Total).Take(5))
            output.WriteLine($"  slow: round {slow.Advice.Turn.Round} {slow.Advice.Turn.Actor}: {slow.Total:0} ms = decks {slow.Decks:0} + {slow.Forecasts} forecasts {slow.Forecast:0} + the rest {slow.Total - slow.Decks - slow.Forecast:0}; {slow.Advice.Turn.Start.Before.Figures.Count(f => f.Role == FigureRole.Monster)} monsters");
        foreach (var group in unavailable.GroupBy(reason => reason).OrderByDescending(group => group.Count()))
            output.WriteLine($"  not advised {group.Count(),3}: {group.Key}");

        Assert.True(p95 <= LatencyLimitMilliseconds, $"p95 was {p95:0} ms, over the {LatencyLimitMilliseconds:0} ms limit.");
    }

    private const double SureEnough = 0.05;

    /// <summary>
    /// What the best turns lean on that the search simplifies or leaves unpriced: how many hit a monster with a kill chance that is neither
    /// near nothing nor near certain (the board takes the likelier outcome), and the effect types the best turns give up or leave out.
    /// </summary>
    private void ReportWhatTheBestTurnsRestOn(IReadOnlyList<TurnAdvice> advised)
    {
        var tops = advised.Select(Top).ToList();
        var uncertain = tops.Count(top => Values(top).SelectMany(value => value.Hits).Any(hit => hit.KillChance is > SureEnough and < 1 - SureEnough));
        output.WriteLine($"  {uncertain} of {tops.Count} best turns hit a monster with a kill chance between {SureEnough:P0} and {1 - SureEnough:P0}");

        var inBest = tops.SelectMany(top => top.Unpriced).GroupBy(type => type).OrderByDescending(group => group.Count());
        output.WriteLine($"  effects not priced in the best turns: {string.Join(", ", inBest.Select(group => $"{group.Key} {group.Count()}"))}");
        var inAny = advised.SelectMany(advice => advice.Options).SelectMany(option => option.Unpriced).GroupBy(type => type).OrderByDescending(group => group.Count());
        output.WriteLine($"  effects not priced in any turn weighed: {string.Join(", ", inAny.Select(group => $"{group.Key} {group.Count()}"))}");
    }

    private static IEnumerable<PlayValue> Values(TurnOption option) =>
        option.Halves.SelectMany(half => half.Commanded.Select(commanded => commanded.Value).Prepend(half.Value));

    private sealed record Timing(TurnAdvice Advice, double Total, double Decks, int Forecasts, double Forecast);

    /// <summary>Advises on a turn with the same monster reply the advisor uses, timed in its parts.</summary>
    private Timing Advise(RecordedTurn turn, ImmutableArray<JournalEvent> events)
    {
        var total = System.Diagnostics.Stopwatch.StartNew();
        if (turn.Start.Map is not { } map)
            return new Timing(TurnAdvisor.For(turn, fixture.Database!, events), total.Elapsed.TotalMilliseconds, 0, 0, 0);

        var decks = System.Diagnostics.Stopwatch.StartNew();
        var reply = TurnAdvisor.MonstersReply(fixture.Database!, map, events.Take(turn.Start.EntriesBefore).ToList(), turn.Round);
        decks.Stop();

        var forecasts = 0;
        var forecast = TimeSpan.Zero;
        MonsterReply Counted(LiveBoard board)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var result = reply(board);
            forecast += clock.Elapsed;
            forecasts++;
            return result;
        }

        var advice = TurnAdvisor.For(turn, fixture.Database!, events, Counted);
        return new Timing(advice, total.Elapsed.TotalMilliseconds, decks.Elapsed.TotalMilliseconds, forecasts, forecast.TotalMilliseconds);
    }
}
