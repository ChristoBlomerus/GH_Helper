using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>What the records hold for the scenario being read, and the attempt it is.</summary>
/// <param name="AttemptId">The scenario's attempt: its journal file and index in it.</param>
/// <param name="History">The records of the campaign the scenario belongs to: its own, or "No campaign" for a journal that names none.</param>
public sealed record RecordsInput(string AttemptId, RecordsFile History);

/// <summary>
/// The records' rules (docs/phase-4-review-plan.md §4l): a scenario's figures as an attempt, which attempts count, and how each character's figure
/// compares with its bests. Pure: the store only keeps what this decides, so the live tile and the saved file agree by construction.
/// </summary>
public static class RecordsBook
{
    /// <summary>What a scenario is called when the journal's scenario line did not name it; such scenarios are not compared with each other.</summary>
    internal const string UnknownScenario = "unknown";

    /// <summary>The campaign of a journal that names none (from before plugin 0.4.0): kept apart, never mixed with a named campaign's records.</summary>
    internal const string NoCampaign = "No campaign";

    private const string Resign = "resign";

    public static string AttemptIdOf(string journalFile, int segmentIndex) => $"{Path.GetFileName(journalFile)}#{segmentIndex}";

    /// <summary>The key the scenario's records are filed under.</summary>
    public static string CampaignOf(ScenarioSegment segment) => segment.Scenario?.Campaign ?? NoCampaign;

    internal static string ScenarioIdOf(ScenarioSegment segment) => segment.Scenario?.ScenarioId ?? UnknownScenario;

    /// <summary>
    /// The scenario as the records would hold it. A scenario the game was closed in and played on in a later launch (the journal starts in the middle
    /// of it) carries on the unfinished attempt of the earlier launch, and adds its figures to this one.
    /// </summary>
    /// <param name="stats">Each character's figures from this launch's lines only.</param>
    internal static RecordAttempt AttemptOf(
        RecordsFile history,
        string attemptId,
        ScenarioSegment segment,
        IReadOnlyDictionary<string, ImmutableDictionary<string, int>> stats,
        long now)
    {
        var scenarioId = ScenarioIdOf(segment);
        var existing = history.Attempts.FirstOrDefault(attempt => attempt.Id == attemptId);
        // A scenario the journal did not name cannot be told from another, so it is never taken for the one a launch left unfinished.
        var carriesOn = segment.ResumedAtRound is not null && scenarioId != UnknownScenario;
        var continues = existing is not null
            ? existing.Continues
            : !carriesOn ? null : history.Attempts.LastOrDefault(attempt => attempt.Result is null && attempt.ScenarioId == scenarioId && attempt.Id != attemptId)?.Id;
        var earlier = continues is null ? null : history.Attempts.FirstOrDefault(attempt => attempt.Id == continues);

        var figures = stats.ToDictionary(pair => pair.Key, pair => (IReadOnlyDictionary<string, int>)pair.Value, StringComparer.Ordinal);
        var result = segment.Result is RecordAttempt.Win or RecordAttempt.Lose ? segment.Result : null;
        return new RecordAttempt(attemptId, scenarioId, result, existing?.When ?? now, earlier is null ? figures : Add(earlier.Characters, figures), earlier is null ? null : continues);
    }

    /// <summary>Keeps the scenario in the campaign's records, or drops it when the players resigned: a scenario they quit counts for nothing.</summary>
    internal static void Keep(RecordsStore store, string attemptId, ScenarioSegment segment, IReadOnlyDictionary<string, ImmutableDictionary<string, int>> stats, long now)
    {
        var campaign = CampaignOf(segment);
        var attempt = AttemptOf(store.Load(campaign), attemptId, segment, stats, now);
        if (segment.Result == Resign)
            store.Remove(campaign, attempt.Continues is null ? [attemptId] : [attemptId, attempt.Continues]);
        else
            store.Save(campaign, attempt);
    }

    /// <param name="characters">The party's characters and their names, in the order the tile lists them.</param>
    /// <param name="stats">Evaluated only when records are on and the campaign is known.</param>
    internal static RecordsTile TileOf(
        ScenarioSegment segment,
        RecordsInput? input,
        IReadOnlyList<(string ClassId, string Name)> characters,
        Func<IReadOnlyDictionary<string, ImmutableDictionary<string, int>>> stats)
    {
        if (input is null)
            return RecordsTile.None("off");

        var history = input.History;
        var attempt = AttemptOf(history, input.AttemptId, segment, stats(), now: 0);
        var finished = history.Attempts.Where(other => other.IsFinished && other.Id != input.AttemptId).ToList();
        // A scenario the players resigned from keeps nothing, so none of its figures is a record: the stars go.
        var resigned = segment.Result == Resign;
        var rows = characters.Select(character => new RecordCharacter(
            character.ClassId,
            character.Name,
            [.. RecordStat.All.Select(stat => FigureOf(stat, character.ClassId, attempt, finished, resigned))]));
        return new RecordsTile("ok", segment.Scenario?.Campaign is not null, finished.Count, [.. rows]);
    }

    private static RecordFigure FigureOf(string stat, string classId, RecordAttempt now, IReadOnlyList<RecordAttempt> finished, bool resigned)
    {
        var current = ValueOf(now, classId, stat) ?? 0;
        RecordAttempt? bestAttempt = null;
        int? best = null;
        int? bestHere = null;
        foreach (var other in finished)
        {
            if (ValueOf(other, classId, stat) is not { } value)
                continue;
            if (best is null || value > best)
            {
                best = value;
                bestAttempt = other;
            }
            if (now.ScenarioId != UnknownScenario && other.ScenarioId == now.ScenarioId && (bestHere is null || value > bestHere))
                bestHere = value;
        }
        return new RecordFigure(stat, current, best, bestAttempt?.ScenarioId, bestHere, !resigned && best is > 0 && current > best);
    }

    private static int? ValueOf(RecordAttempt attempt, string classId, string stat) =>
        attempt.Characters.TryGetValue(classId, out var figures) && figures.TryGetValue(stat, out var value) ? value : null;

    /// <summary>Two parts of one scenario's figures put together: totals add up and the maxima stay the larger.</summary>
    private static Dictionary<string, IReadOnlyDictionary<string, int>> Add(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> earlier,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>> later)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, int>>(StringComparer.Ordinal);
        foreach (var classId in earlier.Keys.Union(later.Keys, StringComparer.Ordinal))
        {
            var first = earlier.GetValueOrDefault(classId);
            var second = later.GetValueOrDefault(classId);
            result[classId] = RecordStat.All.ToDictionary(
                stat => stat,
                stat => RecordStat.Combine(stat, first?.GetValueOrDefault(stat) ?? 0, second?.GetValueOrDefault(stat) ?? 0),
                StringComparer.Ordinal);
        }
        return result;
    }
}
