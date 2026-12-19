using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>
/// "What should I do next?" answered from the journal as it stands (docs/phase-3-plan.md, P3-M6). The latest live line says what is on: a card
/// selection when the phase is the selection phase, otherwise a turn, and <see cref="ActingNow"/> says whose. The two advisors do the
/// weighing; this chooses what to ask them, for whom, and turns what comes back into the top three plays with their figures and a why.
/// </summary>
/// <remarks>
/// Honest mode: only a character whose cards the live line lists is advised. In co-op the line counts another player's cards and does not list
/// them, so that player is never advised and nothing here reads what is not shown.
/// </remarks>
public static class LiveAdvisor
{
    /// <summary>The plan's 3 s, shared by every character that is advised.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(3);

    private const int PlaysShown = 3;
    private const int CardsInATurn = 2;
    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const string SecondHalfTitle = "Second half: ";
    private static readonly TimeSpan LeastPerCharacter = TimeSpan.FromMilliseconds(750);

    /// <param name="events">The journal so far: the latest live line and map line in it are the board, and the lines before the live line are what the monsters' decks are rebuilt from.</param>
    /// <param name="budget">How long to weigh plays in all; split between the characters advised, none getting under 750 ms. <see cref="DefaultBudget"/> when left out.</param>
    /// <param name="monstersReply">What the monsters are expected to do to the party on a board; the Threat forecast when left out.</param>
    /// <param name="nextRoundReply">What the monsters are expected to do next round, every monster acting; the Threat forecast with next round's decks when both replies are left out, and none (nothing priced beyond this round) when only <paramref name="monstersReply"/> is given.</param>
    public static LiveAnswer Ask(
        IReadOnlyList<JournalEvent> events,
        RulesDatabase rules,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        Func<LiveBoard, MonsterReply>? nextRoundReply = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(rules);

        var clock = Stopwatch.StartNew();
        var lastLive = LastIndexOf(events, JournalKind.Live);
        if (lastLive < 0)
            return Answer(0, null, [], "There is no live line yet: the plugin has not reported a scenario.", false, clock);

        // The journal as the game stands: an earlier scenario and a try at a round that was played again are not part of it.
        var played = PlayedHistory.Before(events, lastLive);
        IReadOnlyList<JournalEvent> standing = [.. played, .. events.Skip(lastLive)];
        var liveAt = played.Count;

        var live = standing[liveAt];
        var state = LiveState.From(live);
        var board = LiveBoard.From(live);
        var mapAt = LastIndexOf(standing, JournalKind.Map);
        var map = mapAt < 0 ? null : BoardMap.From(standing[mapAt]);
        var before = monstersReply is null && map is not null ? played : null;
        var reply = monstersReply ?? (before is null ? null : TurnAdvisor.MonstersReply(rules, map!, before, live.Round));
        var next = nextRoundReply ?? (before is null ? null : TurnAdvisor.RoundReply(rules, map!, before, live.Round));
        // Yours is what the plugin says (§4c: `yours`), and without it, the characters whose cards are listed. An ally whose cards a
        // sharing choice lists is not advised here, but its chosen cards are used (§4d D1).
        var yours = state.Players.Where(player => player.IsMine).ToList();
        var context = new Context(standing, liveAt, live, board, map, rules, reply, next, state.Players);

        if (live.Phase == SelectionPhase)
        {
            // With no card in hand there are still the rests to weigh (§3r).
            var hands = yours.Where(player => player.HandCards.Length > 0 || player.DiscardCards.Length >= RestRanking.DiscardToRest).ToList();
            var (advised, assumed, selected) = Selections(context, hands, budget);
            var note = hands.Count == 0 ? "None of your characters' hands are listed in the live line." : assumed;
            var chosen = Answer(live.Round, live.Phase, advised, note, false, clock);
            // Another player's character whose cards the line lists takes a seat in the plan (§4d D2): its choice is kept, or suggested.
            return Solo(context) is { } together
                ? chosen with { FollowUp = PartyFollowUp.AtChoice(together, selected, [.. state.Players.Where(player => !player.IsMine)]) }
                : chosen;
        }

        var acting = ActingNow.Of(standing, board);
        switch (acting.Kind)
        {
            case ActorKind.Monster:
                return Answer(live.Round, live.Phase, [], $"{Called(rules, acting)} is acting. Your turn comes when it has acted.", false, clock);
            case ActorKind.Summon:
                return Answer(live.Round, live.Phase, [], $"Your {Called(rules, acting)} is taking its turn. Ask again on your turn.", false, clock);
            case ActorKind.Character:
                var named = yours.Where(player => player.ClassId == acting.ClassId).ToList();
                var hidden = named.Count == 0 ? NotAdvised(rules, acting, state.Players) : null;
                var turns = Turns(context, named, budget);
                var taken = Answer(live.Round, live.Phase, [.. turns.Select(turn => turn.Character)], hidden, false, clock);
                return turns is [{ Advice: { } only } single] && Solo(context) is { } party
                    ? taken with { FollowUp = PartyFollowUp.AtTurn(party, named[0], only, LedAt(context, acting.ClassId!), single.Prefix) }
                    : taken;
            default:
                var candidates = yours.Where(player => player.RoundCards.Length > 0).ToList();
                var provisional = candidates.Count == 0
                    ? "None of your characters has cards chosen to play."
                    : "The game has not said who is acting, so this is the advice for each of your characters with cards to play.";
                return Answer(live.Round, live.Phase, [.. Turns(context, candidates, budget).Select(turn => turn.Character)], provisional, candidates.Count > 0, clock);
        }
    }

