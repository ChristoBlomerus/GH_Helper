using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Recorded;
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
        var yours = state.Players.Where(IsListed).ToList();
        var context = new Context(standing, liveAt, live, board, map, rules, reply, next, state.Players);

        if (live.Phase == SelectionPhase)
        {
            var hands = yours.Where(player => player.HandCards.Length > 0).ToList();
            var (advised, assumed) = Selections(context, hands, budget);
            var note = hands.Count == 0 ? "None of your characters' hands are listed in the live line." : assumed;
            return Answer(live.Round, live.Phase, advised, note, false, clock);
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
                var hidden = named.Count == 0 ? $"{Called(rules, acting)} is acting, and its cards are not listed to you." : null;
                return Answer(live.Round, live.Phase, Turns(context, named, budget), hidden, false, clock);
            default:
                var candidates = yours.Where(player => player.RoundCards.Length > 0).ToList();
                var provisional = candidates.Count == 0
                    ? "None of your characters has cards chosen to play."
                    : "The game has not said who is acting, so this is the advice for each of your characters with cards to play.";
                return Answer(live.Round, live.Phase, Turns(context, candidates, budget), provisional, candidates.Count > 0, clock);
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
    private static (ImmutableArray<LiveCharacter> Characters, string? Note) Selections(Context context, List<LivePlayer> players, TimeSpan? budget)
    {
        var each = Share(budget, players.Count);
        var selection = new RecordedSelection(context.Live.Round, context.Live, context.Board, context.Map, context.LiveAt, ImmutableDictionary<string, ImmutableArray<int>>.Empty, []);
        var advised = players
            .Select(player => (Player: player, Advice: CardSelectionAdvisor.For(selection, player.ClassId, context.Rules, context.Events, context.Reply, each, context.NextReply)))
            .ToList();
        var notes = advised.Select(entry => entry.Advice.Note).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        return ([.. advised.Select(entry => FromSelection(entry.Advice, entry.Player, context.Rules))], notes.Count == 0 ? null : string.Join(" ", notes));
    }

    private static ImmutableArray<LiveCharacter> Turns(Context context, List<LivePlayer> players, TimeSpan? budget)
    {
        var each = Share(budget, players.Count);
        return [.. players.Select(player => TurnOf(context, player, each))];
    }

    private static LiveCharacter TurnOf(Context context, LivePlayer player, TimeSpan budget)
    {
        var chosen = player.RoundCards;
        var name = ActorNames.OfCharacter(context.Rules, player.ClassId);
        if (chosen.Length == 0)
            return LiveCharacter.Without(player.ClassId, AdviceMode.Turn, $"{name} has no cards chosen to play: a rest, or the turn is over.");
        if (chosen.Length == 1)
            return SecondHalf(context, player, name, chosen[0], budget);
        if (chosen.Length != CardsInATurn)
            return LiveCharacter.Without(player.ClassId, AdviceMode.Turn, $"{name} has {chosen.Length} cards chosen, not two.");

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
    private static LiveCharacter SecondHalf(Context context, LivePlayer player, string name, int cardId, TimeSpan budget)
    {
        LiveCharacter Without(string reason) => LiveCharacter.Without(player.ClassId, AdviceMode.Turn, reason);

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
        var (state, _, rest) = TurnAdvisor.StartOfTurn(
            TurnState.For(map, context.Board, actor), context.Rules, context.Players, commands, reply, context.NextReply,
            [.. context.Events.Take(context.LiveAt)], context.Live.Round, LedAt(context, player.ClassId));
        var ranked = GreedyTurn.RankHalfWithin(state, card, left, deck, rest, budget, commands);
        var turn = new RecordedTurn(context.Live.Round, player.ClassId, [StandIn(context, player, cardId)]);
        return FromTurn(new TurnAdvice(turn, [card], ranked.Options, null, ranked.Possible), player, context.Rules, SecondHalfTitle);
    }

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

    private static LiveCharacter FromTurn(TurnAdvice advice, LivePlayer player, RulesDatabase rules, string titlePrefix = "")
    {
        var classId = advice.Turn.Actor;
        if (advice.Unavailable is { } reason)
            return LiveCharacter.Without(classId, AdviceMode.Turn, reason);

        var plays = advice.Options.Take(PlaysShown)
            .Select(option => Play(option, advice.Cards, player, rules, titlePrefix + string.Join(", then ", option.Halves.Select(half => PlayText.HalfName(rules, advice.Cards, half)))))
            .ToImmutableArray();
        var notPriced = advice.Options.SelectMany(option => option.Unpriced).Distinct(StringComparer.Ordinal).ToImmutableArray();
        return new LiveCharacter(classId, AdviceMode.Turn, WithWhy(plays), null, advice.Options.Length, advice.Possible, advice.Complete, notPriced);
    }

    private static LiveCharacter FromSelection(SelectionAdvice advice, LivePlayer player, RulesDatabase rules)
    {
        if (advice.Unavailable is { } reason)
            return LiveCharacter.Without(advice.ClassId, AdviceMode.Selection, reason);

        var ranked = advice.Ranked;
        var plays = ranked.Pairs.Take(PlaysShown)
            .Select(pair => Play(pair.Best, [pair.First, pair.Second], player, rules, PlayText.PairTitle(rules, pair)) with { Timing = PlayTiming.Of(pair, rules) })
            .ToImmutableArray();
        var notPriced = ranked.Pairs.SelectMany(pair => pair.Best.Unpriced).Distinct(StringComparer.Ordinal).ToImmutableArray();
        return new LiveCharacter(advice.ClassId, AdviceMode.Selection, WithWhy(plays), null, ranked.Weighed, ranked.Possible, ranked.Complete, notPriced);
    }

    private static LivePlay Play(TurnOption option, IEnumerable<AbilityCard> cards, LivePlayer player, RulesDatabase rules, string title)
    {
        // What your summons do before your first half comes first (§3j, A8).
        var steps = option.Opening.Select(opening => PlayText.OpeningLine(rules, opening))
            .Concat(option.Halves.SelectMany(half => PlayText.CommandedLines(rules, half).Prepend(PlayText.HalfLine(rules, cards, half))));
        // A card played this round counts as discarded, which is how the stamina arithmetic reads the pile it would be lost from.
        var stamina = StaminaOfLosses(option.Halves.Count(half => half.Loses), player.HandCount, player.DiscardCount + player.RoundCount);
        var saving = option.Savings.OrderByDescending(found => found.Damage).Select(found => found with { Monster = ActorNames.OfMonster(rules, found.Monster) }).FirstOrDefault();
        return new LivePlay(title, [.. steps], option.Damage, option.Kills, option.Healing, option.Exposure, stamina, option.Score, "") { NextRound = option.NextRound, Saving = saving };
    }

    /// <summary>The turns the lost cards take away, one card after another: each leaves one card fewer to be lost after it.</summary>
    private static int StaminaOfLosses(int lost, int hand, int discard)
    {
        var turns = 0;
        for (var card = 0; card < lost; card++)
        {
            var fromDiscard = Math.Max(0, discard - card);
            var fromHand = Math.Max(0, hand - Math.Max(0, card - discard));
            turns += StaminaMath.LostCardCost(fromHand, fromDiscard);
        }
        return turns;
    }

    private static ImmutableArray<LivePlay> WithWhy(ImmutableArray<LivePlay> plays) =>
        [.. plays.Select((play, index) => play with
        {
            Why = PlayWhy.Of(index + 1, play, plays[0], index == 0 && plays.Length > 1 ? plays[1] : null),
        })];

    /// <summary>A character whose cards the line lists, not only counts.</summary>
    private static bool IsListed(LivePlayer player) => player.HandCards.Length > 0 || player.RoundCards.Length > 0;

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
