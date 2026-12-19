using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Rests;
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

    /// <summary>The lead's cases, likeliest first (docs/phase-3-plan.md §3l): one unless a deck may or may not come first and would move if it did.</summary>
    public ImmutableArray<PairCase> Cases { get; init; } = [];

    /// <summary>The best turn's score: damage and healing, less the damage expected to come, before the turn and after it.</summary>
    public double Score => Best.Score;

    /// <summary>The leading card's initiative.</summary>
    public int Initiative => Lead.Initiative;
}

/// <summary>A pair's best turn on the board of one of its lead's cases (docs/phase-3-plan.md §3l).</summary>
/// <param name="Weight">The case's chance.</param>
/// <param name="Splits">The side of the lead each split deck is on in the case.</param>
/// <param name="Turn">The best turn on the case's board, with the damage that comes before it counted.</param>
/// <param name="TakenBefore">That damage.</param>
public sealed record PairCase(double Weight, ImmutableArray<DeckSide> Splits, TurnOption Turn, double TakenBefore);

/// <summary>
/// The board a pair is weighed on when one of its cards leads, and what the monsters still do about it (docs/phase-3-plan.md §3i, items 8
/// to 12), in one of the lead's cases (§3l): there is one unless a deck may or may not come first and would move if it did.
/// </summary>
/// <param name="Signature">Cases with the same signature come to the same board, monsters and chance.</param>
/// <param name="Start">The board the turn starts on.</param>
/// <param name="Reply">What the monsters still do after a turn at this lead, on a board the turn leaves.</param>
public sealed record LeadStart(string Signature, TurnState Start, Func<LiveBoard, MonsterReply> Reply)
{
    /// <summary>The chance of this case; the chances of a lead's cases add up to 1.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>The side of the lead each split deck is on in this case; none when no deck is split.</summary>
    public ImmutableArray<DeckSide> Splits { get; init; } = [];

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

    /// <summary>The rests the character can take at this choice, ranked beside the pairs (docs/phase-3-completion-plan.md §3r).</summary>
    public ImmutableArray<RestOption> Rests { get; init; } = [];

    /// <summary>The pairs and the rests together, best first, as a turn's plays are ordered; of those that do as well, the earlier to act.</summary>
    public ImmutableArray<CardChoiceOption> Choices =>
    [
        .. GreedyTurn.BestFirst(Pairs.Select(pair => new CardChoiceOption(pair, null)).Concat(Rests.Select(rest => new CardChoiceOption(rest.Pair, rest))), choice => choice.Best)
            .ThenBy(choice => choice.Initiative),
    ];
}

/// <summary>One thing to do at a card choice: a pair to take, or a rest, with the pair that follows a short one.</summary>
public sealed record CardChoiceOption(CardPair? Pair, RestOption? Rest)
{
    /// <summary>The turn it comes to, with a rest's costs taken off.</summary>
    public TurnOption Best => Rest?.Best ?? Pair!.Best;

    public int Initiative => Rest?.Initiative ?? Pair!.Initiative;
}

