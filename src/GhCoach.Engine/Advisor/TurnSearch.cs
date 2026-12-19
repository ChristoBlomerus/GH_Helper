using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// A way to find the turns two cards allow: <see cref="TurnSearch"/>'s, unless another player is put in its place, as self-play does
/// (docs/phase-3-party-plan.md §3x).
/// </summary>
internal delegate RankedTurns TurnSearcher(
    TurnState start,
    AbilityCard first,
    AbilityCard second,
    ImmutableArray<DeckGroup> deck,
    Func<LiveBoard, MonsterReply> monstersReply,
    TimeSpan budget,
    CommandRules? commands);

/// <summary>
/// The turn search (docs/phase-3-plan.md, P3-M4): <see cref="GreedyTurn"/> plays each half as well as it can be at that moment, so a half
/// that only moves is placed for safety alone and never for the attack the next half can make from there. This looks across both halves:
/// every place the first half can leave the figure is tried with the best the second half then does, and the turn with the most to show is
/// the one whose exposure to the monsters is then asked about. The greedy turn is always among those weighed, so a turn is never worse than it.
/// </summary>
/// <remarks>
/// What costs time is still asking the monsters about a board, so none is asked about before the plays are surveyed on what they do (damage,
/// healing, shield), which costs a few milliseconds and needs no forecast.
/// </remarks>
public static class TurnSearch
{
    /// <summary>Every turn the two cards allow, best first, with no limit on time.</summary>
    /// <param name="twoOutcomes">Weigh the second half for both outcomes of a first half that may kill (docs/phase-3-completion-plan.md §3t, T1): for turns, not for card choice.</param>
    public static ImmutableArray<TurnOption> Rank(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        CommandRules? commands = null,
        bool twoOutcomes = false) =>
        RankWithin(start, first, second, deck, monstersReply, TimeSpan.MaxValue, commands, twoOutcomes).Options;

    /// <summary>Every turn the two cards allow, best first, for a reply that is only the damage to each party class.</summary>
    public static ImmutableArray<TurnOption> Rank(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        CommandRules? commands = null,
        bool twoOutcomes = false) =>
        Rank(start, first, second, deck, MonsterReply.Totals(exposureOf), commands, twoOutcomes);

    /// <summary><see cref="RankWithin(TurnState, AbilityCard, AbilityCard, ImmutableArray{DeckGroup}, Func{LiveBoard, MonsterReply}, TimeSpan, CommandRules?, bool)"/> for a reply that is only the damage to each party class.</summary>
    public static RankedTurns RankWithin(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, ImmutableDictionary<string, double>> exposureOf,
        TimeSpan budget,
        CommandRules? commands = null,
        bool twoOutcomes = false) =>
        RankWithin(start, first, second, deck, MonsterReply.Totals(exposureOf), budget, commands, twoOutcomes);

    /// <summary>
    /// The turns the two cards allow, weighed until <paramref name="budget"/> is spent: the turn that does the most first. At least one is
    /// always weighed. The time is checked between turns and before asking the monsters about a board, so a turn under way is finished.
    /// </summary>
    /// <param name="twoOutcomes">
    /// Weigh the second half for both outcomes of a first half that may kill, for the best first halves (docs/phase-3-completion-plan.md §3t,
    /// T1): the player sees the draw before the second half. For turns, not for card choice, which keeps one board for the time.
    /// </param>
    public static RankedTurns RankWithin(
        TurnState start,
        AbilityCard first,
        AbilityCard second,
        ImmutableArray<DeckGroup> deck,
        Func<LiveBoard, MonsterReply> monstersReply,
        TimeSpan budget,
        CommandRules? commands = null,
        bool twoOutcomes = false)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(monstersReply);

        var clock = Stopwatch.StartNew();
        var plans = GreedyTurn.Plans(first, second);
        var exposure = new GreedyTurn.ExposureCache(monstersReply);

        var surveyed = plans
            .Select(slots => new Surveyor(start, slots, deck, exposure, commands, twoOutcomes).Run())
            .OrderByDescending(survey => survey.Benefit)
            .ToList();

