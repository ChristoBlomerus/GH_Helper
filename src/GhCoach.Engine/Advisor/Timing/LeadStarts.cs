using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Timing;

/// <summary>One character's card choice, as its advice reads it.</summary>
/// <param name="Board">The board the choice is made on, with a companion summon put on it at round 1.</param>
/// <param name="Actor">The character's place among the board's figures.</param>
/// <param name="Deck">The cards the character's next draw comes from; empty when unknown.</param>
/// <param name="Before">The journal's lines before the choice.</param>
/// <param name="Reply">What the monsters are expected to do to the party on a board, split by their cards when it says them.</param>
/// <param name="Next">What they are expected to do next round; nothing is priced beyond this round when null.</param>
/// <param name="Forecast">The reply for <paramref name="Board"/> itself, with where each monster's cards take it when they are asked for.</param>
/// <param name="Solve">A monster's cards solved again on a board, which moves each monster as the board stands when its turn comes (<see cref="OpeningBoard.For"/>); null goes by <paramref name="Forecast"/>.</param>
internal sealed record CardChoice(
    BoardMap Map,
    LiveBoard Board,
    int Actor,
    RulesDatabase Rules,
    IReadOnlyList<LivePlayer> Players,
    CommandRules Commands,
    ImmutableArray<DeckGroup> Deck,
    IReadOnlyList<JournalEvent> Before,
    int Round,
    Func<LiveBoard, MonsterReply> Reply,
    Func<LiveBoard, MonsterReply>? Next,
    MonsterReply Forecast,
    Func<LiveBoard, int, MonsterByCard?>? Solve = null)
{
    /// <summary>What a card the choice sends to the lost pile costs the character (§3i, item 16).</summary>
    public StaminaPrice Stamina { get; init; } = StaminaPrice.Free;
}

