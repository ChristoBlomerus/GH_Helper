using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;

namespace GhCoach.Host.State;

/// <summary>The lines of the scenario being read, and which scenario that is (a journal file and the scenario's index in it).</summary>
public sealed record ReviewInput(string File, int Scenario, IReadOnlyList<JournalEvent> Lines);

/// <summary>The moments judged so far in one scenario and how many more are known to be coming (docs/phase-4-plan.md §4f).</summary>
public sealed record ReviewSnapshot(ImmutableArray<ReviewMoment> Moments, int Pending)
{
    public static ReviewSnapshot Empty { get; } = new([], 0);
}

/// <summary>
/// The review of the scenarios the pipeline is holding, written by <see cref="ReviewService"/> from its own thread and read by the publisher
/// and the session dumper from others, so every member takes the same lock. A scenario is told apart by the journal file and its index in it.
/// Only the latest two scenarios of a file are kept: the one being played and the one that just closed, whose file is written after it.
/// </summary>
public sealed class ReviewStore
{
    private const int ScenariosKept = 2;

    private readonly object _gate = new();
    private readonly Dictionary<(string File, int Scenario), Entry> _entries = [];

    /// <summary>Keeps the moment, replacing one at the same place; a moment that could not be judged is recorded with <paramref name="moment"/> null.</summary>
    /// <returns>True when what the overlay would show changed.</returns>
    public bool Put(string file, int scenario, MomentKey key, ReviewMoment? moment)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        ArgumentNullException.ThrowIfNull(key);
        lock (_gate)
        {
            var entry = EntryOf(file, scenario);
            var had = entry.Done.TryGetValue(key, out var before);
            entry.Done[key] = moment;
            Prune(file, scenario);
            return !had || !Equals(before, moment);
        }
    }

    /// <summary>Whether the moment has been judged, or tried and found not judgeable, so it is not asked for again.</summary>
    public bool IsDone(string file, int scenario, MomentKey key)
    {
        lock (_gate)
            return _entries.TryGetValue((file, scenario), out var entry) && entry.Done.ContainsKey(key);
    }

    /// <summary>Says how many moments of the scenario are known and not judged yet.</summary>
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

    public ReviewSnapshot Of(string? file, int scenario)
    {
        if (file is null)
            return ReviewSnapshot.Empty;
        lock (_gate)
        {
            if (!_entries.TryGetValue((file, scenario), out var entry))
                return ReviewSnapshot.Empty;
            return new ReviewSnapshot([.. entry.Done.Values.OfType<ReviewMoment>()], entry.Pending);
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
        public Dictionary<MomentKey, ReviewMoment?> Done { get; } = [];

        public int Pending { get; set; }
    }
}
