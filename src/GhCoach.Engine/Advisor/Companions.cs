using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>A companion summon put on a board for the advice, and whose it is.</summary>
public sealed record PlacedCompanion(string SummonClassId, string OwnerClassId, int X, int Y);

/// <summary>
/// The summon a class always brings (<c>CompanionSummonData</c>, the Beast Tyrant's Bear) is placed after round 1's cards are chosen
/// (<c>PhaseManager.cs:114-131</c>): on an empty hex next to its owner that the player picks. At that choice it is not on the board, so
/// no card could command, heal or shield it. The advice puts it where it would help most to know about it (docs/phase-3-plan.md §3i).
/// </summary>
public static class Companions
{
    private const int FirstRound = 1;

    /// <summary>
    /// The board of a card choice, with the companion of each character that has none on it yet. Only at round 1; any other round's board is
    /// returned as it is. A companion goes on the free hex next to its owner with the fewest steps to an enemy, the first on the board of
    /// those as near, with full health. It is listed after the party and before the monsters, so every figure keeps its place.
    /// </summary>
    public static (LiveBoard Board, ImmutableArray<PlacedCompanion> Placed) At(BoardMap map, LiveBoard board, int round, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(rules);
        if (round != FirstRound)
            return (board, []);

        var grid = BoardGrid.From(map, board.Figures.Select(figure => (figure.X, figure.Y)));
        var hexes = grid.ToHexGrid();
        var current = board;
        var placed = ImmutableArray.CreateBuilder<PlacedCompanion>();
        foreach (var owner in board.Figures.Where(figure => figure.Role == FigureRole.Player))
        {
            if (!rules.Classes.TryGetValue(owner.ClassId, out var character) || character.CompanionSummonId is not { Length: > 0 } summonId
                || current.Figures.Any(figure => figure.Role == FigureRole.HeroSummon && figure.ClassId == summonId)
                || !rules.Summons.TryGetValue(summonId, out var summon) || summon.HealthAt(owner.Level) is not { } health
                || FreeHexBeside(grid, hexes, current, owner) is not { } hex)
            {
                continue;
            }

            var (x, y) = grid.TileOf(hex);
            var companion = new BoardFigure(FigureRole.HeroSummon, summonId, "", x, y, owner.Level, [], false, [], "", health) { MaxHealth = health };
            var party = current.Figures.TakeWhile(figure => figure.Role != FigureRole.Monster).Count();
            current = current with { Figures = current.Figures.Insert(party, companion) };
            placed.Add(new PlacedCompanion(summonId, owner.ClassId, x, y));
        }
        return (current, placed.ToImmutable());
    }

    /// <summary>What the player is told about the companions placed: where, and that the game lets them choose; null when none was placed.</summary>
    public static string? Note(IReadOnlyList<PlacedCompanion> placed, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(rules);
        if (placed.Count == 0)
            return null;

        var where = placed.Select((companion, index) =>
            $"the {ActorNames.OfSummon(rules, companion.SummonClassId)}{(index == 0 ? " is placed" : "")} at ({companion.X},{companion.Y})");
        var them = placed.Count == 1 ? "it" : "them";
        return $"Round {FirstRound}: {string.Join(" and ", where)} for this advice. You place {them} after choosing cards, and the starting hexes can still change.";
    }

    /// <summary>The free hex beside <paramref name="owner"/> with the fewest steps to an enemy; null when every hex beside it is taken.</summary>
    internal static int? FreeHexBeside(BoardGrid grid, HexGrid hexes, LiveBoard board, BoardFigure owner)
    {
        var from = grid.HexOf(owner.X, owner.Y);
        var taken = board.Figures.Select(figure => grid.HexOf(figure.X, figure.Y)).ToHashSet();
        var enemies = board.Figures
            .Where(figure => figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2")
            .Select(figure => hexes.ProximityDistances(grid.HexOf(figure.X, figure.Y)))
            .ToList();
        int StepsToAnEnemy(int hex) => enemies.Count == 0 ? 0 : enemies.Min(steps => steps[hex]);

        return Enumerable.Range(0, grid.Size)
            .Where(hex => hexes.IsAdjacent(from, hex) && !taken.Contains(hex) && grid.ContentAt(hex) is BoardGrid.Floor or BoardGrid.Difficult)
            .OrderBy(StepsToAnEnemy)
            .ThenBy(hex => hex)
            .Select(hex => (int?)hex)
            .FirstOrDefault();
    }
}
