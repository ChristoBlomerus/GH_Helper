using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Draws small boards for the advisor's tests: one string per row of tiles (row y is string y, column x is character x).</summary>
/// <remarks>
/// <c>.</c> floor, <c>O</c> obstacle, <c>T</c> trap, <c>H</c> hot coals, <c>D</c> difficult terrain, <c>#</c> not revealed,
/// <c>1</c> floor of a second room (a wall stands between it and the first room), <c>+</c> a closed door and <c>/</c> an open one, each
/// joining the two rooms. Rows alternate as in the game: odd rows sit half a hex to the right.
/// </remarks>
internal static class BoardSketch
{
    public static BoardMap Map(params string[] rows) => MapWithRules("FrosthavenLOS", rows);

    public static BoardMap MapWithRules(string houseRules, params string[] rows)
    {
        var hexes = ImmutableArray.CreateBuilder<BoardHex>();
        var props = ImmutableArray.CreateBuilder<BoardProp>();
        for (var y = 0; y < rows.Length; y++)
        {
            for (var x = 0; x < rows[y].Length; x++)
            {
                var (flags, room, second, prop) = rows[y][x] switch
                {
                    '.' => (BoardHex.WalkableFlag, 0, -1, null),
                    'D' => (BoardHex.WalkableFlag | BoardHex.DifficultFlag, 0, -1, null),
                    'O' => (BoardHex.BlockedFlag, 0, -1, "Obstacle"),
                    'T' => (BoardHex.WalkableFlag, 0, -1, "Trap"),
                    'H' => (BoardHex.WalkableFlag, 0, -1, "TerrainHotCoals"),
                    '1' => (BoardHex.WalkableFlag, 1, -1, null),
                    '+' => (BoardHex.WalkableFlag | BoardHex.DoorFlag, 0, 1, "Door"),
                    '/' => (BoardHex.WalkableFlag | BoardHex.DoorFlag | BoardHex.DoorOpenFlag, 0, 1, "Door"),
                    '#' => (-1, 0, -1, null),
                    var other => throw new ArgumentException($"Unknown board letter '{other}'.", nameof(rows)),
                };
                if (flags < 0)
                    continue;
                hexes.Add(new BoardHex(x, y, flags, room, second));
                if (prop is not null)
                    props.Add(new BoardProp(x, y, prop));
            }
        }
        return new BoardMap(rows.Max(row => row.Length), rows.Length, houseRules, hexes.ToImmutable(), props.ToImmutable());
    }

    public static BoardFigure Player(string classId, int x, int y = 0, params string[] conditions) =>
        new(FigureRole.Player, classId, "", x, y, 1, [.. conditions], false, []);

    public static BoardFigure Summon(string classId, int x, int y = 0) =>
        new(FigureRole.HeroSummon, classId, "", x, y, 1, [], false, []);

    public static BoardFigure Monster(string classId, int x, int y = 0, string faction = "enemy", params string[] conditions) =>
        new(FigureRole.Monster, classId, faction, x, y, 1, [.. conditions], false, [], $"{classId}-{x}-{y}");

    /// <summary>The turn of the first figure listed.</summary>
    public static TurnState State(BoardMap map, params BoardFigure[] figures) =>
        TurnState.For(map, new LiveBoard(1, "ActionSelection", [.. figures]), 0);

    public static CardEffect Effect(
        string type,
        int amount,
        int? range = null,
        int? targets = null,
        bool jump = false,
        bool fly = false,
        string[]? filter = null,
        string? rawYaml = null) =>
        new(type, type, amount, range, targets, 0, jump, fly, [.. filter ?? []], null, [], Raw(filter, rawYaml));

    /// <summary>The raw ability, with the filter written in it as a card writes it: <see cref="CardEffects.From"/> reads the typed one from there.</summary>
    private static YMapping Raw(string[]? filter, string? rawYaml)
    {
        var text = (filter is null ? "" : $"Filter: [{string.Join(", ", filter)}]\n") + rawYaml;
        return text.Length == 0 ? YMapping.Empty : YamlReader.Parse(text).Root;
    }

    /// <summary>The tiles of a list of hexes, sorted, for assertions that read like the board.</summary>
    public static (int X, int Y)[] Tiles(TurnState state, IEnumerable<int> hexes) =>
        [.. hexes.Select(state.Board.TileOf).OrderBy(t => t.Y).ThenBy(t => t.X)];
}
