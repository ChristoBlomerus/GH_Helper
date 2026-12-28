using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;

namespace GhCoach.Host.State;

/// <summary>The turns judged for the team so far in one scenario and how many more are known to be coming (docs/phase-4-play-plan.md §4p, part A).</summary>
public sealed record TeamSnapshot(ImmutableArray<TeamJudgement> Judgements, int Pending)
{
    public static TeamSnapshot Empty { get; } = new([], 0);
}

/// <summary>
/// The turns judged for the team in the scenarios the pipeline is holding, written by <see cref="TeamService"/> from its own thread and read by
/// the publisher and the session dumper from others, so every member takes the same lock. A scenario is told apart by the journal file and its
/// index in it, as the review's are; only the latest two scenarios of a file are kept.
/// </summary>
public sealed class TeamStore
{
    private const int ScenariosKept = 2;

    private readonly object _gate = new();
    private readonly Dictionary<(string File, int Scenario), Entry> _entries = [];

    /// <summary>Keeps the judgement, replacing one at the same place; a turn with nothing to judge in it (no team choice, no advice) is recorded with <paramref name="judgement"/> null.</summary>
    /// <returns>True when what the overlay would show changed.</returns>
    public bool Put(string file, int scenario, MomentKey key, TeamJudgement? judgement)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            var entry = EntryOf(file, scenario);
            var had = entry.Done.TryGetValue(key, out var before);
            entry.Done[key] = judgement;
            Prune(file, scenario);
            return !had || !Equals(before, judgement);
        }
    }

    /// <summary>Whether the turn has been judged, or tried and found not judgeable, so it is not asked for again.</summary>
    public bool IsDone(string file, int scenario, MomentKey key)
    {
        lock (_gate)
            return _entries.TryGetValue((file, scenario), out var entry) && entry.Done.ContainsKey(key);
    }

    /// <summary>Says how many turns of the scenario are known and not judged yet.</summary>
    /// <returns>True when that is not what it was.</returns>
    public bool SetPending(string file, int scenario, int pending)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        lock (_gate)
        {
            var entry = EntryOf(file, scenario);
            var changed = entry.Pending != pending;
            entry.Pending = pending;
            return changed;
        }
    }

    public TeamSnapshot Of(string? file, int scenario)
    {
        if (file is null)
            return TeamSnapshot.Empty;
        lock (_gate)
        {
            if (!_entries.TryGetValue((file, scenario), out var entry))
                return TeamSnapshot.Empty;
            return new TeamSnapshot([.. entry.Done.Values.OfType<TeamJudgement>()], entry.Pending);
        }
    }

    private Entry EntryOf(string file, int scenario)
    {
        if (!_entries.TryGetValue((file, scenario), out var entry))
            _entries[(file, scenario)] = entry = new Entry();
        return entry;
    }

    private void Prune(string file, int scenario)
    {
        foreach (var old in _entries.Keys.Where(key => key.File == file && key.Scenario <= scenario - ScenariosKept).ToList())
            _entries.Remove(old);
    }

    private sealed class Entry
    {
        public Dictionary<MomentKey, TeamJudgement?> Done { get; } = [];

        public int Pending { get; set; }
    }
}
