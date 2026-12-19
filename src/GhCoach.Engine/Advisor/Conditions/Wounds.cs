using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// What a Wound does to a monster (docs/phase-3-plan.md §3h, Step 3): 1 damage at the start of each of its turns until a heal takes it off.
/// A monster left on 1 health that is yet to act dies before it acts, and one the ticks bring down to nothing before its turn next round is
/// gone by then. Which those are is judged by the health on the board asked about. A monster the plays took off the board as likelier dead
/// is not on it, so it keeps its chance of being there: what health it has when it lives is not known.
/// </summary>
internal static class Wounds
{
    /// <summary>The turns a monster has still to start this round and next, which is how often a Wound on it ticks before it acts next round.</summary>
    public static int TicksToCome(bool acted) => acted ? 1 : 2;

    /// <summary>
    /// The ticks a Wound put on a monster now is priced for (§3i, item 15): this round's, when it is yet to act, and one a round for
    /// <see cref="Horizon.Cap"/> rounds from the next one. The caller never counts more than the monster's health.
    /// </summary>
    public static int TicksPriced(bool acted) => (acted ? 0 : 1) + Horizon.Cap;

    /// <summary>The monsters that die at the start of their turn this round, before they act, by <see cref="MonsterReply.KeyOf"/>.</summary>
    /// <param name="applied">The conditions on monsters besides what the board shows.</param>
    /// <param name="acted">The monsters that have had their turn this round.</param>
    public static ImmutableHashSet<string> DieBeforeActing(LiveBoard board, ImmutableDictionary<string, ImmutableArray<string>> applied, ImmutableHashSet<string> acted) =>
        Dying(board, applied, (monster, health) => health == 1 && !acted.Contains(monster));

    /// <summary>The monsters gone before their turn next round, by <see cref="MonsterReply.KeyOf"/>.</summary>
    /// <inheritdoc cref="DieBeforeActing"/>
    public static ImmutableHashSet<string> DieBeforeNextRound(LiveBoard board, ImmutableDictionary<string, ImmutableArray<string>> applied, ImmutableHashSet<string> acted) =>
        Dying(board, applied, (monster, health) => health <= TicksToCome(acted.Contains(monster)));

    /// <summary>What tells one set of the dying from another; empty when there are none.</summary>
    public static string KeyOf(ImmutableHashSet<string> dying) =>
        dying.IsEmpty ? "" : "!" + string.Join(';', dying.Order(StringComparer.Ordinal));

    private static ImmutableHashSet<string> Dying(LiveBoard board, ImmutableDictionary<string, ImmutableArray<string>> applied, Func<string, int, bool> dies)
    {
        // This is asked thousands of times a question, mostly with nothing wounded, so a monster is named only when one may be.
        var woundsApplied = !applied.IsEmpty && applied.Values.Any(held => held.Contains(CardConditions.Wound));
        var dying = ImmutableHashSet<string>.Empty;
        foreach (var figure in board.Figures)
        {
            // Health 0 is a line that does not give it.
            if (figure.Role != FigureRole.Monster || figure.Health <= 0 || SituationBuilder.IsTarget(figure))
                continue;
            var onBoard = figure.Has(CardConditions.Wound);
            if (!onBoard && !woundsApplied)
                continue;
            var monster = MonsterReply.KeyOf(figure);
            var wounded = onBoard || (applied.TryGetValue(monster, out var held) && held.Contains(CardConditions.Wound));
            if (wounded && dies(monster, figure.Health))
                dying = dying.Add(monster);
        }
        return dying;
    }
}