    /// <summary>What the player calls the acting figure: the name the game gives it, or the id the journal carries when the rules have none.</summary>
    private static string Called(RulesDatabase rules, ActingActor actor) => (actor.Kind, actor.ClassId) switch
    {
        (_, null) => "Someone",
        (ActorKind.Monster, { } id) => ActorNames.OfMonster(rules, id),
        (ActorKind.Summon, { } id) => ActorNames.OfSummon(rules, id),
        (_, { } id) => ActorNames.OfCharacter(rules, id),
    };

    private sealed record Context(
        IReadOnlyList<JournalEvent> Events,
        int LiveAt,
        JournalEvent Live,
        LiveBoard Board,
        BoardMap? Map,
        RulesDatabase Rules,
        Func<LiveBoard, MonsterReply>? Reply,
        Func<LiveBoard, MonsterReply>? NextReply,
        ImmutableArray<LivePlayer> Players);

    /// <summary>The advice for each character's card choice, and what it assumed about the board, said once however many characters it is for.</summary>
    /// <summary>A character's turn as it is answered, with the advice behind it, which the party's check of the turn starts from (§3v).</summary>
    private sealed record TurnAnswer(LiveCharacter Character, TurnAdvice? Advice = null, string Prefix = "");

    /// <summary>What the second answer is worked out from, in solo play with more than one character; null otherwise.</summary>
    private static PartyAsk? Solo(Context context) =>
        context.Map is { } map && context.Players.Length > 1 && context.Players.All(IsListed)
            ? new PartyAsk(map, context.Board, context.Live.Round, context.Rules, context.Players, [.. context.Events.Take(context.LiveAt)])
            : null;

    private static (ImmutableArray<LiveCharacter> Characters, string? Note, List<(LivePlayer Player, SelectionAdvice Advice)> Advised) Selections(Context context, List<LivePlayer> players, TimeSpan? budget)
    {
        var each = Share(budget, players.Count);
        var selection = new RecordedSelection(context.Live.Round, context.Live, context.Board, context.Map, context.LiveAt, ImmutableDictionary<string, ImmutableArray<int>>.Empty, []);
        var advised = players
            .Select(player => (Player: player, Advice: CardSelectionAdvisor.For(selection, player.ClassId, context.Rules, context.Events, context.Reply, each, context.NextReply)))
            .ToList();
        var notes = advised.Select(entry => entry.Advice.Note).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return ([.. advised.Select(entry => FromSelection(entry.Advice, entry.Player, context.Rules))], notes.Count == 0 ? null : string.Join(" ", notes), advised);
    }

