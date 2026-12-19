using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>The advice for one character's card selection: the pairs of the hand, best first, or why there are none.</summary>
/// <param name="Hand">The cards in hand, as the selection line lists them.</param>
/// <param name="Unavailable">Why no advice could be made (no map line yet, a hand the line does not list…); null when there is some.</param>
public sealed record SelectionAdvice(string ClassId, ImmutableArray<AbilityCard> Hand, RankedPairs Ranked, string? Unavailable)
{
    /// <summary>What the advice assumed about the board that the player should know, such as where a companion summon was put; null when nothing.</summary>
    public string? Note { get; init; }

    /// <summary>The character's items the advice weighed (docs/phase-3-completion-plan.md §3p), by name; none when the line lists none.</summary>
    public ImmutableArray<string> Items { get; init; } = [];

    public static SelectionAdvice Without(string classId, string reason) => new(classId, [], new RankedPairs([], 0, 0), reason);
}

/// <summary>
/// Advises on a card selection the journal recorded (docs/phase-3-plan.md, P3-M5): from the live line of the selection phase it takes the
/// character's hand and modifier deck, from the map line the board, and from the journal before it the monsters' decks, then ranks the pairs
/// of the hand with <see cref="CardSelection"/>. Honest mode holds: nothing here reads a card that has not been drawn, and what the other
/// characters chose is not looked at. Each pair is weighed with each of its cards leading, with the monsters that come first at that lead
/// already moved (docs/phase-3-plan.md §3i, Step 2; <see cref="LeadStarts"/>).
/// </summary>
public static class CardSelectionAdvisor
{
    private const int CardsInATurn = 2;

    /// <summary>
    /// How long a card choice is weighed for when no budget is given: the plan's 3 s, since each pair may be weighed with each of its cards
    /// leading (docs/phase-3-plan.md §3i, Step 2), which cut more pairs short at a turn's 2 s.
    /// </summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromSeconds(3);

    /// <summary>The share of the budget set aside for the pairs a short rest opens, when one is open: a fifth.</summary>
    private const int ShortRestShare = 5;

    /// <summary>The most set aside; those pairs are weighed for half of what was set aside at the least.</summary>
    private static readonly TimeSpan MostForShortRest = TimeSpan.FromMilliseconds(600);

    /// <param name="history">The journal's lines; the monsters' decks are rebuilt from those before the selection.</param>
    /// <param name="monstersReply">What the monsters are expected to do to the party on a board, by class id; the Threat forecast when left out.</param>
    /// <param name="budget">How long the pairs are weighed for; <see cref="DefaultBudget"/> when left out.</param>
    /// <param name="nextRoundReply">What the monsters are expected to do next round, as <see cref="TurnAdvisor.For"/> reads it: the forecast with next round's decks when both replies are left out, none when only <paramref name="monstersReply"/> is given.</param>
    public static SelectionAdvice For(
        RecordedSelection selection,
        string classId,
        RulesDatabase rules,
        IReadOnlyList<JournalEvent> history,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? nextRoundReply = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(history);

        if (selection.Map is not { } map)
            return SelectionAdvice.Without(classId, "there is no map line before the selection");

        var players = LiveState.From(selection.Line).Players;
        var ask = new PartyAsk(map, selection.Board, selection.Round, rules, players, PlayedHistory.Before(history, selection.EntriesBefore));
        return For(ask, classId, monstersReply, budget, nextRoundReply);
    }

    /// <summary>The same from a board and its players rather than from a journal's selection line, which is what self-play asks with (§3x).</summary>
    /// <param name="ask">The board of the card choice, the characters' cards, and the journal's lines before it.</param>
    /// <param name="workers">How many threads weigh pairs; <see cref="CardSelection.DefaultWorkers"/> when left out.</param>
    /// <param name="search">Finds the turns of a pair; <see cref="TurnSearch"/>'s when left out.</param>
    internal static SelectionAdvice For(
        PartyAsk ask,
        string classId,
        Func<LiveBoard, MonsterReply>? monstersReply = null,
        TimeSpan? budget = null,
        Func<LiveBoard, MonsterReply>? nextRoundReply = null,
        int? workers = null,
        TurnSearcher? search = null)
    {
        var (map, rules, players, before) = (ask.Map, ask.Rules, ask.Players, ask.Before);

        // At round 1's choice a companion summon is not on the board yet; the advice is for the board with it.
        var (board, placed) = Companions.At(map, ask.Board, ask.Round, rules);
        var actor = board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == classId);
        if (actor < 0)
            return SelectionAdvice.Without(classId, $"{ActorNames.OfCharacter(rules, classId)} is not on the board");

