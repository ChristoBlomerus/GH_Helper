using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>Two cards to take into the round, which of them leads, and the best turn they then allow.</summary>
public sealed record CardPair(AbilityCard First, AbilityCard Second, TurnOption Best)
{
    /// <summary>The card to lead with, whose initiative the character acts at; the lower of the two when the monsters' timing was not weighed.</summary>
    public AbilityCard Lead { get; init; } = Second.Initiative < First.Initiative ? Second : First;

    /// <summary>The damage expected before the turn at this lead, which <see cref="TurnOption.Exposure"/> includes and the score takes off.</summary>
    public double TakenBefore { get; init; }

    /// <summary>How each monster deck splits around the lead; empty when the timing was not weighed.</summary>
    public ImmutableSortedDictionary<string, DeckSplit> Timing { get; init; } = ImmutableSortedDictionary<string, DeckSplit>.Empty;

    /// <summary>The best turn's score: damage and healing, less the damage expected to come, before the turn and after it.</summary>
    public double Score => Best.Score;

    /// <summary>The leading card's initiative.</summary>
    public int Initiative => Lead.Initiative;
}

/// <summary>
/// The board a pair is weighed on when one of its cards leads, and what the monsters still do about it (docs/phase-3-plan.md §3i, items 8
/// to 12).
/// </summary>
/// <param name="Signature">Leads with the same signature come to the same board and monsters, so a pair is weighed once for them.</param>
/// <param name="Start">The board the turn starts on.</param>
/// <param name="Reply">What the monsters still do after a turn at this lead, on a board the turn leaves.</param>
public sealed record LeadStart(string Signature, TurnState Start, Func<LiveBoard, MonsterReply> Reply)
{
    /// <summary>The damage the party is expected to take before the turn, which the turn cannot change.</summary>
    public double TakenBefore { get; init; }

    /// <summary>How each monster deck splits around the lead; empty when the timing was not weighed.</summary>
    public ImmutableSortedDictionary<string, DeckSplit> Timing { get; init; } = ImmutableSortedDictionary<string, DeckSplit>.Empty;
}

/// <summary>The pairs that were weighed, best first, and how many pairs the hand allows.</summary>
/// <param name="Cut">How many of the weighed pairs had their own search stopped short by the time: their score is that of the best turn found, which a longer search might have beaten.</param>
public sealed record RankedPairs(ImmutableArray<CardPair> Pairs, int Weighed, int Possible, int Cut = 0)
{
    /// <summary>False when the time ran out first: a pair was not weighed, or was weighed by less than all of its turns, so the best pair may rank lower than it should.</summary>
    public bool Complete => Weighed == Possible && Cut == 0;
}

/// <summary>
/// Which two cards to take into the round (docs/phase-3-plan.md, P3-M5). Every pair of the hand is scored by the best turn it allows, as
/// <see cref="TurnSearch"/> finds it; the pair that can do the most comes first. With the monsters' timing (<see cref="RankByLead"/>), each
/// pair is weighed with each of its cards leading, on the board that lead starts on (§3i, item 12), and keeps the better. The pairs that
/// share a lead's start share one record of what the monsters would do to each board, so a board two pairs come to is asked about once.
/// </summary>
/// <remarks>
/// Not weighed: the cards a pair puts in the lost pile or the turns it leaves in the deck, a long rest, and what the other characters will
/// do. The score is the turn's, no more.
/// </remarks>
public static class CardSelection
{
    /// <summary>How many threads weigh pairs when the caller does not say: half the machine's, so that the game keeps the rest.</summary>
    public static int DefaultWorkers => Math.Max(1, Environment.ProcessorCount / 2);

    /// <summary><see cref="RankWithin(TurnState, IReadOnlyList{AbilityCard}, ImmutableArray{DeckGroup}, Func{LiveBoard, MonsterReply}, TimeSpan, CommandRules?, int?)"/> for a reply that is only the damage to each party class.</summary>
    public static RankedPairs RankWithin(
        TurnState start,
        IReadOnlyList<AbilityCard> hand,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        TimeSpan budget,
        CommandRules? commands = null,
        int? workers = null) =>
        RankWithin(start, hand, deck, MonsterReply.Totals(exposureOf), budget, commands, workers);