    private static List<TurnAnswer> Turns(Context context, List<LivePlayer> players, TimeSpan? budget)
    {
        var each = Share(budget, players.Count);
        return [.. players.Select(player => TurnOf(context, player, each))];
    }

    private static TurnAnswer TurnOf(Context context, LivePlayer player, TimeSpan budget)
    {
        var chosen = player.RoundCards;
        var name = ActorNames.OfCharacter(context.Rules, player.ClassId);
        if (chosen.Length == 0)
            return new TurnAnswer(LiveCharacter.Without(player.ClassId, AdviceMode.Turn, $"{name} has no cards chosen to play: a rest, or the turn is over."));
        if (chosen.Length == 1)
            return SecondHalf(context, player, name, chosen[0], budget);
        if (chosen.Length != CardsInATurn)
            return new TurnAnswer(LiveCharacter.Without(player.ClassId, AdviceMode.Turn, $"{name} has {chosen.Length} cards chosen, not two."));

        var turn = new RecordedTurn(context.Live.Round, player.ClassId, [StandIn(context, player, chosen[0])]);
        return FromTurn(TurnAdvisor.For(turn, context.Rules, context.Events, context.Reply, budget, nextRoundReply: context.NextReply), player, context.Rules);
    }

    /// <summary>The turn as the advisors read it: one half whose board is the latest live line, which is where the advice starts from.</summary>
    private static RecordedHalf StandIn(Context context, LivePlayer player, int cardId) =>
        new(
            context.Live.Round,
            cardId,
            null,
            [new RecordedAbility(player.ClassId, "Live", null)],
            context.Board,
            context.Board,
            context.Map,
            false,
            [],
            [],
            0)
        {
            BeforeLine = context.Live,
            EntriesBefore = context.LiveAt,
        };

    /// <summary>
    /// One card is left, so the turn has one half to play: the slot of that card the first half did not use, as the card's own half or as the
    /// default action of the slot. The first half is read from the journal (it is closed by the live line the advice starts from) and the
    /// halves are weighed on the board that line shows, which is the one the first half left.
    /// </summary>
    private static TurnAnswer SecondHalf(Context context, LivePlayer player, string name, int cardId, TimeSpan budget)
    {
        TurnAnswer Without(string reason) => new(LiveCharacter.Without(player.ClassId, AdviceMode.Turn, reason));

        if (context.Map is not { } map || context.Reply is not { } reply)
            return Without("there is no map line before the turn");
        if (!context.Rules.AbilityCards.TryGetValue(cardId, out var card))
            return Without($"card {cardId} is not in the rules");
        var actor = context.Board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == player.ClassId);
        if (actor < 0)
            return Without($"{name} is not on the board");
        if (FirstHalfOf(context, player.ClassId) is not { } first || RecordedHalfCheck.SlotPlayed(first, context.Rules) is not { } played)
            return Without($"{name} has one card left to play, and which half of the other card was played is not known, so the half left is not either.");