        var options = new List<TurnOption>();
        var variants = new List<TurnOption>();
        foreach (var survey in surveyed)
        {
            if (options.Count > 0 && clock.Elapsed >= budget)
                break;
            options.Add(Weigh(start, survey, deck, exposure, () => clock.Elapsed >= budget, commands, variants));
        }
        return new RankedTurns(GreedyTurn.WithHaste(options, deck, exposure, commands), options.Count, plans.Count) { Variants = [.. variants] };
    }

    /// <summary>A play with what it does at the moment it is played.</summary>
    private readonly record struct Priced(Play Play, PlayValue Value, double Benefit);

    /// <summary>
    /// A first half that leaves the figure somewhere, and the second halves that do the most from there (they tie). <paramref name="Seconds"/>
    /// are those on the board its likelier outcome leaves; <see cref="Outcomes"/> is what the other outcome adds (§3t, T1).
    /// </summary>
    private sealed record Lead(Priced First, GreedyTurn.Reached Reached, ImmutableArray<Priced> Seconds)
    {
        /// <summary>What the second half comes to more, counting both outcomes of the first half, than on the likelier board alone; 0 when not weighed.</summary>
        public double Outcomes { get; init; }
    }

    /// <summary>
    /// One way of ordering and choosing two halves, with the first halves that lead to the most the turn can do. When a half commands,
    /// <paramref name="Leads"/> counts what the commands do, and <paramref name="Alone"/> holds the leads that do the most without them, which
    /// are weighed too (docs/phase-3-plan.md §3j, B2); else <paramref name="Alone"/> is empty. <paramref name="Outcomes"/> says what the other
    /// outcome of a first half adds to the turn that follows it (§3t, T1), for the greedy turn weighed beside the leads; null when the second
    /// half is weighed on one board.
    /// </summary>
    private sealed record Surveyed(
        GreedyTurn.Slot[] Slots,
        double Benefit,
        ImmutableArray<Lead> Leads,
        ImmutableArray<Lead> Alone,
        Func<GreedyTurn.Reached, double>? Outcomes);

    /// <summary>The second halves that do the most on a board, which tie, and what they do.</summary>
    private readonly record struct Seconds(double Benefit, ImmutableArray<Priced> Tied);

    /// <summary>
    /// The survey of one plan. What the turn can do is weighed without asking the monsters (but for the one question a shield needs
    /// answered): each place the first half can leave the figure, with the best the second half does from there. The leads kept are those
    /// with the most in all. When a half commands, a lead is also made for each way its commands can go (§3j, B3), and what the commands do
    /// counts.
    /// </summary>
    private sealed class Surveyor(
        TurnState start,
        GreedyTurn.Slot[] slots,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        CommandRules? commands,
        bool twoOutcomes)
    {
        private readonly Lazy<Expected> _expected = new(() => exposure.On(start.Live));

        // The best second halves on each board a first half leaves, without and with what their commands do.
        private readonly Dictionary<string, Seconds> _alone = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Seconds> _counted = new(StringComparer.Ordinal);

        // The best second halves on the boards where a monster a first half may have killed is settled the other way (§3t, T1).
        private readonly Dictionary<string, Seconds> _settled = new(StringComparer.Ordinal);

        private GreedyTurn.Slot First => slots[0];

        private GreedyTurn.Slot Second => slots[1];

        public Surveyed Run()
        {
            var looksAhead = commands is not null && (Commands(First) || Commands(Second));
            var alone = new List<(Lead Lead, double Total)>();
            var ahead = new List<(Lead Lead, double Total)>();
            var plays = Reduced(Price(start, First, deck, _expected, start.OpeningShields)).ToList();
            var doubtful = twoOutcomes ? BestFirstHalves(plays) : [];
            for (var index = 0; index < plays.Count; index++)
            {
                var played = plays[index];
                var reached = Reach(played);
                var best = Alone(reached);
                var worth = doubtful.Contains(index) ? OtherOutcome(reached, counting: false) : 0.0;
                alone.Add((new Lead(played, reached, best.Tied) { Outcomes = worth }, played.Benefit + best.Benefit + worth));
                if (looksAhead)
                    ahead.AddRange(LeadsAhead(played, reached, doubtful.Contains(index)));
            }

            var (most, leads) = Most(looksAhead ? ahead : alone);
            return new Surveyed(slots, most, leads, looksAhead ? Most(alone).Leads : [], twoOutcomes ? reached => OtherOutcome(reached, counting: false) : null);
        }

        /// <summary>The places in <paramref name="plays"/> of the first halves that do the most, which are weighed for both outcomes.</summary>
        private static HashSet<int> BestFirstHalves(List<Priced> plays) =>
            [.. Enumerable.Range(0, plays.Count).OrderByDescending(index => plays[index].Benefit).Take(SecondHalfOutcomes.FirstHalves)];

        /// <summary>A lead for each way the first half's commands can go after <paramref name="played"/>, counting what both halves' commands do.</summary>
        private IEnumerable<(Lead Lead, double Total)> LeadsAhead(Priced played, GreedyTurn.Reached greedy, bool doubtful)
        {
            ImmutableArray<CommandWay> ways = Commands(First)
                ? CommandChoices.Of(
                    HypotheticalBoard.Next(start, played.Value), GreedyTurn.EffectsOf(First, played.Value), commands!, deck,
                    GreedyTurn.Shielded(start.OpeningShields, start, played.Value), _expected, greedy.Way)
                : [greedy.Way];
            foreach (var way in ways)
            {
                var reached = ReferenceEquals(way, greedy.Way) ? greedy : Reach(played, way);
                var next = Counting(reached);
                var worth = doubtful ? OtherOutcome(reached, counting: true) : 0.0;
                yield return (new Lead(played, reached, next.Tied) { Outcomes = worth }, played.Benefit + CommandChoices.Worth(way, _expected) + next.Benefit + worth);
            }
        }

        /// <summary>
        /// What the second half comes to more on the two outcomes of the first half than on the likelier board alone (§3t, T1). The likelier
        /// board's own is already known (<see cref="Alone"/>, <see cref="Counting"/>), and only the other is searched.
        /// </summary>
        /// <param name="counting">Count what the second half's commands do, as the lead's total does.</param>
        private double OtherOutcome(GreedyTurn.Reached reached, bool counting) =>
            SecondHalfOutcomes.Worth(
                reached.State,
                board => ReferenceEquals(board, reached.State)
                    ? (counting ? Counting(reached) : Alone(reached)).Benefit
                    : Settled(reached with { State = board }, counting).Benefit);

        /// <summary>The best second halves on a board a monster's fate has been settled on: told apart by the doubts left on others, which the board does not show.</summary>
        private Seconds Settled(GreedyTurn.Reached reached, bool counting)
        {
            var doubts = string.Join(',', reached.State.Casualties.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value.Chance}"));
            var key = $"{BoardKey(reached.State, reached.Shields)}#{doubts}#{(counting ? "counting" : "alone")}";
            if (!_settled.TryGetValue(key, out var best))
                _settled[key] = best = counting && Commands(Second) ? PlayedThrough(reached) : BestOf(Price(reached.State, Second, deck, _expected, reached.Shields));
            return best;
        }

        private GreedyTurn.Reached Reach(Priced played, CommandWay? way = null) =>
            GreedyTurn.Advance(start, First, played.Play, played.Value, start.OpeningShields, deck, exposure, commands, way);

        private Seconds Alone(GreedyTurn.Reached reached) =>
            Kept(_alone, reached, () => BestOf(Price(reached.State, Second, deck, _expected, reached.Shields)));

        /// <summary><see cref="Alone"/>, counting what the second half's commands do: its plays are played through to price them.</summary>
        private Seconds Counting(GreedyTurn.Reached reached) =>
            Commands(Second) ? Kept(_counted, reached, () => PlayedThrough(reached)) : Alone(reached);

        private Seconds PlayedThrough(GreedyTurn.Reached reached) =>
            BestOf([.. Reduced(Price(reached.State, Second, deck, _expected, reached.Shields))
                .Select(play => play with
                {
                    Benefit = play.Benefit + CommandChoices.Worth(
                        GreedyTurn.CommandedAfter(reached.State, Second, play.Value, reached.Shields, deck, exposure, commands), _expected),
                })]);

        private static Seconds Kept(Dictionary<string, Seconds> kept, GreedyTurn.Reached reached, Func<Seconds> weigh)
        {
            var key = BoardKey(reached.State, reached.Shields);
            if (!kept.TryGetValue(key, out var best))
                kept[key] = best = weigh();
            return best;
        }
    }

    private static bool Commands(GreedyTurn.Slot slot) => LegalPlays.PlayedBy(slot.Effects).Any(effect => effect.Type == Command.Type);

    /// <summary>The leads with the most in all, which tie, and what that is.</summary>
    private static (double Total, ImmutableArray<Lead> Leads) Most(List<(Lead Lead, double Total)> leads)
    {
        var most = leads.Max(pair => pair.Total);
        return (most, [.. leads.Where(pair => pair.Total >= most - GreedyTurn.Tie).Select(pair => pair.Lead)]);
    }

    /// <summary>
    /// What tells two boards a first half leaves apart. What was put on monsters and what retaliate may have done to the summons are not on
    /// the board, and they change what the second half is worth, so they are part of it.
    /// </summary>
    internal static string BoardKey(TurnState state, ImmutableDictionary<string, double> shields) =>
        $"{GreedyTurn.ExposureCache.KeyOf(state.Live)}#{ShieldsKey(shields)}#{state.Songs.Key()}#{state.AppliedKey()}#{state.WearKey()}#{RoundGuards.KeyOf(state.Guards)}#{state.ItemsKey()}#{state.Made.Door}";

    /// <summary>Every legal play of a half, with what it does now; a shield is worth the damage it takes off what is coming, and a song what it adds over the one it replaces.</summary>
    private static List<Priced> Price(
        TurnState state,
        GreedyTurn.Slot slot,
        ImmutableArray<DeckGroup> deck,
        Lazy<Expected> expected,
        ImmutableDictionary<string, double> shields)
    {
        var weighing = new PlayWeighing(state, shields, expected);
        return ElementPlays.Of(state, slot, deck)
            .Select(pair => new Priced(pair.Play, pair.Value, weighing.Of(pair.Value)))
            .ToList();
    }

    /// <summary>One play for each place it leaves the figure and each set it hits, heals, shields or puts conditions on: the one that does the most.</summary>
    private static IEnumerable<Priced> Reduced(List<Priced> plays) =>
        plays.GroupBy(play => EffectKey(play.Play, play.Value)).Select(group => group.MaxBy(play => play.Benefit));

    /// <summary>What a play comes to: two plays with the same key leave the figure on the same hex and do the same things to the same figures.</summary>
    internal static string EffectKey(Play play, PlayValue value) =>
        string.Join(
            '|',
            play.EndHex,
            string.Join(',', value.Hits.Select(hit => hit.Figure).Order()),
            string.Join(',', value.Heals.Select(gain => gain.Figure).Order()),
            string.Join(',', value.Shields.Select(gain => gain.Figure).Order()),
            string.Join(',', value.Cleansed.Order()),
            string.Join(',', value.Summoned.Select(figure => figure.Guid).Order(StringComparer.Ordinal)),
            RoundGuards.KeyOf(value.Guards),
            value.Recovered,
            value.Discards,
            string.Join(',', value.Used.Select(use => use.Id)),
            string.Join(',', value.Inflicted.Select(put => $"{put.Figure}:{put.Condition}").Order(StringComparer.Ordinal)),
            value.Sung?.CardId ?? 0,
            value.Replaced,
            value.SlotsAdded)
        + PushKey(value)
        + ElementKey(value);

    /// <summary>The elements a play uses and infuses, which the half after it and the monsters can turn on; nothing without either.</summary>
    private static string ElementKey(PlayValue value) =>
        value.Consumed is null && value.Infused.IsEmpty
            ? ""
            : $"|{string.Join(',', value.Consumed?.Elements ?? [])}>{string.Join(',', value.Infused)}";

    /// <summary>Where the pushes leave their figures and the traps they set off, which a later ability can turn on; nothing without a push.</summary>
    private static string PushKey(PlayValue value) =>
        value.Pushed.IsEmpty
            ? ""
            : "|" + string.Join(',', value.Pushed.OrderBy(push => push.Figure).Select(push => $"{push.Figure}>{push.To}!{string.Join('/', push.Sprung)}"));

    private static Seconds BestOf(List<Priced> plays)
    {
        var best = plays.Max(play => play.Benefit);
        return new Seconds(best, [.. plays.Where(play => play.Benefit >= best - GreedyTurn.Tie)]);
    }

    private static string ShieldsKey(ImmutableDictionary<string, double> shields) =>
        string.Join(',', shields.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value}"));

    /// <summary>
    /// The best turn for these halves. Where the leads tie on what they do, the monsters are asked about the few boards they would leave that
    /// are likeliest to be safest (staying, then the farthest from the enemies), and the greedy turn is weighed with them. When a half
    /// commands, that is done for the leads that count the commands and for the ones that don't, so a turn is never worse for the look-ahead.
    /// </summary>
    private static TurnOption Weigh(
        TurnState start,
        Surveyed survey,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        Func<bool> hurry,
        CommandRules? commands,
        List<TurnOption> weighed)
    {
        var farFromFoes = GreedyTurn.FarFromFoes(start);
        // Of leads that do as much, those that push less come first, so that the many ways of a push don't take the places of the others.
        IOrderedEnumerable<(Lead Lead, Priced Second)> Likeliest(ImmutableArray<Lead> leads) =>
            leads
                .SelectMany(lead => lead.Seconds.Select(second => (Lead: lead, Second: second)))
                .OrderBy(pair => Pushes(pair.Lead, pair.Second))
                .ThenBy(pair => Stays(start, pair.Lead, pair.Second) ? 0 : 1)
                // Of turns that do as much, one that keeps its elements is weighed first, and kept unless another beats it (§3o).
                .ThenBy(pair => (pair.Lead.First.Value.Consumed?.Elements.Length ?? 0) + (pair.Second.Value.Consumed?.Elements.Length ?? 0))
                // And one that keeps its items (§3p).
                .ThenBy(pair => pair.Lead.First.Value.Used.Length + pair.Second.Value.Used.Length)
                .ThenByDescending(pair => farFromFoes(pair.Second.Play.EndHex))
                .ThenByDescending(pair => GreedyTurn.HelpUsed(pair.Lead.First.Value) + GreedyTurn.HelpUsed(pair.Second.Value));

        var finals = survey.Alone.IsEmpty
            ? Likeliest(survey.Leads).Take(GreedyTurn.MostTilesAsked)
            : Likeliest(survey.Leads)
                // Among leads that tie, the one whose summons end farthest from the enemies is likelier safer.
                .ThenByDescending(pair => pair.Lead.Reached.Way.Moves.Sum(move => farFromFoes(move.Play.EndHex)))
                .Take(GreedyTurn.MostTilesAsked)
                .Concat(Likeliest(survey.Alone).Take(GreedyTurn.MostTilesAsked))
                .DistinctBy(pair => $"{BoardKey(pair.Lead.Reached.State, pair.Lead.Reached.Shields)}|{EffectKey(pair.Lead.First.Play, pair.Lead.First.Value)}|{EffectKey(pair.Second.Play, pair.Second.Value)}");

        TurnOption? best = null;
        foreach (var (lead, second) in finals)
        {
            if (best is not null && hurry())
                break;
            var option = Complete(survey.Slots, lead, second, deck, exposure, commands);
            weighed.Add(option);
            if (best is null || GreedyTurn.Beats(option, best))
                best = option;
        }

        if (hurry())
            return best!;
        var greedy = GreedyTurn.Play(start, survey.Slots, deck, exposure, hurry, commands, survey.Outcomes);
        return GreedyTurn.Beats(greedy, best!) ? greedy : best!;
    }

    /// <summary>The pushes of a lead and its second half, the first half's commands' among them.</summary>
    private static int Pushes(Lead lead, Priced second) =>
        lead.First.Value.Pushed.Length + second.Value.Pushed.Length + lead.Reached.Way.Moves.Sum(move => move.Value.Pushed.Length);

    private static bool Stays(TurnState start, Lead lead, Priced second) =>
        lead.First.Play.EndHex == start.ActorHex && second.Play.EndHex == lead.Reached.State.ActorHex;

    private static TurnOption Complete(
        GreedyTurn.Slot[] slots,
        Lead lead,
        Priced second,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        CommandRules? commands)
    {
        var reached = GreedyTurn.Advance(lead.Reached.State, slots[1], second.Play, second.Value, lead.Reached.Shields, deck, exposure, commands);
        var option = GreedyTurn.Finish([lead.Reached.Half, reached.Half], reached.State, reached.Shields, exposure, commands);
        return lead.Outcomes == 0.0 ? option : GreedyTurn.WithOutcomes(option, lead.Outcomes);
    }
}
