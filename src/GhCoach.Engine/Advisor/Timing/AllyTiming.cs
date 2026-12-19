using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Timing;

/// <summary>
/// The initiatives a character may lead with while the cards are chosen (docs/phase-3-party-plan.md §3w): those of the cards it chooses from
/// when the line lists them, and, for an ally whose cards are hidden, those of its class's cards up to its level, each as likely as another.
/// </summary>
internal static class AllyTiming
{
    /// <param name="board">Says each character's level; an ally with none counts as level 1.</param>
    public static ImmutableArray<int> Of(RulesDatabase rules, IReadOnlyList<LivePlayer> players, LiveBoard board, string classId)
    {
        var mine = players.Where(player => player.ClassId == classId).ToList();
        var level = KnownDeck.LevelOf(board, classId);
        // The hand, with any already chosen put back, so that the choice itself is not read; with the cards hidden, those the class may hold
        // that no face-up pile has shown (§4d D3).
        var held = mine.Any(player => !player.CardsHidden)
            ? mine.Where(player => !player.CardsHidden).SelectMany(player => KnownDeck.Held(rules.AbilityCards, player, level))
            : mine.Count == 0
                ? KnownDeck.Candidates(rules.AbilityCards, new LivePlayer(classId, 0, 0, false, 0, 0, 0, 0, null, 0), level)
                : KnownDeck.Held(rules.AbilityCards, mine[0], level);
        return [.. held.Select(card => card.Initiative)];
    }
}