/// <summary>
/// The starts each lead of a card choice is weighed on (docs/phase-3-plan.md §3i, items 8 to 12a; §3j, A6 and A7; §3l), one for each of
/// its cases (<see cref="LeadCases"/>). The kinds that come first in a case have moved (<see cref="OpeningBoard"/>) and the damage expected
/// first has come off the party; what the monsters still do is their cards from the lead up. A split deck draws only the cards on its side
/// of the lead in each case, and every other deck any of its cards. Another character's summon takes a monster out of that reply card by
/// card, by when its owner acts against the card (item 12a), and counts against your own plays on it by when its owner acts against your
/// lead (A7). Then your summons act, just before you do (A6); one the monsters are expected to kill before you does not. Leads that come to
/// the same share one start, made once, from whichever thread asks first.
/// </summary>
internal static class LeadStarts
{
    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    /// <summary>The start of each case of a lead at an initiative, likeliest first; it may be asked from several threads.</summary>
    public static Func<int, ImmutableArray<LeadStart>> AtChoice(CardChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        // The leads and their cases move the monsters over many of the same boards: each monster is solved once on each. A board's forecast
        // needs no such care here, being remembered where it is made (TurnAdvisor.MonstersReply).
        if (choice.Solve is { } solve)
            choice = choice with { Solve = OncePerBoard(solve) };
        var state = StateOn(choice, choice.Board, choice.Reply, ImmutableHashSet<string>.Empty);
        var hands = OtherSummons.AtChoice(state, choice.Commands)
            .Select(summon => choice.Commands.Owners[state.Live.Figures[summon].ClassId])
            .Distinct(StringComparer.Ordinal)
            .ToImmutableDictionary(owner => owner, owner => HandOf(choice, owner), StringComparer.Ordinal);
        var made = new ConcurrentDictionary<string, Lazy<LeadStart>>(StringComparer.Ordinal);
        var cases = new ConcurrentDictionary<string, Lazy<ImmutableArray<LeadCase>>>(StringComparer.Ordinal); // where the monsters go turns on the cards' split alone

        return initiative =>
        {
            var lead = Lead.At(initiative, choice.Forecast);
            var first = hands.ToImmutableDictionary(pair => pair.Key, pair => OtherSummons.ChanceFirstAtChoice(pair.Value, initiative), StringComparer.Ordinal);
            var chances = first.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => string.Create(CultureInfo.InvariantCulture, $"{pair.Key}={pair.Value:R}"));
            var signature = $"{lead.Signature}|{string.Join(';', chances)}";
            LeadStart Start(LeadCase one)
            {
                var own = one.Splits.IsEmpty ? signature : $"{signature}|{string.Join(',', one.Splits.Select(side => $"{side.Deck}{(side.First ? '+' : '-')}"))}";
                return made.GetOrAdd(own, _ => new Lazy<LeadStart>(() => Make(choice, own, lead, one, hands, first), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
            }

            var ofLead = cases.GetOrAdd(
                lead.Signature,
                _ => new Lazy<ImmutableArray<LeadCase>>(() => LeadCases.Of(choice.Board, choice.Forecast, lead, choice.Solve), LazyThreadSafetyMode.ExecutionAndPublication));
            return [.. ofLead.Value.Select(Start)];
        };
    }

    private static LeadStart Make(
        CardChoice choice,
        string signature,
        Lead lead,
        LeadCase one,
        ImmutableDictionary<string, ImmutableArray<int>> hands,
        ImmutableDictionary<string, double> first)
    {
        // In a case, a split deck draws only the cards on its side of the lead (§3l, decision 4); every other deck draws any of its own.
        MonsterReply InCase(MonsterReply reply) =>
            one.Splits.Aggregate(reply, (cut, side) => cut.Keeping(side.Deck, part => side.First == (part.Initiative < lead.Initiative)));
        MonsterReply Drawn(LiveBoard board) => InCase(choice.Reply(board));

        var opening = one.Opening;
        var moved = StateOn(choice, opening.Board, Drawn, opening.Acted);
        // The others' summons act on the board the monsters that come first leave, whenever their owners do.
        var others = OtherSummons.Played(
            moved,
            OtherSummons.AtChoice(moved, choice.Commands),
            choice.Commands,
            owner => TurnAdvisor.DeckOf(choice.Rules, choice.Players, owner),
            new GreedyTurn.ExposureCache(Drawn));
        var survives = OtherSummons.Survives(others, (owner, initiative) => OtherSummons.ChanceByAtChoice(hands[owner], initiative));

        // What comes first is forecast from where the monsters stood. It can be forecast again without a summon, for the attacks that come
        // after the summon's death (§3k).
        Coming ComingFirst(MonsterReply reply, LiveBoard board) =>
            Coming.Of(reply.Thinned(survives).Before(lead), board)
                .RemadeBy(figures =>
                {
                    var rest = Coming.BoardWithout(board, figures);
                    return ComingFirst(Drawn(rest), rest);
                });

        var damage = SongPricing.TakenByClass(ComingFirst(InCase(choice.Forecast), choice.Board), moved.Songs, moved, NoShields).ToList();
        var forecast = damage.ToImmutableDictionary(of => of.ClassId, of => of.Forecast, StringComparer.Ordinal);

        MonsterReply After(LiveBoard board) => Drawn(board).Thinned(survives).After(lead);
        var start = Spent(StateOn(choice, opening.Hurt(forecast).Board, After, opening.Acted), choice.Board, forecast);
        start = OtherSummons.Before(start, others, owner => first[owner]);
        var yours = Standing(choice.Board, OpeningSummons.BeforeChoice(start, choice.Commands), forecast);
        start = OpeningSummons.Play(start, yours, choice.Commands, choice.Deck, new GreedyTurn.ExposureCache(After));

        return new LeadStart(signature, start, After)
        {
            Weight = one.Weight,
            Splits = one.Splits,
            TakenBefore = damage.Sum(of => of.Taken),
            Timing = lead.Decks,
        };
    }

    /// <summary>
    /// The solver asked once for each monster on each board: where a monster goes turns on the two alone, and boards are told apart as the
    /// forecast tells them apart (<see cref="TurnAdvisor.ForecastKey"/>). Safe from several threads.
    /// </summary>
    private static Func<LiveBoard, int, MonsterByCard?> OncePerBoard(Func<LiveBoard, int, MonsterByCard?> solve)
    {
        var solved = new ConcurrentDictionary<(string Board, int Figure), Lazy<MonsterByCard?>>();
        return (board, figure) => solved.GetOrAdd(
            (TurnAdvisor.ForecastKey(board), figure),
            _ => new Lazy<MonsterByCard?>(() => solve(board, figure), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private static TurnState StateOn(CardChoice choice, LiveBoard board, Func<LiveBoard, MonsterReply> reply, ImmutableHashSet<string> moved) =>
        TurnAdvisor.WithLasting(
            TurnState.For(choice.Map, board, choice.Actor), choice.Rules, choice.Players, choice.Commands, reply, choice.Next, choice.Before, choice.Round, moved, choice.Stamina);

    /// <summary>
    /// The start with every summon the damage expected first takes all of left with nothing more to lose: the board keeps it on 1
    /// (<see cref="OpeningBoard.Hurt"/>), which the monsters would otherwise take from it a second time.
    /// </summary>
    private static TurnState Spent(TurnState start, LiveBoard before, ImmutableDictionary<string, double> forecast) =>
        Enumerable.Range(0, before.Figures.Length)
            .Where(index => before.Figures[index].Role == FigureRole.HeroSummon && TakesAll(before, index, forecast))
            .Aggregate(start, (state, index) => state.WithWear(index, SummonWear.Spent(state.Live.Figures[index].Health)));

    /// <summary>Your summons the damage expected first leaves some health: the others are expected to be gone.</summary>
    private static ImmutableArray<int> Standing(LiveBoard board, ImmutableArray<int> summons, ImmutableDictionary<string, double> forecast) =>
        [.. summons.Where(index => !TakesAll(board, index, forecast))];

    /// <summary>Whether a figure's share of the damage expected first is all its health or more; never when the line does not give its health.</summary>
    private static bool TakesAll(LiveBoard board, int index, ImmutableDictionary<string, double> forecast)
    {
        var figure = board.Figures[index];
        var ofClass = board.Figures.Count(other => SituationBuilder.IsTarget(other) && other.ClassId == figure.ClassId);
        return figure.Health > 0 && forecast.GetValueOrDefault(figure.ClassId) / Math.Max(1, ofClass) >= figure.Health;
    }

    private static ImmutableArray<int> HandOf(CardChoice choice, string classId) => AllyTiming.Of(choice.Rules, choice.Players, choice.Board, classId);
}