    /// <summary>
    /// As the other overloads, with each pair weighed from the start <paramref name="startAt"/> gives the lower of its two initiatives. It is
    /// asked once for each pair, from several threads.
    /// </summary>
    public static RankedPairs RankWithin(
        Func<int, TurnState> startAt,
        IReadOnlyList<AbilityCard> hand,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands = null,
        int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(startAt);
        ArgumentNullException.ThrowIfNull(hand);
        ArgumentNullException.ThrowIfNull(monstersReply);

        return Rank(hand, pair => LowerFirst(pair)[..1].ConvertAll(card => (card, new LeadStart("", startAt(card.Initiative), monstersReply))), deck, budget, commands, workers);
    }

    /// <summary>
    /// The pairs of <paramref name="hand"/>, best first, each weighed with each of its cards leading, from the start
    /// <paramref name="startAt"/> gives that card's initiative, and kept at the better lead; of leads that do as well, the lower. Two leads
    /// with the same <see cref="LeadStart.Signature"/> are weighed once. <paramref name="startAt"/> is asked from several threads.
    /// </summary>
    public static RankedPairs RankByLead(
        Func<int, LeadStart> startAt,
        IReadOnlyList<AbilityCard> hand,
        ImmutableArray<DeckGroup> deck,
        TimeSpan budget,
        CommandRules? commands = null,
        int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(startAt);
        ArgumentNullException.ThrowIfNull(hand);

        return Rank(
            hand,
            pair => [.. LowerFirst(pair).Select(card => (card, Start: startAt(card.Initiative))).DistinctBy(lead => lead.Start.Signature, StringComparer.Ordinal)],
            deck,
            budget,
            commands,
            workers);
    }

    /// <summary>The two cards of a pair, the one with the lower initiative first; of two with the same, the first.</summary>
    private static List<AbilityCard> LowerFirst((AbilityCard First, AbilityCard Second) pair) =>
        pair.Second.Initiative < pair.First.Initiative ? [pair.Second, pair.First] : [pair.First, pair.Second];

    /// <summary>
    /// The pairs weighed, each by the leads <paramref name="leadsOf"/> gives it, in the order they are preferred when they do as well. Each
    /// pair and lead is searched on its own, for an equal share of the time left; a pair is cut when any of its searches was.
    /// </summary>
    private static RankedPairs Rank(
        IReadOnlyList<AbilityCard> hand,
        Func<(AbilityCard First, AbilityCard Second), List<(AbilityCard Lead, LeadStart Start)>> leadsOf,
        ImmutableArray<DeckGroup> deck,
        TimeSpan budget,
        CommandRules? commands,
        int? workers)
    {
        var pairs = PairsOf(hand);
        var clock = Stopwatch.StartNew();
        ParallelOptions Across(int jobs) => new() { MaxDegreeOfParallelism = Math.Clamp(workers ?? DefaultWorkers, 1, Math.Max(1, jobs)) };

        var leads = new List<(AbilityCard Lead, LeadStart Start)>[pairs.Count];
        Parallel.For(0, pairs.Count, Across(pairs.Count), index => leads[index] = leadsOf(pairs[index]));
        var jobs = Enumerable.Range(0, pairs.Count)
            .SelectMany(index => leads[index].Select(lead => (Pair: index, lead.Lead, lead.Start)))
            .ToList();

        // Each job writes to its own place, so the threads share nothing but the caches (which are safe to share) and the order it ends in is the same.
        var exposures = new ConcurrentDictionary<string, GreedyTurn.ExposureCache>(StringComparer.Ordinal);
        var best = new TurnOption?[jobs.Count];
        var isCut = new bool[jobs.Count];
        var started = 0;
        var across = Across(jobs.Count);
        Parallel.For(0, jobs.Count, across, job =>
        {
            var (pair, _, start) = jobs[job];
            var left = jobs.Count - Interlocked.Increment(ref started) + 1;
            var exposure = exposures.GetOrAdd(start.Signature, _ => new GreedyTurn.ExposureCache(start.Reply));
            var share = ShareOf(budget, clock.Elapsed, left, across.MaxDegreeOfParallelism);
            var turns = TurnSearch.RankWithin(start.Start, pairs[pair].First, pairs[pair].Second, deck, exposure.ReplyOf, share, commands);
            if (turns.Options.IsEmpty)
                return;
            best[job] = Counting(turns.Options[0], start.TakenBefore);
            isCut[job] = !turns.Complete;
        });

        var weighed = new List<CardPair>();
        var cutPairs = 0;
        foreach (var byPair in Enumerable.Range(0, jobs.Count).Where(job => best[job] is not null).GroupBy(job => jobs[job].Pair))
        {
            var chosen = GreedyTurn.BestFirst(byPair, job => best[job]!).First();
            var (pair, lead, start) = jobs[chosen];
            weighed.Add(new CardPair(pairs[pair].First, pairs[pair].Second, best[chosen]!) { Lead = lead, TakenBefore = start.TakenBefore, Timing = start.Timing });
            if (byPair.Any(job => isCut[job]))
                cutPairs++;
        }

        return new RankedPairs(
            [.. GreedyTurn.BestFirst(weighed, pair => pair.Best).ThenBy(pair => pair.Initiative).ThenBy(pair => pair.First.Id).ThenBy(pair => pair.Second.Id)],
            weighed.Count,
            pairs.Count,
            cutPairs);
    }

