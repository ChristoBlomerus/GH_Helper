using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>The advice for one turn: the turns its two cards allow, best first, or why there are none.</summary>
/// <param name="Unavailable">Why no advice could be made (no map line yet, a card the rules don't have…); null when there is some.</param>
/// <param name="Possible">How many turns the two cards allow; <see cref="Options"/> has the ones weighed before the time ran out.</param>
public sealed record TurnAdvice(RecordedTurn Turn, ImmutableArray<AbilityCard> Cards, ImmutableArray<TurnOption> Options, string? Unavailable, int Possible = 0)
{
    /// <summary>False when the time ran out first: the best turn may be one that was not weighed.</summary>
    public bool Complete => Options.Length == Possible;

    /// <summary>The character's items the advice weighed (docs/phase-3-completion-plan.md §3p), by name; none when the line lists none.</summary>
    public ImmutableArray<string> Items { get; init; } = [];

    /// <summary>Every finished turn the search weighed (<see cref="RankedTurns.Variants"/>), for the party's check of a turn (§3v).</summary>
    public ImmutableArray<TurnOption> Variants { get; init; } = [];

    public static TurnAdvice Without(RecordedTurn turn, string reason) => new(turn, [], [], reason);
}

/// <summary>
/// Advises on a turn the journal recorded (docs/phase-3-plan.md, P3-M4): from the live line before its first half it takes the character's
/// two chosen cards and modifier deck, from the map line the board, and from the journal before it the monsters' decks, then ranks the
/// turns with <see cref="TurnSearch"/>. Honest mode holds: nothing here reads a card that has not been drawn.
/// </summary>
public static class TurnAdvisor
{
    private const int CardsInATurn = 2;

    /// <summary>A little under the plan's 3 s: a forecast under way is finished before the time is looked at again.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(2);

    /// <param name="history">The journal's lines; the monsters' decks are rebuilt from those before the turn.</param>
    /// <param name="monstersReply">What the monsters are expected to do to the party on a board, by class id; the Threat forecast when left out.</param>
    /// <param name="budget">How long the turns are weighed for; <see cref="DefaultBudget"/> when left out.</param>
    /// <param name="greedy">Rank with the greedy baseline instead of the search, to read the one against the other.</param>
    /// <param name="nextRoundReply">
    /// What the monsters are expected to do to the party on a board next round, every monster acting (docs/phase-3-plan.md §3g, Step 2): the
    /// Threat forecast with next round's decks when both replies are left out, and none, so that nothing is priced beyond this round, when
    /// only <paramref name="monstersReply"/> is given.
    /// </param>
    public static TurnAdvice For(
        RecordedTurn turn,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> history,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        TimeSpan? budget = null,
        bool greedy = false,
        Func<LiveBoard, MonsterReply>? nextRoundReply = null)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(history);

        var start = turn.Start;
        if (start.Map is not { } map)
            return TurnAdvice.Without(turn, "there is no map line before the turn");
        if (start.BeforeLine is not { } line)
            return TurnAdvice.Without(turn, "the turn's first live line was not kept");

