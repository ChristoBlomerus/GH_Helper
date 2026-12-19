using System.Text.Json.Serialization;

namespace GhCoach.Host.State;

/// <summary>
/// One play of a scenario by a campaign's party, as the records keep it (docs/phase-4-review-plan.md §4l): each character's figures, by class.
/// Only class IDs, a scenario ID and the campaign's random run key are kept; no name of a player or a party ever reaches the file.
/// </summary>
/// <param name="Id">The journal file and the scenario's index in it, so reading the same journal again updates the same attempt.</param>
/// <param name="ScenarioId">The game's scenario ID; scenarios are told apart by it, not by their names.</param>
/// <param name="Result"><c>win</c> or <c>lose</c> once it is over (only those count towards a best); <c>resumed</c> when a later launch carried it on; null while it was still going when the host last saw it.</param>
/// <param name="When">When it was first saved, in Unix seconds.</param>
/// <param name="Characters">Class ID, then stat name (<c>RecordStat</c>), then the figure.</param>
/// <param name="Continues">The attempt of an earlier launch this one carries on: the game was closed in the middle of the scenario and played to its end. Its figures are already added into this one.</param>
public sealed record RecordAttempt(
    string Id,
    string ScenarioId,
    string? Result,
    long When,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> Characters,
    string? Continues = null)
{
    public const string Win = "win";
    public const string Lose = "lose";
    public const string Resumed = "resumed";

    /// <summary>It ended with the characters winning or losing, so its figures count.</summary>
    public bool IsFinished => Result is Win or Lose;
}

/// <summary>One campaign's records: every attempt at one of its scenarios, in the order they were first saved.</summary>
public sealed record RecordsFile(int V, string Campaign, IReadOnlyList<RecordAttempt> Attempts)
{
    public const int Version = 1;

    public static RecordsFile Empty(string campaign) => new(Version, campaign, []);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RecordsFile))]
internal sealed partial class RecordsJson : JsonSerializerContext;
