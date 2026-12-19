using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// How long a Wound or Poison is priced for (docs/phase-3-plan.md §3i, item 15 and decision 11): both last until a heal or a long rest
/// takes them off, so they are priced until then, with a cap. The rounds counted are the next one and those after it; what a Wound does at
/// the turns still to come this round is counted where this round is.
/// </summary>
internal static class Horizon
{
    /// <summary>
    /// <c>K</c>, the most rounds from the next one a condition is priced for. The design asked for the median rounds a party Wound lasted in
    /// the saved journals, which is 0 (6 that ended lasted 0, 0, 0, 0, 1 and 3, most cured in the round they came by the party's own heal),
    /// and would price a Wound for less than the next round that was priced before. This is the median of the two that outlasted their round.
    /// </summary>
    internal const int Cap = 2;

    private const int CardsInATurn = 2;

    /// <summary>Each character's rounds, by class id, from the cards the live line says it holds.</summary>
    /// <param name="choosing">The cards are being chosen, so the two to be played this round are not yet out of the count.</param>
    public static ImmutableDictionary<string, int> OfCharacters(IEnumerable<LivePlayer> players, bool choosing)
    {
        ArgumentNullException.ThrowIfNull(players);
        return players
            .GroupBy(player => player.ClassId, StringComparer.Ordinal)
            .ToImmutableDictionary(group => group.Key, group => Of(group.First(), choosing), StringComparer.Ordinal);
    }

    /// <summary>
    /// The rounds from the next one a character keeps a condition: until its next long rest, which comes once the cards it holds are played
    /// in pairs, at least 1 (it ticks at the turn it rests in, before the rest cures it) and at most <paramref name="cap"/>. None when it
    /// rests this round.
    /// </summary>
    public static int Of(LivePlayer player, bool choosing, int cap = Cap)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.LongResting)
            return 0;

        var left = Math.Max(0, player.HandCount) + (choosing ? Math.Max(0, player.RoundCount) - CardsInATurn : 0);
        return Math.Clamp(left / CardsInATurn, 1, cap);
    }
}
