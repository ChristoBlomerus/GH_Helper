using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// The order figures act in, as the game sorts them (docs/phase-3-completion-plan.md §3n; <c>GameState.cs:50-171</c> and <c>1640-1712</c>):
/// lower initiative first; a character before a monster on a tie, and between characters the lower second card; a summon just before its
/// owner. Among monsters on one initiative: a class with allied members before one without (the game's group type), then by class id, which
/// puts elites before normals, then by faction, then by standee number.
/// </summary>
/// <remarks>The game can also mark a class to act just before another; no monster in the export is, so it is not read.</remarks>
public static class TurnOrder
{
    /// <param name="initiativeOf">A character's or a monster's initiative this round; null for a monster whose class has no card, which the game leaves out. Not asked of a summon.</param>
    /// <param name="secondOf">The initiative of a character's other card, which settles a tie between characters.</param>
    /// <param name="ownerOf">The class of the character a summon belongs to; null when it has none on the board, and then it is left out.</param>
    /// <returns>The places of the figures of <paramref name="board"/> that act, in the order they do.</returns>
    public static ImmutableArray<int> Of(
        LiveBoard board,
        Func<BoardFigure, int?> initiativeOf,
        Func<BoardFigure, int> secondOf,
        Func<BoardFigure, string?> ownerOf)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(initiativeOf);
        ArgumentNullException.ThrowIfNull(secondOf);
        ArgumentNullException.ThrowIfNull(ownerOf);

        var figures = board.Figures;
        var groups = figures
            .Where(figure => figure.Role == FigureRole.Monster)
            .GroupBy(figure => figure.ClassId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Aggregate(0, (mask, figure) => mask | GroupBit(figure.Faction)), StringComparer.Ordinal);

        var order = figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(entry => entry.Figure.Role != FigureRole.HeroSummon)
            .Select(entry => (entry.Figure, entry.Index, Initiative: initiativeOf(entry.Figure)))
            .Where(entry => entry.Initiative is not null)
            .OrderBy(entry => entry.Initiative)
            .ThenBy(entry => entry.Figure.Role == FigureRole.Player ? 0 : 1)
            .ThenBy(entry => entry.Figure.Role == FigureRole.Player ? secondOf(entry.Figure) : 0)
            .ThenByDescending(entry => groups.GetValueOrDefault(entry.Figure.ClassId))
            .ThenBy(entry => entry.Figure.ClassId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Figure.Faction, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.Figure.Standee ?? int.MaxValue)
            .ThenBy(entry => entry.Index)
            .Select(entry => entry.Index)
            .ToList();

        // Each summon goes in front of its owner, in the order the board lists them, which is the order they were summoned.
        for (var index = 0; index < figures.Length; index++)
        {
            if (figures[index].Role != FigureRole.HeroSummon || ownerOf(figures[index]) is not { } owner)
                continue;

            var at = order.FindIndex(other => figures[other].Role == FigureRole.Player && figures[other].ClassId == owner);
            if (at >= 0)
                order.Insert(at, index);
        }
        return [.. order];
    }

    /// <summary>What a monster's faction adds to its class's group type (<c>GameState.cs:1659-1674</c>).</summary>
    private static int GroupBit(string faction) => faction switch
    {
        "ally" => 8,
        "enemy" => 4,
        "enemy2" => 2,
        _ => 1,
    };
}