    /// <summary>The turn with the damage that comes before it counted too: more damage to come, and a lower score by as much.</summary>
    private static TurnOption Counting(TurnOption turn, double takenBefore) =>
        takenBefore == 0 ? turn : turn with { Exposure = turn.Exposure + takenBefore, Score = turn.Score - takenBefore };

    /// <summary>
    /// The pairs of <paramref name="hand"/>, best first. Each pair is searched for an equal share of the time that is left, so a pair that
    /// finishes early leaves more for those after it and none can use up the time of the rest; a pair is searched for at least its best
    /// turn however little time is left, so every pair is weighed and the ranking says (<see cref="RankedPairs.Cut"/>) how many were cut short.
    /// The pairs are weighed on several threads, which changes how long it takes and nothing it finds.
    /// </summary>
    /// <param name="start">The board for the acting character; the cards it holds are not read, the hand is.</param>
    /// <param name="deck">The cards the actor's next draw comes from; empty when unknown.</param>
    /// <param name="workers">How many threads weigh pairs at once; <see cref="DefaultWorkers"/> when left out.</param>
    public static RankedPairs RankWithin(
        TurnState start,
        IReadOnlyList<AbilityCard> hand,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands = null,
        int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(start);
        return RankWithin(_ => start, hand, deck, monstersReply, budget, commands, workers);
    }

    /// <summary>
    /// An equal part of what is left of <paramref name="budget"/> for each of the <paramref name="pairsLeft"/> pairs still to weigh, as long
    /// as <paramref name="threads"/> of them are weighed at once: each one may take that many parts.
    /// </summary>
    private static TimeSpan ShareOf(TimeSpan budget, TimeSpan spent, int pairsLeft, int threads) =>
        budget == TimeSpan.MaxValue
            ? budget
            : TimeSpan.FromTicks(Math.Max(0, (budget - spent).Ticks) * Math.Min(threads, pairsLeft) / pairsLeft);

    /// <summary>Every two different cards of the hand, once, in the order of the hand.</summary>
    private static List<(AbilityCard First, AbilityCard Second)> PairsOf(IReadOnlyList<AbilityCard> hand) =>
    [
        .. hand.SelectMany((first, index) => hand.Skip(index + 1).Where(second => second.Id != first.Id).Select(second => (first, second))),
    ];
}