        var actor = start.Before.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == turn.Actor);
        if (actor < 0)
            return TurnAdvice.Without(turn, $"{turn.Actor} is not on the board");

        var chosen = start.Before.Figures[actor].CardsPlayed;
        if (chosen.Length != CardsInATurn)
            return TurnAdvice.Without(turn, $"{turn.Actor} has {chosen.Length} cards chosen, not two (a rest, or a journal that doesn't list them)");
        if (chosen.Where(id => !rules.AbilityCards.ContainsKey(id)).Select(id => (int?)id).FirstOrDefault() is { } absent)
            return TurnAdvice.Without(turn, $"card {absent} is not in the rules");

        var cards = chosen.Select(id => rules.AbilityCards[id]).ToImmutableArray();
        var players = LiveState.From(line).Players;
        var deck = DeckOf(rules, players, turn.Actor);

        var before = PlayedHistory.Before(history, start.EntriesBefore);
        var forecast = monstersReply ?? MonstersReply(rules, map, before, start.Round);
        var next = nextRoundReply ?? (monstersReply is null ? RoundReply(rules, map, before, start.Round) : null);
        var commands = CommandRules.From(rules);
        // The card listed first leads, so a monster yet to act draws one at its initiative or above (§3i, items 12a and 13).
        var stamina = players.FirstOrDefault(player => player.ClassId == turn.Actor) is { } mine
            ? ScenarioPace.For(rules, before, mine, start.Round, choosing: false)
            : StaminaPrice.Free;
        var (state, others, reply) = StartOfTurn(
            TurnState.For(PlacedTraps.Complete(map, before, rules), start.Before, actor), rules, players, commands, forecast, next, before, start.Round, cards[0].Initiative, stamina);
        // A character who acts before you brings its summons before yours, and they only take targets away (§3j, A7).
        state = OtherSummons.Before(state, others, FirstInTurn(rules, start.Before, actor));
        // Your summons act just before you do, so the turn is planned on the board they leave (§3j, A6).
        state = OpeningSummons.Play(state, OpeningSummons.BeforeTurn(state, commands, before, start.Round), commands, deck, new GreedyTurn.ExposureCache(reply));
        var ranked = greedy
            ? GreedyTurn.RankWithin(state, cards[0], cards[1], deck, reply, budget ?? DefaultBudget, commands)
            : TurnSearch.RankWithin(state, cards[0], cards[1], deck, reply, budget ?? DefaultBudget, commands, twoOutcomes: true);
        return new TurnAdvice(turn, cards, ranked.Options, null, ranked.Possible)
        {
            Items = ItemBelt.Names(rules, players, turn.Actor),
            Variants = ranked.Variants,
        };
    }

    /// <summary>
    /// What the rest of a turn at an initiative is weighed on (docs/phase-3-plan.md §3i, items 12a and 13): the start with what lasts
    /// beyond the play, the turns the other characters' summons still have to come, and the monsters' reply for the rest of the turn. In it
    /// each monster yet to act draws a card at <paramref name="initiative"/> or above, and one that another character's summon may kill
    /// first counts, card by card, for the chance it is still there. Their turns are played on the board as it stands.
    /// </summary>
    /// <param name="reply">What the monsters are expected to do to the party on a board, split by their cards when it says them.</param>
    internal static (TurnState State, ImmutableArray<OtherTurn> Others, Func<LiveBoard, MonsterReply> Reply) StartOfTurn(
        TurnState start,
        RulesDatabase rules,
        IReadOnlyList<LivePlayer> players,
        CommandRules commands,
        Func<LiveBoard, MonsterReply> reply,
        Func<LiveBoard, MonsterReply>? nextRoundReply,
        IReadOnlyList<JournalEvent> before,
        int round,
        int initiative,
        StaminaPrice? stamina = null)
    {
        TurnState With(Func<LiveBoard, MonsterReply> monsters) =>
            WithLasting(start, rules, players, commands, monsters, nextRoundReply, before, round, stamina: stamina, initiative: initiative);

        var asForecast = With(reply);
        var others = OtherSummons.Played(
            asForecast,
            OtherSummons.InTurn(asForecast, commands, before, round),
            commands,
            owner => DeckOf(rules, players, owner),
            new GreedyTurn.ExposureCache(reply));
        var rest = RestOfTurn(reply, others, ByThenInTurn(rules, start.Live), initiative);
        return (With(rest), others, rest);
    }

    private static Func<LiveBoard, MonsterReply> RestOfTurn(
        Func<LiveBoard, MonsterReply> reply, ImmutableArray<OtherTurn> others, Func<string, int, double> byThen, int initiative)
    {
        if (others.IsEmpty)
            return board => reply(board).Given(initiative);

        var survives = OtherSummons.Survives(others, byThen);
        return board => reply(board).Thinned(survives).Given(initiative);
    }

    /// <summary>
    /// Whether another character has acted by a monster's card at an initiative, in your turn (item 12a): 1 when its own initiative is at
    /// or below the card's, since a player goes first on a tie, and 0 when it is above or nothing shows it.
    /// </summary>
    internal static Func<string, int, double> ByThenInTurn(RulesDatabase rules, LiveBoard board) =>
        (owner, initiative) =>
            board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == owner) is { } theirs
                && (theirs.LongResting || !theirs.CardsPlayed.IsDefaultOrEmpty || theirs.ShownInitiative is not null)
                && FigureInitiative.Of(rules, board.Figures, theirs) <= initiative
                    ? 1
                    : 0;

    /// <summary>The cards the character's next draw comes from; empty when the line does not list them.</summary>
    internal static ImmutableArray<DeckGroup> DeckOf(RulesDatabase rules, IEnumerable<LivePlayer> players, string classId) =>
        players.FirstOrDefault(player => player.ClassId == classId)?.ModifierDeck is { } modifierDeck
            ? DeckSummarizer.DrawGroups(modifierDeck, rules.Modifiers)
            : [];

    /// <summary>
    /// The chance another character's summon acts before you, in your turn: 1 when its owner's initiative is below yours and 0 otherwise.
    /// Each initiative is that of the card the live line lists first, which is the one that leads (<see cref="FigureInitiative"/>); a long
    /// rest, or cards that are not shown, come last.
    /// </summary>
    internal static Func<string, double> FirstInTurn(RulesDatabase rules, LiveBoard board, int actor)
    {
        var yours = FigureInitiative.Of(rules, board.Figures, board.Figures[actor]);
        return owner =>
            board.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == owner) is { } theirs
                && FigureInitiative.Of(rules, board.Figures, theirs) < yours
                ? 1
                : 0;
    }

    /// <summary>
    /// The state with what lasts beyond the play (docs/phase-3-plan.md §3g): the songs a live line shows on the board, every character's,
    /// since they lower what the monsters do to everyone, and, when there is a reply for it, what next round holds. What a disadvantage song
    /// would take off is only worked out, with one more forecast of the board as it stands, when the search comes to price one. What the
    /// rules say about conditions on monsters comes along too (§3h), and the Shield and Retaliate each monster has against an attack (§3i).
    /// Next round's reply is asked about the board as it will find the monsters' conditions (<see cref="MonsterTiming.NextRound"/>).
    /// </summary>
    /// <param name="nextRoundReply">What the monsters are expected to do next round; nothing is priced beyond this round when null.</param>
    /// <param name="before">The journal's lines before the moment advised, which say which monsters have had their turn this round.</param>
    /// <param name="alsoActed">
    /// Monsters counted as having had their turn besides those whose decks have drawn: those an opening board has moved (§3i, item 11). Like
    /// those yet to act, they lose the conditions that go at the end of their turn before next round, since that turn is this round's.
    /// </param>
    /// <param name="initiative">
    /// The initiative you act at, which says who of your other characters can still use an element you leave this round (§3o); null while
    /// the cards are chosen, when only next round's use counts.
    /// </param>
    internal static TurnState WithLasting(
        TurnState state,
        RulesDatabase rules,
        IEnumerable<LivePlayer> players,
        CommandRules commands,
        Func<LiveBoard, MonsterReply> reply,
        Func<LiveBoard, MonsterReply>? nextRoundReply,
        IReadOnlyList<JournalEvent> before,
        int round,
        ImmutableHashSet<string>? alsoActed = null,
        StaminaPrice? stamina = null,
        int? initiative = null)
    {
        var people = players.ToList();
        var characterDecks = new ConcurrentDictionary<string, ImmutableArray<DeckGroup>>(StringComparer.Ordinal);
        ImmutableArray<DeckGroup> CharacterDeck(string classId) => characterDecks.GetOrAdd(classId, id => DeckOf(rules, people, id));
        var decks = MonsterDeckTracker.From(rules, before, round);
        var drawn = MonsterTiming.Acted(state.Live, decks);
        var acted = alsoActed is null ? drawn : drawn.Union(alsoActed);
        var lasting = state
            .WithConditionRules(ConditionRules.From(rules))
            .WithDefences(MonsterDefences.From(rules, decks))
            .WithGround(GroundRules.From(rules, GroundRules.LevelOf(before, state.Live)))
            .WithStamina(stamina ?? state.Stamina)
            .WithHorizons(Horizon.OfCharacters(people, state.Live.Phase == ScenarioSegmenter.CardSelection))
            .WithInitiatives(SummonAi.MonsterInitiative(rules, decks))
            .WithNames(figure => ActorNames.OfFigure(rules, figure))
            .WithActed(acted)
            .WithSongs(SongBoard.From(rules, people, commands.Owners, () => SongPricing.MuddledRatios(reply, state.Live)))
            .WithElementWorth(ElementWorth.Of(rules.AbilityCards, people, state.Live, state.Actor.ClassId, initiative, CharacterDeck))
            .WithDecks(CharacterDeck)
            .WithSummonRules(commands)
            .WithAttacks(AllyAttacks.Of(rules.AbilityCards, people, commands, CharacterDeck, state.Live));
        // The items the acting character can use, and what keeping each is worth, which rests on the figures above (§3p).
        lasting = ItemBelt.Equip(lasting, rules, people, CharacterDeck(state.Actor.ClassId));
        // Where the character is heading in the room, when something calls for moving (§3s).
        lasting = lasting.WithGoals(ProgressSetup.For(lasting, rules, people, before, lasting.Stamina.TurnValue));
        if (nextRoundReply is null)
            return lasting;

        var ahead = new RoundAhead(
            nextRoundReply,
            MonsterTiming.NextRound(state.Live, drawn),
            SongsInHand(rules, people, state.Actor.ClassId),
            acted,
            LastFought(state.Live, before));
        return lasting.WithAhead(ahead);
    }

    /// <summary>
    /// In a room with no enemy, the board of the journal's last line with one on it, which is what a song slot is judged by: the next song
    /// will be sung at monsters not yet in view (§3s, decision 4). Null while an enemy is on the board.
    /// </summary>
    private static LiveBoard? LastFought(LiveBoard now, IReadOnlyList<JournalEvent> before)
    {
        if (ProgressSetup.AnyEnemy(now))
            return null;

        for (var index = before.Count - 1; index >= 0; index--)
        {
            if (before[index].Kind == JournalKind.Live && LiveBoard.From(before[index]) is var board && ProgressSetup.AnyEnemy(board))
                return board;
        }
        return null;
    }

    /// <summary>The songs in the hand of the character, which a song slot could let her sing without losing one she has up.</summary>
    private static ImmutableArray<Song> SongsInHand(RulesDatabase rules, IEnumerable<LivePlayer> players, string classId) =>
    [
        .. players
            .Where(player => player.ClassId == classId)
            .SelectMany(player => player.HandCards)
            .Select(id => rules.AbilityCards.TryGetValue(id, out var card) ? SongReader.Of(card) : null)
            .OfType<Song>(),
    ];

    /// <summary>
    /// The Threat forecast on the board a card choice starts from, as <see cref="MonstersReply"/>, with where each monster ends its turn on
    /// each of its cards, which says where each lead finds it (docs/phase-3-plan.md §3i, items 8 and 11).
    /// </summary>
    internal static MonsterReply StartReply(RulesDatabase rules, BoardMap map, LiveBoard board, IReadOnlyList<JournalEvent> before, int round) =>
        ReplyOf(ThreatForecaster.Forecast(rules, map, board, MonsterDeckTracker.From(rules, before, round), MonsterRules.Observed, ends: true), board);

    /// <summary>
    /// One monster's cards solved on a board, by its place among the figures, with where each takes it; nothing for a monster with no card
    /// to draw. An opening board moves the monsters one by one, each solved past the ones before it (§3i, item 11). Safe from several threads.
    /// </summary>
    internal static Func<LiveBoard, int, MonsterByCard?> EndsSolver(RulesDatabase rules, BoardMap map, IReadOnlyList<JournalEvent> before, int round)
    {
        var decks = MonsterDeckTracker.From(rules, before, round);
        return (board, figure) => ThreatForecaster
            .Forecast(rules, map, board, decks, MonsterRules.Observed, only: ImmutableHashSet.Create(figure), ends: true)
            .ByCard
            .SingleOrDefault();
    }

    /// <summary>
    /// The Threat forecast of the monsters next round: as <see cref="MonstersReply"/>, with the decks as this round's draws leave them and
    /// nobody drawn yet, so that every monster acts, the ones that have acted this round included.
    /// </summary>
    public static Func<LiveBoard, MonsterReply> RoundReply(RulesDatabase rules, BoardMap map, IReadOnlyList<JournalEvent> before, int round) =>
        MonstersReply(rules, map, before, round + 1);

    /// <summary>
    /// The Threat forecast of the monsters yet to act, turned into the expected damage to each party figure by class, and what each monster
    /// does of it: what <see cref="For"/> uses when it is not given another.
    /// </summary>
    /// <param name="before">The journal's lines before the moment advised, which the monsters' decks are rebuilt from.</param>
    public static Func<LiveBoard, MonsterReply> MonstersReply(RulesDatabase rules, BoardMap map, IReadOnlyList<JournalEvent> before, int round) =>
        ReplyFrom(rules, map, MonsterDeckTracker.From(rules, before, round));

    /// <summary><see cref="MonstersReply"/> from decks as they stand: a round played forward says which kinds have acted (§3u).</summary>
    internal static Func<LiveBoard, MonsterReply> ReplyFrom(RulesDatabase rules, BoardMap map, MonsterDeckTracker decks)
    {
        PreparedBoard? kept = null; // the map's grid and what the solver works out about it, kept for every board the query asks about
        // Boards a turn leaves often differ only in health; each such group is forecast once, and shares its reply's Alone forecasts too.
        var known = new ConcurrentDictionary<string, Lazy<MonsterReply>>(StringComparer.Ordinal);

        MonsterReply Forecast(LiveBoard board, IReadOnlySet<int>? only, bool ordered)
        {
            // Boards may be asked about from several threads. Each works from the one it read; a board that does not fit it replaces it for
            // the next, and a thread that did so while another did too has only prepared a board twice.
            var prepared = kept;
            if (prepared is null || !prepared.Fits(board))
                kept = prepared = SituationBuilder.Prepare(map, board);
            return ordered
                ? ReplyOf(OrderedForecast.Forecast(rules, map, board, decks, MonsterRules.Observed, prepared, only), board) with { Ordered = true }
                : ReplyOf(ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Observed, prepared, only), board);
        }

        MonsterReply Whole(LiveBoard board, bool ordered)
        {
            // A card that stops or hinders a monster asks about it again, often more than once: each is worked out once for the board.
            var again = new ConcurrentDictionary<string, Lazy<MonsterReply>>(StringComparer.Ordinal);
            return Forecast(board, null, ordered) with
            {
                Alone = (monster, added) => again.GetOrAdd(
                    $"{monster}|{string.Join('+', added.Order(StringComparer.Ordinal))}",
                    _ => new Lazy<MonsterReply>(
                        () => Alone((conditioned, only) => Forecast(conditioned, only, ordered), board, monster, added),
                        LazyThreadSafetyMode.ExecutionAndPublication)).Value,
            };
        }

        return board =>
        {
            // The monsters still to act are played in turn when the card of each is known, which at a card choice none is (§3n). Whether one of
            // them then reaches a summon's health turns on that health, which the forecast otherwise does not read.
            var ordered = OrderedForecast.Applies(rules, board, decks);
            // An element a monster's card takes changes what it does (§3o); one no card takes does not, and is left out of the key.
            var key = (ordered ? ForecastKey(board) + SummonHealthKey(board) : ForecastKey(board)) + MonsterBonus.KeyOf(rules, board);
            return known.GetOrAdd(key, _ => new Lazy<MonsterReply>(() => Whole(board, ordered), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        };
    }

    /// <summary>The health and shield of each figure of yours that a monster's attacks can take off the board, in the board's order.</summary>
    private static string SummonHealthKey(LiveBoard board) =>
        "#" + string.Join(',', board.Figures.Where(figure => figure.Role != FigureRole.Player && SituationBuilder.IsTarget(figure)).Select(figure => $"{figure.Health}+{figure.Shield}"));

    /// <summary>
    /// What tells apart boards the forecast could answer differently: all it reads of each figure, in the board's order, and who each
    /// monster is, since the reply names it and a push can move one onto the tile another of its class stood on. Health is not among it,
    /// since the forecast reads it only for each hero's chance of dying, which the reply leaves out. Nor is a condition on a player or a
    /// summon but Poison and Sleep, the two the forecast reads on them: without this, a character strengthened by a card would have every
    /// board after it forecast again. Tests hold the forecast to both. The traps the plays used up are among it: the monsters walk through those.
    /// </summary>
    internal static string ForecastKey(LiveBoard board) =>
        string.Join('|', board.Figures.Select(figure =>
            $"{(int)figure.Role}:{figure.ClassId}:{figure.Faction}:{figure.Level}:{figure.X},{figure.Y}:{figure.LongResting}"
            + $":{ForecastConditions(figure)}"
            + $":{(figure.CardsPlayed.IsDefaultOrEmpty ? "" : string.Join(',', figure.CardsPlayed))}:{figure.ShownInitiative}"
            + $":{(figure.Role == FigureRole.Monster ? figure.Id : "")}:{figure.Card}"))
        + board.SprungKey();

    private static string ForecastConditions(BoardFigure figure)
    {
        if (figure.Role != FigureRole.Monster)
            return (figure.IsPoisoned ? CardConditions.Poison : "") + (figure.Has("Sleep") ? "Sleep" : "");
        return figure.Conditions.IsDefaultOrEmpty ? "" : string.Join('+', figure.Conditions.Order(StringComparer.Ordinal));
    }

    /// <summary>The monster keyed <paramref name="monster"/> forecast with <paramref name="added"/> on it, the others as they stand; nothing when the board has no such monster.</summary>
    private static MonsterReply Alone(Func<LiveBoard, IReadOnlySet<int>?, MonsterReply> forecast, LiveBoard board, string monster, ImmutableArray<string> added)
    {
        var index = Enumerable.Range(0, board.Figures.Length)
            .FirstOrDefault(figure => board.Figures[figure].Role == FigureRole.Monster && MonsterReply.KeyOf(board.Figures[figure]) == monster, -1);
        if (index < 0)
            return MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

        var standing = board.Figures[index];
        var conditioned = board with { Figures = board.Figures.SetItem(index, standing with { Conditions = [.. standing.Conditions.Union(added, StringComparer.OrdinalIgnoreCase)] }) };
        return forecast(conditioned, ImmutableHashSet.Create(index));
    }

    private static MonsterReply ReplyOf(ThreatForecast forecast, LiveBoard board)
    {
        var toParty = forecast.Targets
            .GroupBy(target => target.ClassId)
            .ToImmutableDictionary(group => group.Key, group => group.Sum(target => target.Expected));
        return new MonsterReply(toParty)
        {
            ByMonster = forecast.Monsters.ToImmutableDictionary(share => MonsterReply.KeyOf(board.Figures[share.Figure]), share => share.Expected),
            Attacks = forecast.Monsters.ToImmutableDictionary(share => MonsterReply.KeyOf(board.Figures[share.Figure]), share => share.Attacks),
            Cards = forecast.ByCard.ToImmutableDictionary(monster => MonsterReply.KeyOf(board.Figures[monster.Figure])),
            Redirects =
            [
                .. forecast.Redirects.Select(redirect =>
                {
                    var (monster, dead, target) = (board.Figures[redirect.Monster], board.Figures[redirect.Dead], board.Figures[redirect.Target]);
                    return new MonsterRedirect(MonsterReply.KeyOf(monster), monster.ClassId, dead.ClassId, dead.Role, target.ClassId, target.Role, redirect.Chance);
                }),
            ],
        };
    }
}
