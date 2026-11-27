using System.Collections.Immutable;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// Whom an ability played from a hex can pick (docs/phase-3-plan.md, P3-M3). A melee ability (no range, or range 1) reaches the figures
/// next to the hex with no wall between; a ranged one reaches figures within its range, counted in steps around walls, that are in line of
/// sight. Obstacles and figures block neither.
/// </summary>
public static class Targeting
{
    private const int MeleeRange = 1;

    /// <summary>The enemies an attack from <paramref name="from"/> can pick, as indices into the live line's figures. Invisible enemies can't be picked.</summary>
    public static ImmutableArray<int> Foes(TurnState state, int from, int? range)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. Figures(state).Where(f => state.SideOf(f) == Side.Foe && !state.Live.Figures[f].Has("Invisible") && InReach(state, from, f, range))];
    }

    /// <summary>
    /// The figures on your side a heal, shield or retaliate from <paramref name="from"/> can pick: those its filter passes
    /// (<see cref="FriendFilter.Of"/>) that it reaches (<see cref="ReachOf"/>). You are always in reach of yourself.
    /// </summary>
    public static ImmutableArray<int> Friends(TurnState state, int from, CardEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return Friends(state, from, FriendFilter.Of(effect), ReachOf(effect));
    }

    /// <summary>The same with a filter already read, such as an aura's, and a reach; a null <paramref name="reach"/> is the whole map.</summary>
    public static ImmutableArray<int> Friends(TurnState state, int from, FriendFilter filter, int? reach)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(filter);
        return
        [
            .. Figures(state).Where(f => state.SideOf(f) switch
            {
                Side.Self => filter.Passes(state.Live.Figures[f], isSelf: true),
                Side.Friend => filter.Passes(state.Live.Figures[f], isSelf: false) && (reach is null || InReach(state, from, f, reach)),
                _ => false,
            }),
        ];
    }

    /// <summary>Your allies within <paramref name="range"/> of <paramref name="from"/>, whoever they are: what a command reaches.</summary>
    internal static ImmutableArray<int> Allies(TurnState state, int from, int range) =>
        [.. Figures(state).Where(f => state.SideOf(f) == Side.Friend && InReach(state, from, f, range))];

    /// <summary>How far an ability reaches your side: null, the whole map, when it targets everyone (a room counts as the map), else its range, or 1.</summary>
    internal static int? ReachOf(CardEffect effect) =>
        TargetsEveryone(effect.Raw.Str("Targeting")) ? null : effect.Range ?? MeleeRange;

    /// <summary>How far an aura reaches, by its <c>AuraTargeting</c>; the default is its ability's range, or 1.</summary>
    internal static int? AuraReachOf(CardEffect effect) =>
        TargetsEveryone(effect.Raw.Map("ActiveBonus")?.Str("AuraTargeting")) ? null : effect.Range ?? MeleeRange;

    private static bool TargetsEveryone(string? targeting) => targeting is "All" or "Room" or "AllConnectedRooms";

    /// <summary>
    /// The hexes an ability from <paramref name="from"/> can be aimed at, occupied or not, by the same reach as the figures: its own hex is
    /// not one, and neither is a wall or anything behind one. What an area attack is placed on.
    /// </summary>
    public static ImmutableArray<int> Hexes(TurnState state, int from, int? range)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. Enumerable.Range(0, state.Grid.Size).Where(hex => hex != from && InReachOfHex(state, from, hex, range))];
    }

    private static IEnumerable<int> Figures(TurnState state) => Enumerable.Range(0, state.Live.Figures.Length);

    private static bool InReach(TurnState state, int from, int figure, int? range) => InReachOfHex(state, from, state.HexOf(figure), range);

    private static bool InReachOfHex(TurnState state, int from, int to, int? range)
    {
        var reach = range ?? MeleeRange;
        if (reach <= MeleeRange)
            return state.Grid.IsAdjacent(from, to);
        return state.Grid.ProximityDistances(from)[to] <= reach && state.Grid.HasSight(from, to, state.VertexSight);
    }
}