/// <summary>
/// Which two cards to take into the round (docs/phase-3-plan.md, P3-M5). Every pair of the hand is scored by the best turn it allows, as
/// <see cref="TurnSearch"/> finds it; the pair that can do the most comes first. With the monsters' timing (<see cref="RankByLead"/>), each
/// pair is weighed with each of its cards leading, on the boards that lead's cases start on (§3i, item 12; §3l), and keeps the better. The
/// pairs that share a start share one record of what the monsters would do to each board, so a board two pairs come to is asked about once.
/// </summary>
/// <remarks>
/// Not weighed: the turns a pair leaves in the deck, and what the other characters will do. The rests are ranked apart
/// (<see cref="RestRanking"/>).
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

        return Rank(
            PairsOf(hand),
            pair => LowerFirst(pair)[..1].ConvertAll(card => (card, ImmutableArray.Create(new LeadStart("", startAt(card.Initiative), monstersReply)))),
            deck,
            budget,
            commands,
            workers);
    }

    /// <summary>
    /// The pairs of <paramref name="hand"/>, best first, each weighed with each of its cards leading and kept at the better lead; of leads
    /// that do as well, the lower. A lead is weighed on the start of each of its cases, which <paramref name="casesAt"/> gives that card's
    /// initiative, at least one and likeliest first: the best turn is searched for on each case's board, and the lead's figures are theirs
    /// weighted by <see cref="LeadStart.Weight"/> (§3l). Two leads whose cases have the same <see cref="LeadStart.Signature"/>s are weighed
    /// once. <paramref name="casesAt"/> is asked from several threads.
    /// </summary>
    public static RankedPairs RankByLead(
        Func<int, ImmutableArray<LeadStart>> casesAt,
        IReadOnlyList<AbilityCard> hand,
        ImmutableArray<DeckGroup> deck,
        TimeSpan budget,
        CommandRules? commands = null,
        int? workers = null)
    {
        ArgumentNullException.ThrowIfNull(casesAt);
        ArgumentNullException.ThrowIfNull(hand);

        return RankPairs(casesAt, PairsOf(hand), deck, budget, commands, workers);
    }

    /// <summary>As <see cref="RankByLead"/>, for the pairs given rather than every pair of a hand.</summary>
    /// <param name="search">Finds each case's turns; <see cref="TurnSearch"/>'s when left out.</param>
    internal static RankedPairs RankPairs(
        Func<int, ImmutableArray<LeadStart>> casesAt,
        IReadOnlyList<(AbilityCard First, AbilityCard Second)> pairs,
        ImmutableArray<DeckGroup> deck,
        TimeSpan budget,
        CommandRules? commands,
        int? workers,
        TurnSearcher? search = null) =>
        Rank(
            pairs,
            pair =>
            [
                .. LowerFirst(pair)
                    .Select(card => (card, Cases: casesAt(card.Initiative)))
                    .DistinctBy(lead => string.Join('\n', lead.Cases.Select(one => one.Signature)), StringComparer.Ordinal),
            ],
            deck,
            budget,
            commands,
            workers,
            search);

    /// <summary>The two cards of a pair, the one with the lower initiative first; of two with the same, the first.</summary>
    private static List<AbilityCard> LowerFirst((AbilityCard First, AbilityCard Second) pair) =>
        pair.Second.Initiative < pair.First.Initiative ? [pair.Second, pair.First] : [pair.First, pair.Second];

    /// <summary>
    /// The pairs weighed, each by the leads <paramref name="leadsOf"/> gives it, in the order they are preferred when they do as well. Each
    /// case of each lead of each pair is searched on its own, for an equal share of the time left; a pair is cut when any of its searches was.
    /// </summary>
    private static RankedPairs Rank(
        IReadOnlyList<(AbilityCard First, AbilityCard Second)> pairs,
        Func<(AbilityCard First, AbilityCard Second), List<(AbilityCard Lead, ImmutableArray<LeadStart> Cases)>> leadsOf,
        ImmutableArray<DeckGroup> deck,
        TimeSpan budget,
        CommandRules? commands,
        int? workers,
        TurnSearcher? search = null)
    {
        TurnSearcher find = search
            ?? ((start, first, second, cards, reply, time, rules) => TurnSearch.RankWithin(start, first, second, cards, reply, time, rules));
        var clock = Stopwatch.StartNew();
        ParallelOptions Across(int jobs) => new() { MaxDegreeOfParallelism = Math.Clamp(workers ?? DefaultWorkers, 1, Math.Max(1, jobs)) };

        var leads = new List<(AbilityCard Lead, ImmutableArray<LeadStart> Cases)>[pairs.Count];
        Parallel.For(0, pairs.Count, Across(pairs.Count), index => leads[index] = leadsOf(pairs[index]));
        var jobs = Enumerable.Range(0, pairs.Count)
            .SelectMany(pair => Enumerable.Range(0, leads[pair].Count)
                .SelectMany(lead => leads[pair][lead].Cases.Select(start => (Pair: pair, Lead: lead, Start: start))))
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
            var turns = find(start.Start, pairs[pair].First, pairs[pair].Second, deck, exposure.ReplyOf, share, commands);
            if (turns.Options.IsEmpty)
                return;
            best[job] = Counting(turns.Options[0], start.TakenBefore);
            isCut[job] = !turns.Complete;
        });

        var weighed = new List<CardPair>();
        var cutPairs = 0;
        foreach (var byPair in Enumerable.Range(0, jobs.Count).GroupBy(job => jobs[job].Pair))
        {
            // A lead counts only when the search of every one of its cases came to a turn.
            var atLeads = byPair
                .GroupBy(job => jobs[job].Lead)
                .Where(cases => cases.All(job => best[job] is not null))
                .Select(cases => AtLead(pairs[byPair.Key], leads[byPair.Key][cases.Key].Lead, [.. cases.Select(job => (jobs[job].Start, best[job]!))]))
                .ToList();
            if (atLeads.Count == 0)
                continue;
            weighed.Add(GreedyTurn.BestFirst(atLeads, pair => pair.Best).First());
            if (byPair.Any(job => isCut[job]))
                cutPairs++;
        }

        return new RankedPairs(
            [.. GreedyTurn.BestFirst(weighed, pair => pair.Best).ThenBy(pair => pair.Initiative).ThenBy(pair => pair.First.Id).ThenBy(pair => pair.Second.Id)],
            weighed.Count,
            pairs.Count,
            cutPairs);
    }

    /// <summary>
    /// A pair at one lead, from the best turn on each of its cases' boards, likeliest first (§3l): <see cref="Averaged"/>, with the lead,
    /// its timing and each case's own turn.
    /// </summary>
    private static CardPair AtLead((AbilityCard First, AbilityCard Second) pair, AbilityCard lead, IReadOnlyList<(LeadStart Start, TurnOption Turn)> cases) =>
        new(pair.First, pair.Second, Averaged(cases))
        {
            Lead = lead,
            TakenBefore = cases.Sum(one => one.Start.Weight * one.Start.TakenBefore),
            Timing = cases[0].Start.Timing,
            Cases = [.. cases.Select(one => new PairCase(one.Start.Weight, one.Start.Splits, one.Turn, one.Start.TakenBefore))],
        };

    /// <summary>
    /// One turn for a lead's cases, likeliest first: the likeliest board's turn, with each figure the average of the cases' figures weighted
    /// by their chances. Its score is still its damage and healing, less the damage to take, plus the next round, as each case's score is.
    /// Its steps, lost cards and conditions are the likeliest board's.
    /// </summary>
    internal static TurnOption Averaged(IReadOnlyList<(LeadStart Start, TurnOption Turn)> cases)
    {
        double Average(Func<(LeadStart Start, TurnOption Turn), double> figure) => cases.Sum(one => one.Start.Weight * figure(one));
        var likeliest = cases[0].Turn;
        return cases.Count == 1
            ? likeliest
            : likeliest with
            {
                Damage = Average(one => one.Turn.Damage),
                Kills = Average(one => one.Turn.Kills),
                Healing = Average(one => one.Turn.Healing),
                Exposure = Average(one => one.Turn.Exposure),
                NextRound = Average(one => one.Turn.NextRound),
                Score = Average(one => one.Turn.Score),
                Ground = GroundShare.Sum(cases.Select(one => one.Turn.Ground?.Times(one.Start.Weight))),
            };
    }

    /// <summary>The turn with the damage that comes before it counted too: more damage to come, and a lower score by as much.</summary>
    internal static TurnOption Counting(TurnOption turn, double takenBefore) =>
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
    internal static List<(AbilityCard First, AbilityCard Second)> PairsOf(IReadOnlyList<AbilityCard> hand) =>
    [
        .. hand.SelectMany((first, index) => hand.Skip(index + 1).Where(second => second.Id != first.Id).Select(second => (first, second))),
    ];
}
