using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>
/// Which campaign and scenario a segment is, from the plugin's <c>scenario</c> line (plugin 0.4.0, docs/phase-4-plan.md §4c). The campaign is
/// the game's random run key, made when the party is created; it names no one. Each member is null when the line didn't say it, and a journal
/// from before 0.4.0 has no such line at all.
/// </summary>
/// <param name="Campaign">The campaign's run key: the same for every scenario of one campaign, different between campaigns.</param>
/// <param name="Mode">The game mode, such as <c>Campaign</c>.</param>
/// <param name="Difficulty">The adventure difficulty, such as <c>Normal</c>.</param>
/// <param name="ScenarioId">The scenario's ID as the game keeps it.</param>
/// <param name="Level">The scenario level.</param>
/// <param name="Online">Whether the game was online (co-op).</param>
public sealed record ScenarioKey(string? Campaign, string? Mode, string? Difficulty, string? ScenarioId, int? Level, bool? Online)
{
    /// <exception cref="ArgumentException">The entry is not a scenario line.</exception>
    public static ScenarioKey From(JournalEvent line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (line.Kind != JournalKind.Scenario)
            throw new ArgumentException("Not a scenario line.", nameof(line));
        return new ScenarioKey(
            NonEmpty(line.Str("campaign")),
            NonEmpty(line.Str("mode")),
            NonEmpty(line.Str("difficulty")),
            NonEmpty(line.Str("scenario")),
            WholeNumber(line, "level"),
            Truth(line, "online"));
    }

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static int? WholeNumber(JournalEvent line, string name) =>
        line.Data.ValueKind == JsonValueKind.Object && line.Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static bool? Truth(JournalEvent line, string name) =>
        line.Data.ValueKind == JsonValueKind.Object && line.Data.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;
}
