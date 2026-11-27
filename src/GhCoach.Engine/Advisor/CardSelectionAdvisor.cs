using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Recorded;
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

        // At round 1's choice a companion summon is not on the board yet; the advice is for the board with it.
        var (board, placed) = Companions.At(map, selection.Board, selection.Round, rules);
        var actor = board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == classId);
        if (actor < 0)
            return SelectionAdvice.Without(classId, $"{ActorNames.OfCharacter(rules, classId)} is not on the board");

        var players = LiveState.From(selection.Line).Players;
        var player = players.First(candidate => candidate.ClassId == classId);
        if (player.HandCards.Length < CardsInATurn)
            return SelectionAdvice.Without(classId, $"{ActorNames.OfCharacter(rules, classId)}'s hand is not listed with two cards or more in the line (hidden cards, or a journal from before they were written)");
        if (player.HandCards.Where(id => !rules.AbilityCards.ContainsKey(id)).Select(id => (int?)id).FirstOrDefault() is { } absent)
            return SelectionAdvice.Without(classId, $"card {absent} is not in the rules");

        var hand = player.HandCards.Select(id => rules.AbilityCards[id]).ToImmutableArray();
        var deck = TurnAdvisor.DeckOf(rules, players, classId);
        var before = PlayedHistory.Before(history, selection.EntriesBefore);
        var reply = monstersReply ?? TurnAdvisor.MonstersReply(rules, map, before, selection.Round);
        var next = nextRoundReply ?? (monstersReply is null ? TurnAdvisor.RoundReply(rules, map, before, selection.Round) : null);
        var commands = CommandRules.From(rules);
        var forecast = monstersReply is null ? TurnAdvisor.StartReply(rules, map, board, before, selection.Round) : reply(board);
        var solve = monstersReply is null ? TurnAdvisor.EndsSolver(rules, map, before, selection.Round) : null;
        var startAt = LeadStarts.AtChoice(new CardChoice(map, board, actor, rules, players, commands, deck, before, selection.Round, reply, next, forecast, solve));
        var ranked = CardSelection.RankByLead(startAt, hand, deck, budget ?? DefaultBudget, commands);
        return new SelectionAdvice(classId, hand, ranked, null) { Note = Companions.Note(placed, rules) };
    }
}
