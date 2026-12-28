using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Party;

/// <summary>The board and journal a second answer is worked out from, which are those the first one read.</summary>
internal sealed record PartyAsk(
    BoardMap Map,
    LiveBoard Board,
    int Round,
    RulesDatabase Rules,
    ImmutableArray<LivePlayer> Players,
    IReadOnlyList<JournalEvent> Before);

/// <summary>
/// The work of the second answer to "what should I do next?" (docs/phase-3-party-plan.md §3v), left to be run after the first has gone out.
/// It is made when every character's cards are on the line: in solo play, and online when the sharing choice lists the allies' cards (§4d D2).
/// </summary>
public sealed class PartyFollowUp
{
    /// <summary>The time a card choice's plan may take (§3v, decision 2).</summary>
    public static readonly TimeSpan ChoiceLimit = TimeSpan.FromSeconds(10);

    /// <summary>How many of each character's own choices the plan tries, and how many draws of the monsters' cards it values each on.</summary>
    private const int Considered = 3;

    private const int Draws = 3;

    /// <summary>
    /// How many further draws a changed plan is checked on, and what is added to the round for their seed: no scenario runs to that many
    /// rounds, and a negative seed would repeat the positive one's draws.
    /// </summary>
    private const int CheckDraws = 6;

    private const int CheckSeed = 1000;
    private const int CardsInATurn = 2;

    /// <summary>The time one character's turn may take to search, in a round played forward.</summary>
    internal static readonly TimeSpan TurnBudget = TimeSpan.FromMilliseconds(100);

    private readonly Func<TimeSpan, CancellationToken, LivePlan?> _plan;

    private PartyFollowUp(AdviceMode mode, Func<TimeSpan, CancellationToken, LivePlan?> plan)
    {
        Mode = mode;
        _plan = plan;
    }

    public AdviceMode Mode { get; }

    /// <summary>Works out the plan; null when there turns out to be nothing to say, or when it is no longer wanted.</summary>
    /// <param name="limit">How long a card choice's plan may look for better picks; <see cref="ChoiceLimit"/> when left out. A turn's is short.</param>
    /// <param name="cancel">Set when the plan is no longer wanted, such as when another question has been asked.</param>
    public LivePlan? Run(TimeSpan? limit = null, CancellationToken cancel = default)
    {
        var plan = cancel.IsCancellationRequested ? null : _plan(limit ?? ChoiceLimit, cancel);
        return cancel.IsCancellationRequested ? null : plan;
    }

    /// <summary>The plan of a card choice the journal recorded, from the advice each character was given for it; null as for a live one.</summary>
    public static PartyFollowUp? At(
        RecordedSelection selection,
        IReadOnlyList<SelectionAdvice> advised,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> events)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(advised);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(events);
        if (selection.Map is not { } map)
            return null;

