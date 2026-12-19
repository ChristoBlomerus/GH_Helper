using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// When what is on a monster takes effect (docs/phase-3-plan.md §3h). A monster whose deck has not drawn this round is yet to act; one
/// whose deck has drawn has had its turn. The game takes Stun, Disarm, Immobilize, Muddle, Strengthen and Invisible off a figure at the
/// end of its turn.
/// </summary>
internal static class MonsterTiming
{
    /// <summary>The conditions a monster loses at the end of its turn.</summary>
    internal static readonly ImmutableHashSet<string> OffAfterItsTurn =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Stun", "Disarm", "Immobilize", "Muddle", "Strengthen", "Invisible");

    /// <summary>The monsters on the board that have had their turn this round, by <see cref="MonsterReply.KeyOf"/>.</summary>
    /// <param name="decks">The monsters' decks as the round now under way has them. A class they don't know is taken as yet to act.</param>
    public static ImmutableHashSet<string> Acted(LiveBoard board, MonsterDeckTracker decks)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(decks);
        return board.Figures
            .Where(figure => figure.Role == FigureRole.Monster && decks.StateOf(figure.ClassId)?.DrawnThisRound is not null)
            .Select(MonsterReply.KeyOf)
            .ToImmutableHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The board as next round finds the monsters' conditions: a monster yet to act this round loses, at the end of that turn, the ones
    /// that go then. One that has had its turn keeps them, since they were put on it too late to go with that turn.
    /// </summary>
    public static LiveBoard NextRound(LiveBoard board, ImmutableHashSet<string> acted)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(acted);
        return board with
        {
            Figures =
            [
                .. board.Figures.Select(figure => figure.Role != FigureRole.Monster || acted.Contains(MonsterReply.KeyOf(figure)) || !figure.Conditions.Any(OffAfterItsTurn.Contains)
                    ? figure
                    : figure with { Conditions = [.. figure.Conditions.Where(condition => !OffAfterItsTurn.Contains(condition))] }),
            ],
        };
    }
}
