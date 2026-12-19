using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>What a summon a turn places is worth after it (docs/phase-3-completion-plan.md §3q), for the turn's text.</summary>
public sealed record SummonNote(string SummonClassId, double Worth);

/// <summary>The summons of a card on the board the question started on, what the monsters do with and without them, and what each is worth.</summary>
/// <param name="Start">The state the question started from, without the summons.</param>
/// <param name="Before">What the monsters are expected to do there.</param>
/// <param name="Placed">The same with the summons on it.</param>
/// <param name="Coming">What the monsters are expected to do with them on it.</param>
internal sealed record SummonPlacement(TurnState Start, Coming Before, TurnState Placed, Coming Coming, ImmutableArray<SummonNote> Notes);

/// <summary>The placements worked out for one question, each once: the threads that weigh a card choice share them.</summary>
internal sealed class SummonPlacements
{
    private readonly ConcurrentDictionary<string, Lazy<SummonPlacement>> _made = new(StringComparer.Ordinal);

    public SummonPlacement Of(string key, Func<SummonPlacement> make) =>
        _made.GetOrAdd(key, _ => new Lazy<SummonPlacement>(make, LazyThreadSafetyMode.ExecutionAndPublication)).Value;
}

/// <summary>
/// A new summon does nothing the round it is placed; the monsters may go for it, which their reply on the board with it says. After that it
/// takes its turn each round it lives: it is worth its turn as its AI plays it, once for each round it is expected to live, which is its
/// health over what the monsters have for it a round, and no more than <see cref="Horizon.Cap"/> or the rounds the scenario still needs. All
/// of this is judged on the board the turn started on, with the summons beside the one who summons them there, so that the same summons are
/// worked out once for a question, wherever in the turn they are placed.
/// </summary>
internal static class SummonWorth
{
    private static readonly MonsterReply NoReply = MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>The placement of <paramref name="summoned"/> for the question of <paramref name="state"/>.</summary>
    /// <param name="comingOn">What the monsters are expected to do on a state's board; asked twice for each set of summons.</param>
    public static SummonPlacement Of(TurnState state, IReadOnlyCollection<BoardFigure> summoned, Func<TurnState, Coming> comingOn)
    {
        var key = $"{state.Actor.ClassId}|{string.Join(',', summoned.Select(summon => summon.ClassId).Order(StringComparer.Ordinal))}";
        SummonPlacement Make()
        {
            var start = state.AsAtStart();
            var there = Beside(start, summoned);
            var placed = start.WithSummoned(there);
            var coming = comingOn(placed);
            return new SummonPlacement(start, comingOn(start), placed, coming, Notes(placed, there, coming));
        }
        return state.Placements is { } placements ? placements.Of(key, Make) : Make();
    }

    /// <summary>The summons on the hexes a summon takes from where the turn started (<see cref="LegalPlays.SummonHexes"/>).</summary>
    private static ImmutableArray<BoardFigure> Beside(TurnState start, IReadOnlyCollection<BoardFigure> summoned)
    {
        var there = ImmutableArray.CreateBuilder<BoardFigure>(summoned.Count);
        var board = start;
        foreach (var ofClass in summoned.GroupBy(summon => summon.ClassId, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var ranged = start.Summoning is { } rules && rules.Summons.TryGetValue(ofClass.Key, out var stats) && stats.Range > 1;
            var hexes = LegalPlays.SummonHexes(board, board.HexOf(board.ActorIndex), range: null, ofClass.Count(), ranged);
            var placed = ofClass.Zip(hexes, (summon, hex) =>
            {
                var (x, y) = start.Board.TileOf(hex);
                return summon with { X = x, Y = y, Guid = $"summoned:{ofClass.Key}@{x},{y}" };
            }).ToImmutableArray();
            there.AddRange(placed);
            board = board.WithSummoned(placed);
        }
        return there.ToImmutable();
    }

    /// <summary>What each summon of <paramref name="summoned"/> is worth, on the board they are on.</summary>
    /// <param name="placed">The board with the summons on it.</param>
    /// <param name="coming">What the monsters are expected to do on it.</param>
    public static ImmutableArray<SummonNote> Notes(TurnState placed, IReadOnlyCollection<BoardFigure> summoned, Coming coming)
    {
        var notes = ImmutableArray.CreateBuilder<SummonNote>(summoned.Count);
        foreach (var summon in summoned)
        {
            var index = IndexOf(placed.Live, summon.Guid);
            if (index < 0)
                continue;
            var rounds = Rounds(placed, placed.Live.Figures[index], coming);
            notes.Add(new SummonNote(summon.ClassId, rounds > 0 ? Turn(placed, index) * rounds : 0));
        }
        return notes.ToImmutable();
    }

    /// <summary>The rounds the summon is expected to take a turn in, at most <see cref="Horizon.Cap"/> and the rounds still needed.</summary>
    private static double Rounds(TurnState placed, BoardFigure summon, Coming coming)
    {
        var cap = Math.Min(Horizon.Cap, placed.Stamina.RoundsNeeded);
        if (cap <= 0)
            return 0;

        // The forecast tells summons apart by class alone, so each of two of one class has half of what comes to it.
        var alike = placed.Live.Figures.Count(figure => figure.Role == FigureRole.HeroSummon && figure.ClassId == summon.ClassId);
        var each = coming.Damage.GetValueOrDefault(summon.ClassId) / Math.Max(1, alike);
        return each > 0 ? Math.Min(cap, summon.Health / each) : cap;
    }

    /// <summary>What one turn of the summon at <paramref name="index"/> comes to: what it deals and heals, less what retaliate takes of it.</summary>
    private static double Turn(TurnState placed, int index)
    {
        if (placed.Summoning is not { } rules)
            return 0;

        var deck = rules.Owners.TryGetValue(placed.Live.Figures[index].ClassId, out var owner) ? placed.DeckOf(owner) : [];
        // Its own safety is not asked of the monsters, as for any summon's turn.
        var after = OpeningSummons.TurnOf(placed.WithLive(placed.Live, index), rules, deck, new GreedyTurn.ExposureCache(_ => NoReply));
        if (after.Openings.Length <= placed.Openings.Length)
            return 0;

        var turn = after.Openings[^1].Value;
        return turn.Damage + turn.Healing - turn.RetaliateTaken;
    }

    private static int IndexOf(LiveBoard board, string guid)
    {
        for (var index = 0; index < board.Figures.Length; index++)
        {
            if (board.Figures[index].Guid == guid)
                return index;
        }
        return -1;
    }
}