        var players = LiveState.From(selection.Line).Players;
        var ask = new PartyAsk(map, selection.Board, selection.Round, rules, players, PlayedHistory.Before(events, selection.EntriesBefore));
        return AtChoice(ask, [.. advised.SelectMany(advice => players.Where(player => player.ClassId == advice.ClassId).Select(player => (player, advice)))]);
    }

    /// <summary>The party's cards chosen together; null with fewer than two characters to choose for.</summary>
    /// <param name="allies">
    /// Other players' characters whose cards the line lists (§4d D2). Each takes a seat when the plan is worked out: the cards it chose are kept
    /// as they are, and one that has not chosen is given its own best choices to suggest.
    /// </param>
    internal static PartyFollowUp? AtChoice(PartyAsk ask, IReadOnlyList<(LivePlayer Player, SelectionAdvice Advice)> advised, IReadOnlyList<LivePlayer>? allies = null)
    {
        var seated = advised.Where(entry => entry.Advice.Unavailable is null && !entry.Advice.Ranked.Choices.IsEmpty).ToList();
        var others = allies ?? [];
        return seated.Count == 0 || seated.Count + others.Count < 2
            ? null
            : new PartyFollowUp(AdviceMode.Selection, (limit, cancel) => Choice(ask, seated, others, limit, cancel));
    }

    /// <summary>What weighing one ally's own choices gets: a quarter of the card choice's time shared between the allies, and no less than half a second.</summary>
    private static readonly TimeSpan LeastForAnAlly = TimeSpan.FromMilliseconds(500);

    private const int AllyShare = 4;

    /// <summary>
    /// The seats of the other players' characters (§4d D2). One that has chosen is fixed: its two cards are its hand for the one pair there is,
    /// led by the card it chose first, and its rests are not offered. One that has not is advised as any character is.
    /// </summary>
    private static List<(LivePlayer Player, SelectionAdvice Advice)> AllySeats(PartyAsk ask, IReadOnlyList<LivePlayer> allies, TimeSpan limit, CancellationToken cancel)
    {
        var each = TimeSpan.FromTicks(Math.Max(LeastForAnAlly.Ticks, limit.Ticks / (AllyShare * Math.Max(1, allies.Count))));
        var seats = new List<(LivePlayer Player, SelectionAdvice Advice)>();
        foreach (var ally in allies)
        {
            if (cancel.IsCancellationRequested)
                break;

            var advice = HasChosen(ask.Rules, ally)
                ? Chosen(ask, ally, each)
                : CardSelectionAdvisor.For(ask, ally.ClassId, budget: each);
            if (advice.Unavailable is null && !advice.Ranked.Choices.IsEmpty)
                seats.Add((ally, advice));
        }
        return seats;
    }

    /// <summary>Whether the character has two cards chosen for the round that the rules know.</summary>
    private static bool HasChosen(RulesDatabase rules, LivePlayer player) =>
        player.RoundCards.Length == CardsInATurn && player.RoundCards.All(rules.AbilityCards.ContainsKey);

    private static SelectionAdvice Chosen(PartyAsk ask, LivePlayer ally, TimeSpan budget)
    {
        // The two cards it took are the whole of its hand for this question, so there is the one pair; the first it took is the lead.
        var asked = ask with { Players = ask.Players.Replace(ally, ally with { HandCards = ally.RoundCards, RoundCards = [] }) };
        var advice = CardSelectionAdvisor.For(asked, ally.ClassId, budget: budget);
        var lead = ask.Rules.AbilityCards[ally.RoundCards[0]];
        return advice with { Ranked = advice.Ranked with { Pairs = [.. advice.Ranked.Pairs.Select(pair => pair with { Lead = lead })], Rests = [] } };
    }

    /// <summary>A turn weighed with the allies' turns after it; null when no ally is left to act or there is no other turn to take.</summary>
    /// <param name="initiative">The initiative the character acts at.</param>
    /// <param name="titlePrefix">What the play's title starts with, such as for a second half.</param>
    internal static PartyFollowUp? AtTurn(PartyAsk ask, LivePlayer player, TurnAdvice advice, int initiative, string titlePrefix)
    {
        if (advice.Unavailable is not null || advice.Options.IsEmpty)
            return null;

        var allies = Allies(ask, player.ClassId);
        return allies.Count == 0 ? null : new PartyFollowUp(AdviceMode.Turn, (_, _) => Turn(ask, player, advice, initiative, titlePrefix, allies));
    }

    /// <summary>What each of the other characters still has to do this round: two cards chosen, or a long rest.</summary>
    internal static Dictionary<string, RoundChoice> Allies(PartyAsk ask, string actor)
    {
        var allies = new Dictionary<string, RoundChoice>(StringComparer.Ordinal);
        foreach (var player in ask.Players.Where(player => player.ClassId != actor))
        {
            if (player.RoundCards.Length == CardsInATurn
                && ask.Rules.AbilityCards.TryGetValue(player.RoundCards[0], out var lead)
                && ask.Rules.AbilityCards.TryGetValue(player.RoundCards[1], out var other))
            {
                allies[player.ClassId] = new RoundChoice(lead, other);
            }
            else if (player.LongResting)
            {
                allies[player.ClassId] = RoundChoice.LongRest;
            }
        }
        return allies;
    }

    /// <summary>What the party's plan weighed and what it came to.</summary>
    /// <param name="Options">Each seat's choices, in the order of its candidates.</param>
    internal sealed record Weighed(
        LiveBoard Board,
        ImmutableArray<PlanSeat> Seats,
        ImmutableArray<ImmutableArray<CardChoiceOption>> Options,
        ImmutableArray<ImmutableDictionary<string, int>> Draws,
        PartyPlanResult Result);

    /// <summary>
    /// The characters' cards chosen together, as the choices themselves. The advice asks with its own settings; self-play asks with its
    /// smaller ones (§3x).
    /// </summary>
    internal static Weighed Choose(
        PartyAsk ask,
        IReadOnlyList<(LivePlayer Player, SelectionAdvice Advice)> seated,
        TimeSpan limit,
        TimeSpan turnBudget,
        int? passes = null,
        int? workers = null,
        CancellationToken cancel = default)
    {
        var clock = Stopwatch.StartNew();
        // At round 1's choice a companion summon is not on the board yet, as for the cards each character was advised.
        var (board, _) = Companions.At(ask.Map, ask.Board, ask.Round, ask.Rules);
        var playout = new RoundPlayout(new PlayoutRound(ask.Map, board, ask.Rules, ask.Players, ask.Before) { Choosing = true }, turnBudget);
        var options = seated.Select(entry => entry.Advice.Ranked.Choices.Take(Considered).ToImmutableArray()).ToImmutableArray();
        var seats = seated
            .Select((entry, seat) => new PlanSeat(entry.Player.ClassId, [.. options[seat].Select(option => Candidate(ask, entry.Player, option))]))
            .ToImmutableArray();
        var monsterDraws = playout.Draws();
        var draws = monsterDraws.Samples(Draws, ask.Round);
        var check = monsterDraws.Samples(CheckDraws, ask.Round + CheckSeed);
        var left = limit - clock.Elapsed;
        var result = passes is { } times
            ? PartyPlan.Choose(playout, seats, draws, left, check, workers, cancel, times)
            : PartyPlan.Choose(playout, seats, draws, left, check, workers, cancel);
        return new Weighed(board, seats, options, draws, result);
    }

    private static LivePlan? Choice(PartyAsk ask, IReadOnlyList<(LivePlayer Player, SelectionAdvice Advice)> yours, IReadOnlyList<LivePlayer> allies, TimeSpan limit, CancellationToken cancel)
    {
        var clock = Stopwatch.StartNew();
        List<(LivePlayer Player, SelectionAdvice Advice)> seated = [.. yours, .. AllySeats(ask, allies, limit, cancel)];
        if (seated.Count < 2 || cancel.IsCancellationRequested)
            return null;

        var (board, seats, options, draws, result) = Choose(ask, seated, limit - clock.Elapsed, TurnBudget, cancel: cancel);

        var monsters = board.Figures
            .Where(figure => figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2")
            .Select(figure => figure.ClassId)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(classId => classId, classId => ActorNames.OfMonster(ask.Rules, classId), StringComparer.Ordinal);
        var changes = new List<PlanChange>();
        var shown = new List<(int Initiative, int Seat, LivePlanSeat Plan)>();
        for (var seat = 0; seat < seats.Length; seat++)
        {
            var (player, pick) = (seated[seat].Player, result.Picks[seat]);
            var option = options[seat][pick];
            var play = Shown(ask, player, option);
            var pair = option.Rest is null ? option.Pair : option.Rest.Pair;
            var shownSeat = new LivePlanSeat(player.ClassId, play, pick != 0)
            {
                Cards = pair is null ? [] : [pair.First.Id, pair.Second.Id],
                Ally = !player.IsMine,
                Fixed = !player.IsMine && HasChosen(ask.Rules, player),
            };
            shown.Add((seats[seat].Candidates[pick].Choice.Initiative, seat, shownSeat));
            if (pick == 0)
                continue;
            changes.Add(new PlanChange(
                ActorNames.OfCharacter(ask.Rules, player.ClassId) + (player.IsMine ? "" : " (ally)"),
                play.Title,
                Title(ask.Rules, options[seat][0]),
                PartyText.Order(seats[seat].Candidates[0].Choice.Initiative, seats[seat].Candidates[pick].Choice.Initiative, draws, ask.Rules, monsters)));
        }

        return new LivePlan(
            AdviceMode.Selection,
            [.. shown.OrderBy(entry => entry.Initiative).ThenBy(entry => entry.Seat).Select(entry => entry.Plan)],
            result.Value,
            result.OwnValue,
            PartyText.AtChoice(changes, result.Value - result.OwnValue, result.TimedOut),
            result.TimedOut,
            clock.ElapsedMilliseconds);
    }

    private static string Title(RulesDatabase rules, CardChoiceOption option) =>
        option.Rest is { } rest ? PlayText.RestTitle(rules, rest) : PlayText.PairTitle(rules, option.Pair!);

    private static PlanCandidate Candidate(PartyAsk ask, LivePlayer player, CardChoiceOption option)
    {
        if (option.Pair is { } pair && option.Rest is null)
            return new PlanCandidate(Choosing(pair));

        var rest = option.Rest!;
        if (rest.Pair is not { } after)
            return new PlanCandidate(RoundChoice.LongRest, rest.Beyond);

        // After a short rest the hand holds the discard pile less the card lost, which is what a card lost this turn is priced from.
        var left = Math.Max(0, player.HandCount + player.DiscardCount - 1 - CardsInATurn);
        var stamina = ScenarioPace.For(ask.Rules, ask.Before, player, ask.Round, choosing: true) with { Hand = left, Discard = CardsInATurn };
        return new PlanCandidate(Choosing(after) with { Stamina = stamina }, rest.Beyond);
    }

    private static RoundChoice Choosing(CardPair pair) => new(pair.Lead, pair.Lead.Id == pair.First.Id ? pair.Second : pair.First);

    /// <summary>
    /// A character's play of the plan, written as their own advice writes the same cards. The turns of the round played forward are not
    /// used for it: each is of one draw of the monsters' cards, which can be far from the likely one, and the board at the character's
    /// turn is what their turn advice reads then.
    /// </summary>
    private static LivePlay Shown(PartyAsk ask, LivePlayer player, CardChoiceOption option) =>
        option.Rest is { } rest
            ? LiveAdvisor.RestPlay(rest, player, ask.Rules)
            : LiveAdvisor.PairPlay(option.Pair!, player, ask.Rules);

    /// <summary>The ability card each monster class drew for the round, for the classes the board shows one for.</summary>
    internal static Dictionary<string, int> DrawnCards(LiveBoard board) =>
        board.Figures
            .Where(figure => figure.Role == FigureRole.Monster && figure.Card is not null)
            .GroupBy(figure => figure.ClassId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Card!.Value, StringComparer.Ordinal);

    private static LivePlan? Turn(
        PartyAsk ask,
        LivePlayer player,
        TurnAdvice advice,
        int initiative,
        string titlePrefix,
        Dictionary<string, RoundChoice> allies)
    {
        var clock = Stopwatch.StartNew();
        var playout = new RoundPlayout(new PlayoutRound(ask.Map, ask.Board, ask.Rules, ask.Players, ask.Before), TurnBudget);
        var cards = DrawnCards(ask.Board);
        var candidates = PartyTurn.Candidates(advice.Options, advice.Variants);
        if (candidates.Length < 2)
            return null;

        var ranked = PartyTurn.Rank(playout, player.ClassId, initiative, candidates, allies, cards);
        var first = ranked.First(turn => ReferenceEquals(turn.Option, candidates[0]));
        var changed = ranked[0].Value > first.Value + PartyPlan.Gain;
        var chosen = changed ? ranked[0] : first;
        var title = titlePrefix + string.Join(", then ", chosen.Option.Halves.Select(half => PlayText.HalfName(ask.Rules, advice.Cards, half)));
        var play = LiveAdvisor.Play(chosen.Option, advice.Cards, player, ask.Rules, title, titlePrefix.Length == 0 ? 1 : 2);

        return new LivePlan(
            AdviceMode.Turn,
            [new LivePlanSeat(player.ClassId, play, changed)],
            chosen.Value,
            first.Value,
            PartyText.AtTurn(changed ? title : null, chosen.Value - first.Value),
            false,
            clock.ElapsedMilliseconds);
    }
}
