using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Progress;

/// <summary>How one character has done at getting to a reach objective's goal.</summary>
/// <param name="ToGo">Steps from where it stands now to the nearest revealed goal hex; 0 when it is on one.</param>
/// <param name="Gained">Steps it has gained toward the goal, summed over the live lines it was on the board for: the distance at one line minus the distance at the next (negative when it went away from it).</param>
/// <param name="ReachedRound">The round of the first live line that has it on a goal hex; null when it never was.</param>
public sealed record ReachFigure(int ToGo, int Gained, int? ReachedRound);

/// <summary>
/// The Goal tile's figures for a reach objective (docs/phase-4-review-plan.md §4j): from the live lines of the round starts and the latest one, how far
/// each character is from the goal and how much of that it has covered. A gain is the whole of what moved the character: its own moves, a card of
/// another's that moved it, and a push or pull all count, because the live lines see where a character stood, not why. Splitting them needs the
/// moves' hexes that plugin 0.4.0 writes.
/// </summary>
public static class ReachProgress
{
    private static readonly ImmutableHashSet<string> ReachTypes = ["ActorReachPosition", "AnyActorReachPosition"];

    /// <summary>One live line, the round it belongs to, and the map line in force at it.</summary>
    public readonly record struct Sample(int Round, JournalEvent Live, JournalEvent? Map);

    /// <returns>Each character's figures; null when no live line has a goal hex revealed (the scenario has no reach objective, or its goals are not in view yet).</returns>
    public static ImmutableDictionary<string, ReachFigure>? Of(ScenarioSegment segment)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var samples = segment.RoundStarts.Select(start => new Sample(start.Round, start.Live, start.Map)).ToList();
        if (segment.Live is { } latest)
            samples.Add(new Sample(latest.Round, latest, segment.Map));
        return Of(samples);
    }

    public static ImmutableDictionary<string, ReachFigure>? Of(IReadOnlyList<Sample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var gained = new Dictionary<string, int>(StringComparer.Ordinal);
        var reached = new Dictionary<string, int>(StringComparer.Ordinal);
        ImmutableDictionary<string, int>? previous = null;
        ImmutableDictionary<string, int>? latest = null;

        foreach (var sample in samples)
        {
            var distances = DistancesAt(sample);
            if (distances is null)
            {
                // A line without a goal in view cannot say how far anyone moved since the one before.
                previous = null;
                continue;
            }
            foreach (var (classId, steps) in distances)
            {
                if (previous is not null && previous.TryGetValue(classId, out var before))
                    gained[classId] = gained.GetValueOrDefault(classId) + before - steps;
                if (steps == 0)
                    reached.TryAdd(classId, sample.Round);
            }
            previous = distances;
            latest = distances;
        }

        return latest?.ToImmutableDictionary(
            pair => pair.Key,
            pair => new ReachFigure(pair.Value, gained.GetValueOrDefault(pair.Key), reached.TryGetValue(pair.Key, out var round) ? round : null),
            StringComparer.Ordinal);
    }

    private static ImmutableDictionary<string, int>? DistancesAt(Sample sample)
    {
        if (sample.Map is not { } map)
            return null;
        var reach = LiveObjectives.From(sample.Live)?.FirstOrDefault(objective => objective.IsWin && ReachTypes.Contains(objective.Type) && !objective.Positions.IsEmpty);
        return reach is null ? null : ReachDistances.Of(BoardMap.From(map), LiveBoard.From(sample.Live), reach);
    }
}
