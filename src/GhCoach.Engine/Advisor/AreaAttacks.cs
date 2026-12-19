using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// Whom an area attack can hit, for each way its pattern can be placed (docs/phase-3-plan.md, P3-M4). The pattern is the game's
/// <c>AreaEffect</c> text. A pattern with a <c>G</c> hex is drawn around the attacker, on that hex, and may be turned; one without it is
/// placed anywhere with one of its hexes on a hex the attacker could aim at by range and line of sight (an empty one will do: a real half had
/// its victims at 3 and 4 from a range of 2), and may be turned. Turned means the
/// six rotations: a mirror image is not offered, so no placement is listed that the game would not allow.
/// </summary>
internal static class AreaAttacks
{
    private const int Rotations = 6;

    // The hexes a pattern can cover rest on the board's shape, where it is placed from, how far and the sight rule, not on who stands where,
    // so they are worked out once for each: a search places it from every hex a move can end on, again and again. The pairs of a hand are
    // weighed on several threads that share a board's. An entry goes with its board.
    private static readonly ConditionalWeakTable<HexGrid, ConcurrentDictionary<(string Pattern, int From, int? Range, bool VertexSight), int[][]>> Covers = [];

    /// <summary>What one placement of a pattern covers: the enemies in it, and the attacker's allies when they were asked for.</summary>
    internal sealed record Caught(ImmutableArray<int> Foes, ImmutableArray<int> Friends);

    /// <summary>
    /// What each distinct way to place the pattern catches, for the ways that catch an enemy; null when the pattern text is not a list of
    /// hexes. The invisible are left out, as they are when picking a target, and friends are never hit by the attack itself.
    /// </summary>
    /// <param name="catchesFriends">Tell placements apart by the attacker's allies in them too, for an ability that does something to everyone in its area.</param>
    public static IReadOnlyList<Caught>? Placements(TurnState state, CardEffect effect, string pattern, bool catchesFriends)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(effect);
        if (!AreaPattern.TryParse(pattern, out var offsets, out var selfIndex))
            return null;

        var figures = Enumerable.Range(0, state.Live.Figures.Length).ToList();
        var foes = figures.Where(figure => state.SideOf(figure) == Side.Foe && !state.Live.Figures[figure].Has("Invisible")).ToArray();
        var friends = catchesFriends ? figures.Where(figure => state.SideOf(figure) == Side.Friend).ToArray() : [];

        // A pattern drawn around the attacker is not placed by range.
        var asked = (pattern, state.ActorHex, selfIndex >= 0 ? null : effect.Range, state.VertexSight);
        var onBoard = Covers.GetValue(state.Grid, static _ => new());
        if (!onBoard.TryGetValue(asked, out var covers))
            onBoard[asked] = covers = CoversOf(state, offsets, selfIndex, effect.Range);

        ImmutableArray<int> In(int[] among, int[] covered)
        {
            ImmutableArray<int>.Builder? found = null;
            foreach (var figure in among)
            {
                if (Array.IndexOf(covered, state.HexOf(figure)) >= 0)
                    (found ??= ImmutableArray.CreateBuilder<int>()).Add(figure);
            }
            return found?.ToImmutable() ?? [];
        }

        var caught = new List<Caught>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var covered in covers)
        {
            var hit = In(foes, covered);
            if (hit.IsEmpty)
                continue;
            var one = new Caught(hit, In(friends, covered));
            if (seen.Add($"{string.Join(',', one.Foes)}/{string.Join(',', one.Friends)}"))
                caught.Add(one);
        }
        return caught;
    }

    /// <summary>The hexes each placement covers, each set once, in the order the placements are first made.</summary>
    private static int[][] CoversOf(TurnState state, IReadOnlyList<HexOffset> offsets, int selfIndex, int? range) =>
    [
        .. (selfIndex >= 0 ? Around(state, offsets, selfIndex) : Onto(state, offsets, range))
            .Select(covered => covered.Order().ToArray())
            .DistinctBy(covered => string.Join(',', covered)),
    ];

    /// <summary>The pattern with its <c>G</c> hex on the attacker, turned every way.</summary>
    private static IEnumerable<HashSet<int>> Around(TurnState state, IReadOnlyList<HexOffset> offsets, int selfIndex) =>
        Turned(state, offsets, offsets[selfIndex], state.ActorHex);

    /// <summary>The pattern with each of its hexes in turn on each hex in reach, empty or not, turned every way.</summary>
    private static IEnumerable<HashSet<int>> Onto(TurnState state, IReadOnlyList<HexOffset> offsets, int? range) =>
        Targeting.Hexes(state, state.ActorHex, range)
            .SelectMany(anchor => offsets.SelectMany(pin => Turned(state, offsets, pin, anchor)));

    /// <summary>The hexes the pattern covers when <paramref name="pin"/> is on <paramref name="center"/>, in each of the six turns; hexes off the board are dropped.</summary>
    private static IEnumerable<HashSet<int>> Turned(TurnState state, IReadOnlyList<HexOffset> offsets, HexOffset pin, int center)
    {
        for (var turn = 0; turn < Rotations; turn++)
        {
            yield return
            [
                .. offsets
                    .Select(offset => state.Grid.ApplyOffset(center, HexOffsets.Rotate(HexOffsets.Pin(offset, pin), turn)))
                    .Where(hex => hex != -1),
            ];
        }
    }
}