        var left = played == HalfSlot.Top ? HalfSlot.Bottom : HalfSlot.Top;
        var deck = player.ModifierDeck is { } modifierDeck ? DeckSummarizer.DrawGroups(modifierDeck, context.Rules.Modifiers) : [];
        var commands = CommandRules.From(context.Rules);
        IReadOnlyList<JournalEvent> before = [.. context.Events.Take(context.LiveAt)];
        // The live line does not show what the first half infused, which lands when the turn ends (§3o). It goes on the board the turn
        // starts from, so that the second half is not credited with it.
        var elements = InfusedBy(first, played, context.Rules).Aggregate(context.Board.Elements, (board, element) => board.Infuse(element));
        var (state, _, rest) = TurnAdvisor.StartOfTurn(
            TurnState.For(PlacedTraps.Complete(map, before, context.Rules), context.Board with { Elements = elements }, actor), context.Rules,
            context.Players, commands, reply, context.NextReply,
            before, context.Live.Round, LedAt(context, player.ClassId), ScenarioPace.For(context.Rules, before, player, context.Live.Round, choosing: false));
        // The live line shows no shields, so the first half's are read from what the game logged for it (§3t, T2).
        state = state.WithOpeningShields(ShieldsOf(first));
        var ranked = GreedyTurn.RankHalfWithin(state, card, left, deck, rest, budget, commands);
        var turn = new RecordedTurn(context.Live.Round, player.ClassId, [StandIn(context, player, cardId)]);
        return FromTurn(new TurnAdvice(turn, [card], ranked.Options, null, ranked.Possible), player, context.Rules, SecondHalfTitle);
    }

    /// <summary>The elements a half's card infuses, in the slot it was played; a default action infuses none.</summary>
    private static ImmutableArray<string> InfusedBy(RecordedHalf half, HalfSlot played, RulesDatabase rules) =>
        half.DefaultAbility is null && rules.AbilityCards.TryGetValue(half.CardId, out var card)
            ? (played == HalfSlot.Top ? card.Top : card.Bottom).Infusions
            : [];

    /// <summary>The shields a half gave, added up for each class: they last the round, so the half after it is weighed with them up.</summary>
    private static ImmutableDictionary<string, double> ShieldsOf(RecordedHalf half) =>
        half.Shielded.GroupBy(shield => shield.ClassId, StringComparer.Ordinal).ToImmutableDictionary(group => group.Key, group => (double)group.Sum(shield => shield.Amount));

    /// <summary>
    /// The initiative the character acts at this round: that of the card listed first in the latest line of the round that lists both its
    /// round cards, since by the second half only one is left and it need not be the one that led (docs/phase-3-plan.md §3i, decision 10).
    /// 0, which leaves every monster card possible, when no line of the round does.
    /// </summary>
    private static int LedAt(Context context, string classId)
    {
        for (var index = context.LiveAt; index >= 0; index--)
        {
            var line = context.Events[index];
            if (line.Kind != JournalKind.Live)
                continue;
            if (line.Round != context.Live.Round)
                break;
            if (LiveState.From(line).Players.FirstOrDefault(player => player.ClassId == classId) is { RoundCards.Length: CardsInATurn } both)
                return context.Rules.AbilityCards.TryGetValue(both.RoundCards[0], out var lead) ? lead.Initiative : 0;
            if (line.Phase == SelectionPhase)
                break;
        }
        return 0;
    }

    /// <summary>The half the character played first in this round, which the live line the advice starts from closed; null when the journal has none.</summary>
    private static RecordedHalf? FirstHalfOf(Context context, string classId)
    {
        var roundStart = 0;
        for (var index = context.LiveAt; index >= 0; index--)
        {
            if (context.Events[index].Kind == JournalKind.Live && context.Events[index].Phase == SelectionPhase)
            {
                roundStart = index;
                break;
            }
        }
        var lines = context.Events.Skip(roundStart).Take(context.LiveAt + 1 - roundStart).ToList();
        return RecordedHalfExtractor.Extract(lines).LastOrDefault(half => half.Actor == classId && half.Round == context.Live.Round);
    }

    private static TurnAnswer FromTurn(TurnAdvice advice, LivePlayer player, RulesDatabase rules, string titlePrefix = "")
    {
        var classId = advice.Turn.Actor;
        if (advice.Unavailable is { } reason)
            return new TurnAnswer(LiveCharacter.Without(classId, AdviceMode.Turn, reason));

        var plays = advice.Options.Take(PlaysShown)
            .Select(option => Play(option, advice.Cards, player, rules, titlePrefix + string.Join(", then ", option.Halves.Select(half => PlayText.HalfName(rules, advice.Cards, half))), titlePrefix.Length == 0 ? 1 : 2))
            .ToImmutableArray();
        var notPriced = advice.Options.SelectMany(option => option.Unpriced).Distinct(StringComparer.Ordinal).ToImmutableArray();
        var character = new LiveCharacter(classId, AdviceMode.Turn, WithWhy(plays), null, advice.Options.Length, advice.Possible, advice.Complete, notPriced);
        return new TurnAnswer(character, advice, titlePrefix);
    }

    private static LiveCharacter FromSelection(SelectionAdvice advice, LivePlayer player, RulesDatabase rules)
    {
        if (advice.Unavailable is { } reason)
            return LiveCharacter.Without(advice.ClassId, AdviceMode.Selection, reason);

        var ranked = advice.Ranked;
        var plays = ranked.Choices.Take(PlaysShown)
            .Select(choice => choice.Rest is { } rest ? RestPlay(rest, player, rules) : PairPlay(choice.Pair!, player, rules))
            .ToImmutableArray();
        var notPriced = ranked.Choices.SelectMany(choice => choice.Best.Unpriced).Distinct(StringComparer.Ordinal).ToImmutableArray();
        return new LiveCharacter(advice.ClassId, AdviceMode.Selection, WithWhy(plays), null, ranked.Weighed, ranked.Possible, ranked.Complete, notPriced);
    }

    /// <summary>A pair of a card choice as a play, with one more step line for another board whose turn reads differently (§3l, L6).</summary>
    internal static LivePlay PairPlay(CardPair pair, LivePlayer player, RulesDatabase rules)
    {
        ImmutableArray<AbilityCard> cards = [pair.First, pair.Second];
        var play = Play(pair.Best, cards, player, rules, PlayText.PairTitle(rules, pair));
        var other = PlayText.OtherBoardLine(rules, cards, pair.Cases);
        return play with
        {
            Steps = other is null ? play.Steps : play.Steps.Add(other),
            Boards = Math.Max(1, pair.Cases.Length),
            Timing = PlayTiming.Of(pair, rules),
            Lead = new PlayLead(pair.Lead.Id, pair.Lead.Initiative),
        };
    }

    /// <summary>
    /// A rest as a play: what it does in words, then the steps of its turn — your summons' before a long rest, the pair's after a short one —
    /// and the turns of stamina it costs.
    /// </summary>
    internal static LivePlay RestPlay(RestOption rest, LivePlayer player, RulesDatabase rules)
    {
        var title = PlayText.RestTitle(rules, rest);
        var play = rest.Pair is { } pair
            ? PairPlay(pair with { Best = rest.Best }, player, rules) with { Title = title }
            : Play(rest.Best, [], player, rules, title);
        return play with { Steps = play.Steps.Insert(0, PlayText.RestLine(rules, rest)), StaminaTurns = rest.StaminaTurns, Rest = rest.Pair is null ? "long" : "short" };
    }

    /// <param name="firstOrder">The order of the turn's first half: 1, or 2 when the half before it has been played already.</param>
    internal static LivePlay Play(TurnOption option, IEnumerable<AbilityCard> cards, LivePlayer player, RulesDatabase rules, string title, int firstOrder = 1)
    {
        // What your summons do before your first half comes first (§3j, A8), and what the monsters then do instead last (§3n, N6).
        var steps = option.Opening.Select(opening => PlayText.OpeningLine(rules, opening))
            .Concat(option.Halves.SelectMany(half => PlayText.CommandedLines(rules, half).Prepend(PlayText.HalfLine(rules, cards, half))))
            .Concat(PlayText.ItemLines(option))
            .Concat(PlayText.ElementLines(rules, option.ElementNotes))
            .Concat(PlayText.SummonLines(rules, option.SummonNotes))
            .Concat(PlayText.AllyLines(rules, option.AllyNotes))
            .Concat(PlayText.BonusLines(rules, option.BonusNotes))
            .Concat(PlayText.RedirectLines(rules, option.Redirects))
            .Concat(PlayText.DoorLines(option));
        // A card played this round counts as discarded, which is how the stamina arithmetic reads the pile it would be lost from.
        var stamina = StaminaMath.TurnsLostTo(option.CardsLost, player.HandCount, player.DiscardCount + player.RoundCount);
        var saving = option.Savings.OrderByDescending(found => found.Damage).Select(found => found with { Monster = ActorNames.OfMonster(rules, found.Monster) }).FirstOrDefault();
        return new LivePlay(title, [.. steps], option.Damage, option.Kills, option.Healing, option.Exposure, stamina, option.Score, "") { NextRound = option.NextRound, Saving = saving, Ground = option.Ground, StaminaWorth = option.StaminaCost, ElementsNow = option.ElementsNow, Progress = option.Progress, OpensDoor = option.Opens is not null, Cards = CardsOf(option, firstOrder) };
    }

    /// <summary>The halves of a turn as the overlay draws them: the card, the half played, and the order.</summary>
    private static ImmutableArray<PlayCard> CardsOf(TurnOption option, int firstOrder) =>
        [.. option.Halves.Select((half, index) => new PlayCard(half.CardId, half.Slot == HalfSlot.Top ? "top" : "bottom", firstOrder + index, half.IsDefault, half.Loses, half.Item))];

    private static ImmutableArray<LivePlay> WithWhy(ImmutableArray<LivePlay> plays) =>
        [.. plays.Select((play, index) => play with
        {
            Why = PlayWhy.Of(index + 1, play, plays[0], index == 0 && plays.Length > 1 ? plays[1] : null),
        })];

    /// <summary>A character whose cards the line lists, not only counts.</summary>
    /// <summary>
    /// The plugin lists a character's hand and round cards, and its modifier deck, only when those cards are the player's to see. Its discard,
    /// lost and board cards are face up for everyone, so a pile that has cards in it says nothing about whose character this is (docs/phase-4-plan.md §4a).
    /// </summary>
    private static bool IsListed(LivePlayer player) => !player.CardsHidden;

    /// <summary>Why nobody is advised for the acting character: it is another player's whose cards are listed (they count in the plans, the turn is theirs), or its cards are not listed at all.</summary>
    private static string NotAdvised(RulesDatabase rules, ActingActor acting, ImmutableArray<LivePlayer> players)
    {
        var name = Called(rules, acting);
        var ally = players.FirstOrDefault(player => player.ClassId == acting.ClassId);
        return ally is not null && IsListed(ally)
            ? $"{name} is another player's character: its cards are listed and count in the plans, but its turn is not yours to play."
            : $"{name} is acting, and its cards are not listed to you.";
    }

    private static TimeSpan Share(TimeSpan? budget, int characters)
    {
        var total = budget ?? DefaultBudget;
        var each = TimeSpan.FromTicks(total.Ticks / Math.Max(1, characters));
        return each < LeastPerCharacter ? LeastPerCharacter : each;
    }

    private static int LastIndexOf(IReadOnlyList<JournalEvent> events, JournalKind kind)
    {
        for (var index = events.Count - 1; index >= 0; index--)
        {
            if (events[index].Kind == kind)
                return index;
        }
        return -1;
    }

    private static LiveAnswer Answer(int round, string? phase, ImmutableArray<LiveCharacter> characters, string? note, bool provisional, Stopwatch clock) =>
        new(round, phase, characters, note, provisional, clock.ElapsedMilliseconds);
}
