using System.Text;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>
/// Draws a built situation as text, in the game's own orientation (tile rows down, odd rows shifted half a hex right), so a disagreement
/// can be read against the game: <c>A</c> the acting monster, <c>M</c> another monster, a letter for a target (the first letter of its class),
/// <c>#</c> wall, <c>o</c> obstacle, <c>T</c> trap, <c>H</c> hazard, <c>D</c> difficult terrain, <c>.</c> floor.
/// </summary>
public static class SituationPrinter
{
    public static string Print(BuiltSituation built, LiveBoard live)
    {
        ArgumentNullException.ThrowIfNull(built);
        ArgumentNullException.ThrowIfNull(live);

        var situation = built.Situation;
        var labels = live.Figures
            .Where(f => situation.Figures[built.HexOf(f.X, f.Y)] == 'C')
            .ToDictionary(f => built.HexOf(f.X, f.Y), f => f.ClassId.Length > 0 ? char.ToLowerInvariant(f.ClassId[0]) : 'c', EqualityComparer<int>.Default);

        var rows = built.Rows;
        var columns = situation.Width;
        var used = Enumerable.Range(0, columns * rows).Where(h => situation.Contents[h] != 'X' || situation.Figures[h] != ' ').ToList();
        if (used.Count == 0)
            return "(empty board)";

        var minX = used.Min(h => h % rows);
        var maxX = used.Max(h => h % rows);
        var minY = used.Min(h => h / rows);
        var maxY = used.Max(h => h / rows);

        var text = new StringBuilder();
        text.Append("      ");
        for (var x = minX; x <= maxX; x++)
            text.Append($"{x,2} ");
        text.AppendLine();
        for (var y = minY; y <= maxY; y++)
        {
            text.Append($"y{y,3}  ");
            if (y % 2 == 1)
                text.Append("  ");
            for (var x = minX; x <= maxX; x++)
            {
                var hex = built.HexOf(x, y);
                text.Append(Cell(situation, labels, hex)).Append("  ");
            }
            text.AppendLine();
        }

        // The tie-break between targets is the initiative the solver was given, so show it beside each one.
        foreach (var figure in live.Figures.Where(f => situation.Figures[built.HexOf(f.X, f.Y)] == 'C'))
            text.AppendLine($"      {figure.ClassId} ({figure.X},{figure.Y}) initiative {situation.Initiatives[built.HexOf(figure.X, figure.Y)]}");
        return text.ToString();
    }

    private static char Cell(MonsterSituation situation, Dictionary<int, char> labels, int hex)
    {
        var figure = situation.Figures[hex];
        if (figure == 'C')
            return labels.GetValueOrDefault(hex, 'c');
        if (figure != ' ')
            return figure;
        return situation.Contents[hex] switch
        {
            'X' => '#',
            'O' => 'o',
            ' ' => '.',
            var other => other,
        };
    }
}
