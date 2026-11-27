using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Fixes the export's indentation slips, such as <c>" Level3:"</c> after <c>"Level2:"</c> blocks. A line that dedents to
/// no open block's level moves to the nearest open level; ties go to the outer level. Deeper lines are left alone.
/// <see cref="YamlReader"/> runs this only after strict parsing fails, and re-parses the result strictly.
/// <para>
/// Files with tab indentation or block scalars (<c>|</c>, <c>&gt;</c>) are left alone. Tabs make levels ambiguous, and inside
/// a block scalar indentation is content, so moving a line could change text. The export has neither.
/// </para>
/// </summary>
internal static partial class IndentationRepair
{
    /// <returns>The repaired text, and the 1-based numbers of the lines that moved (none when nothing needed moving).</returns>
    public static (string Text, ImmutableArray<int> MovedLines) Apply(string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        if (lines.Any(IsUnsafe))
            return (text, []);

        var open = new Stack<int>();
        var moved = ImmutableArray.CreateBuilder<int>();
        for (var i = 0; i < lines.Length; i++)
        {
            var content = lines[i].TrimStart(' ');
            if (string.IsNullOrWhiteSpace(content) || content[0] == '#')
                continue;

            var indent = lines[i].Length - content.Length;
            var level = open.Count == 0 || indent > open.Peek() ? indent : Nearest(open, indent);
            while (open.Count > 0 && open.Peek() > level)
                open.Pop();
            if (open.Count == 0 || open.Peek() < level)
                open.Push(level);

            if (level != indent)
            {
                lines[i] = new string(' ', level) + content;
                moved.Add(i + 1);
            }

            // A list item opens a second level where its content starts: in "- Row: a", Row sits two columns in.
            if (content.StartsWith("- ", StringComparison.Ordinal))
                open.Push(level + content.Length - content[1..].TrimStart(' ').Length);
        }
        return (string.Join('\n', lines), moved.ToImmutable());
    }

    private static bool IsUnsafe(string line) =>
        !string.IsNullOrWhiteSpace(line) && (line.TrimStart(' ').StartsWith('\t') || BlockScalarHeader().IsMatch(line));

    /// <summary>A value of <c>|</c> or <c>&gt;</c>, with optional chomping and indentation indicators, after "key:" or "- ".</summary>
    [GeneratedRegex(@"(?:^\s*-|:)\s+[|>](?:[-+][1-9]?|[1-9][-+]?)?\s*(?:#.*)?$")]
    private static partial Regex BlockScalarHeader();

    private static int Nearest(Stack<int> open, int indent)
    {
        // A stack enumerates innermost first, so "<=" lets the outer level win a tie.
        var nearest = open.Peek();
        foreach (var level in open)
        {
            if (Math.Abs(level - indent) <= Math.Abs(nearest - indent))
                nearest = level;
        }
        return nearest;
    }
}