        var player = players.First(candidate => candidate.ClassId == classId);
        // With a hand too small to play, the two rests are still to be weighed.
        if (player.HandCards.Length < CardsInATurn && player.DiscardCards.Length < RestRanking.DiscardToRest)
            return SelectionAdvice.Without(classId, $"{ActorNames.OfCharacter(rules, classId)}'s hand is not listed with two cards or more in the line (hidden cards, or a journal from before they were written)");
        // A card the rules don't have leaves out the pairs it would be in, and is named in the note, rather than failing the whole choice
        // (docs/phase-4-plan.md §4d D7): a class the rules cover only in part still gets advice for the cards they do know.
        var absent = player.HandCards.Where(id => !rules.AbilityCards.ContainsKey(id)).ToList();
        var hand = player.HandCards.Where(rules.AbilityCards.ContainsKey).Select(id => rules.AbilityCards[id]).ToImmutableArray();
        if (hand.Length < CardsInATurn && player.DiscardCards.Length < RestRanking.DiscardToRest && absent.Count > 0)
            return SelectionAdvice.Without(classId, $"card {absent[0]} is not in the rules");
        var discard = player.DiscardCards.Where(rules.AbilityCards.ContainsKey).Select(id => rules.AbilityCards[id]).ToImmutableArray();
        var deck = TurnAdvisor.DeckOf(rules, players, classId);
        var reply = monstersReply ?? TurnAdvisor.MonstersReply(rules, map, before, ask.Round);
        var next = nextRoundReply ?? (monstersReply is null ? TurnAdvisor.RoundReply(rules, map, before, ask.Round) : null);
        var commands = CommandRules.From(rules);
        var forecast = monstersReply is null ? TurnAdvisor.StartReply(rules, map, board, before, ask.Round) : reply(board);
        var solve = monstersReply is null ? TurnAdvisor.EndsSolver(rules, map, before, ask.Round) : null;
        // What the traps the monsters laid do comes from their cards, which an old map line doesn't say (§3j, "Traps the cards lay").
        var stamina = ScenarioPace.For(rules, before, player, ask.Round, choosing: true);
        var startAt = LeadStarts.AtChoice(new CardChoice(PlacedTraps.Complete(map, before, rules), board, actor, rules, players, commands, deck, before, ask.Round, reply, next, forecast, solve) { Stamina = stamina });
        var clock = Stopwatch.StartNew();
        var total = budget ?? DefaultBudget;
        var reserve = !RestRanking.CanShortRest(player) || total == TimeSpan.MaxValue ? TimeSpan.Zero : Shorter(total / ShortRestShare, MostForShortRest);
        var ranked = CardSelection.RankPairs(startAt, CardSelection.PairsOf(hand), deck, total - reserve, commands, workers, search);
        var left = total == TimeSpan.MaxValue ? total : total - clock.Elapsed;
        var rests = RestRanking.Of(
            new RestQuestion(startAt, hand, discard, player, rules, deck, commands, stamina) { Search = search },
            ranked,
            left > reserve / 2 ? left : reserve / 2,
            workers);
        var note = string.Join(" ", new[] { Companions.Note(placed, rules), AbsentNote(absent) }.OfType<string>());
        return new SelectionAdvice(classId, hand, ranked with { Rests = rests }, null) { Note = note.Length == 0 ? null : note, Items = ItemBelt.Names(rules, players, classId) };
    }

    /// <summary>Names the cards of the hand the rules don't have, which no pair weighed includes; null when there are none.</summary>
    private static string? AbsentNote(IReadOnlyList<int> absent) => absent.Count switch
    {
        0 => null,
        1 => $"Card {absent[0]} is not in the rules, so no pair with it is weighed.",
        _ => $"Cards {string.Join(", ", absent)} are not in the rules, so no pair with them is weighed.",
    };

    private static TimeSpan Shorter(TimeSpan first, TimeSpan second) => first < second ? first : second;
}
