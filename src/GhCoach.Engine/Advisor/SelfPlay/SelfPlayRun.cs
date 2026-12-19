using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>A player self-play can put to a room (docs/phase-3-party-plan.md §3x, decision 4).</summary>
public enum SelfPlayKind
{
    /// <summary>The advisor at self-play's cut budgets.</summary>
    Advisor,

    /// <summary>The fixed naive player the advisor has to beat.</summary>
    Greedy,

    /// <summary>Today's card choice with the greedy turn, printed for comparison and not gated.</summary>
    GreedySearch,

    /// <summary>The advisor at the budgets the advice has in play, to see what the cut budgets change.</summary>
    AdvisorInFull,
}

/// <summary>One episode that was played.</summary>
/// <param name="Result">How it came out; null when it broke.</param>
/// <param name="Error">What broke it; null when nothing did.</param>
public sealed record EpisodeRecord(string Room, SelfPlayKind Player, int Seed, EpisodeResult? Result, string? Error);

/// <summary>Plays every room start with every seed by each player, several episodes at once.</summary>
public static class SelfPlayRun
{
    /// <param name="seeds">Each room is played with seeds 1 to this.</param>
    /// <param name="parallel">Episodes at once. A player's searches are cut by the clock, so it should be no more than the machine's cores.</param>
    /// <param name="played">Told of each episode as it ends, from the thread that played it.</param>
    public static ImmutableArray<EpisodeRecord> Run(
        ImmutableArray<RoomStart> rooms,
        RulesDatabase rules,
        ImmutableArray<SelfPlayKind> players,
        int seeds,
        int parallel,
        Action<EpisodeRecord>? played = null,
        CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(seeds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parallel);

        // Seed by seed, and each room's players one after another, so that whatever else the machine is doing falls on all alike.
        var jobs = (
            from seed in Enumerable.Range(1, seeds)
            from room in rooms
            from player in players
            select (Room: room, Player: player, Seed: seed)).ToList();

        var records = new ConcurrentDictionary<int, EpisodeRecord>();
        var options = new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = cancel };
        Parallel.ForEach(Partitioner.Create(Enumerable.Range(0, jobs.Count), EnumerablePartitionerOptions.NoBuffering), options, index =>
        {
            var (room, player, seed) = jobs[index];
            var record = One(room, rules, player, seed, cancel);
            records[index] = record;
            played?.Invoke(record);
        });
        return [.. Enumerable.Range(0, jobs.Count).Select(index => records[index])];
    }

    private static EpisodeRecord One(RoomStart room, RulesDatabase rules, SelfPlayKind kind, int seed, CancellationToken cancel)
    {
        try
        {
            var result = new Episode(room, rules, seed).Play(PlayerOf(kind), cancel);
            return new EpisodeRecord(room.Name, kind, seed, result, null);
        }
        // A run takes an hour: one episode that breaks is reported and left out, and the rest are played.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new EpisodeRecord(room.Name, kind, seed, null, $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
        }
    }

    private static ISelfPlayer PlayerOf(SelfPlayKind kind) => kind switch
    {
        SelfPlayKind.Advisor => new AdvisorPlayer(AdvisorBudgets.SelfPlay),
        SelfPlayKind.AdvisorInFull => new AdvisorPlayer(AdvisorBudgets.Advice),
        SelfPlayKind.GreedySearch => new AdvisorPlayer(AdvisorBudgets.SelfPlay, greedySearch: true),
        _ => new NaivePlayer(),
    };
}
