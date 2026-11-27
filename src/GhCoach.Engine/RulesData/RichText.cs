using System.Text.RegularExpressions;

namespace GhCoach.Engine.RulesData;

/// <summary>Turns the game's TextMeshPro rich text into plain text.</summary>
public static partial class RichText
{
    public static string Strip(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Spaces().Replace(Tags().Replace(text, string.Empty), " ").Trim();
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex("[ \t]{2,}")]
    private static partial Regex Spaces();
}
