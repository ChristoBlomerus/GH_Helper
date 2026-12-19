using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor;

/// <summary>One figure a play pushes or pulls, and the way it takes: each hex it enters in order, the end last.</summary>
/// <param name="Figure">Index into the live line's figures.</param>
public sealed record FigurePush(int Figure, ImmutableArray<int> Way)
{
    /// <summary>The hex it ends on.</summary>
    public int To => Way[^1];

    /// <summary>It is pulled toward the one who does it, not pushed away.</summary>
    public bool Pulls { get; init; }

    /// <summary>It walks where you send it, as a card that gives you control of it has it (§3q).</summary>
    public bool Steered { get; init; }
}

/// <summary>What a push of a play does to the board (docs/phase-3-plan.md §3j, C6).</summary>
/// <param name="Figure">Index into the live line's figures.</param>
/// <param name="To">The end of its way, where it stands if it lives.</param>
/// <param name="Sprung">The traps the likelier outcome sets off, by hex.</param>
/// <param name="GroundDamage">What the traps and hazardous terrain on the whole way do to a figure that goes all of it.</param>
public sealed record PushDone(int Figure, int To, ImmutableArray<int> Sprung, int GroundDamage);

/// <summary>The part of some damage that traps and hazardous terrain on pushes' ways do, and which of the two they are.</summary>
public sealed record GroundShare(double Damage, bool Traps, bool Hazard)
{
    /// <summary>The shares added up; null when there are none.</summary>
    public static GroundShare? Sum(IEnumerable<GroundShare?> shares)
    {
        var all = shares.OfType<GroundShare>().ToList();
        return all.Count == 0 ? null : new GroundShare(all.Sum(share => share.Damage), all.Any(share => share.Traps), all.Any(share => share.Hazard));
    }

    /// <summary>The share of the same damage counted for <paramref name="part"/> of it.</summary>
    public GroundShare Times(double part) => this with { Damage = Damage * part };
}

/// <summary>The traps and hazardous terrain on a push's way, in the order the figure enters them.</summary>
internal sealed record GroundOnWay(ImmutableArray<(int Hex, GroundHit Hit)> Entered)
{
    /// <summary>What lies on the way of <paramref name="push"/> on the board as it stands: a trap already used up is not among it.</summary>
    public static GroundOnWay Of(TurnState state, FigurePush push)
    {
        var entered = ImmutableArray.CreateBuilder<(int, GroundHit)>();
        foreach (var hex in push.Way)
        {
            if (state.GroundAt(push.Figure, hex) is { } hit)
                entered.Add((hex, hit));
        }
        return new GroundOnWay(entered.ToImmutable());
    }

    /// <summary>What the whole way does.</summary>
    public int Damage => Entered.Sum(one => one.Hit.Damage);

    /// <summary><paramref name="damage"/> as the part of some damage that this way does; null when it does none of it.</summary>
    public GroundShare? ShareOf(double damage) =>
        damage > 0 ? new GroundShare(damage, Entered.Any(one => one.Hit.IsTrap), Entered.Any(one => !one.Hit.IsTrap)) : null;

    /// <summary>
    /// What a figure with <paramref name="health"/> goes over: all of it, but the way ends at the first that kills it
    /// (<c>CAbilityPush.cs:425-450</c>). A health the line does not give is never run out.
    /// </summary>
    public IEnumerable<(int Hex, GroundHit Hit)> Survived(int health)
    {
        var left = health;
        foreach (var one in Entered)
        {
            yield return one;
            if (health > 0 && (left -= one.Hit.Damage) <= 0)
                yield break;
        }
    }

    /// <summary>The traps among <see cref="Survived"/>, by hex: they are used up.</summary>
    public ImmutableArray<int> TrapsSetOffBy(int health) => [.. Survived(health).Where(one => one.Hit.IsTrap).Select(one => one.Hex)];
}

/// <summary>
/// The ways an ability made from where the acting figure stands can push or pull its targets (docs/phase-3-plan.md §3j, C6): not at all first.
/// A push of one figure offers every hex it can end on, the one through the most trap and hazard damage first and then the one farthest from
/// the party, so that a tie goes to not pushing and then to moving the monster away. Pushes of several figures are made one at a time, since
/// each leaves the next its hexes, and only the best <see cref="CommandChoices.Kept"/> ways are offered.
/// </summary>
internal static class PushChoices
{
    /// <summary>One way the pushes can go, and the board it leaves.</summary>
    internal sealed record Way(ImmutableArray<FigurePush> Pushes, TurnState State);

    /// <summary>A way with what ranks it: the ground damage it does, the pairs of foes it leaves side by side, and how far it puts them from the party.</summary>
    private sealed record Ranked(Way Way, int Hurt, int Together, int Away)
    {
        /// <summary>What tells two ways apart: where each figure ends, and the traps gone off.</summary>
        public string Board => $"{string.Join(',', Way.Pushes.OrderBy(push => push.Figure).Select(push => $"{push.Figure}>{push.To}"))}|{Way.State.Live.SprungKey()}";
    }

    /// <param name="targets">The figures it can push, in the order they are pushed when <paramref name="inOrder"/>.</param>
    /// <param name="most">The most of them it pushes.</param>
    /// <param name="inOrder">The game sets the order: each target in turn is pushed or not.</param>
    public static IReadOnlyList<Way> Of(TurnState state, ImmutableArray<int> targets, ForcedMove move, int most, bool inOrder)
    {
        var none = new Ranked(new Way([], state), 0, 0, 0);
        if (targets.IsEmpty)
            return [none.Way];
        if (targets.Length == 1 || most == 1)
        {
            return
            [
                none.Way,
                .. targets.SelectMany(target => Onward(none, target, move)).OrderByDescending(one => one.Hurt).ThenByDescending(one => one.Away).Select(one => one.Way),
            ];
        }

        var several = inOrder ? EachInTurn(none, targets, move) : InAnyOrder(none, targets, move, most);
        return [none.Way, .. several.Select(one => one.Way)];
    }

    private static List<Ranked> InAnyOrder(Ranked none, ImmutableArray<int> targets, ForcedMove move, int most)
    {
        List<Ranked> partial = [none];
        var found = new List<Ranked>();
        for (var pushed = 0; pushed < Math.Min(most, targets.Length) && partial.Count > 0; pushed++)
        {
            partial = Best(partial.SelectMany(one => targets
                .Where(target => one.Way.Pushes.All(push => push.Figure != target))
                .SelectMany(target => Onward(one, target, move))));
            found.AddRange(partial);
        }
        return Best(found);
    }

    private static List<Ranked> EachInTurn(Ranked none, ImmutableArray<int> targets, ForcedMove move)
    {
        List<Ranked> partial = [none];
        foreach (var target in targets)
            partial = Best(partial.SelectMany(one => Onward(one, target, move).Prepend(one)));
        return [.. partial.Where(one => !one.Way.Pushes.IsEmpty)];
    }

    /// <summary>Each way <paramref name="one"/> goes on by pushing the figure at <paramref name="target"/>.</summary>
    private static IEnumerable<Ranked> Onward(Ranked one, int target, ForcedMove move)
    {
        var state = one.Way.State;
        var health = state.Live.Figures[target].Health;
        var ends = move.Steered ? SteeredMoves.Of(state, target, move.Distance) : PushHexes.Of(state, target, state.ActorHex, move);
        foreach (var end in ends)
        {
            var push = new FigurePush(target, end.Way) { Pulls = move.Pulls, Steered = move.Steered };
            var ground = GroundOnWay.Of(state, push);
            var after = state.Pushed(target, end.Hex, ground.TrapsSetOffBy(health));
            var hurt = health > 0 ? Math.Min(ground.Damage, health) : ground.Damage;
            yield return new Ranked(
                new Way(one.Way.Pushes.Add(push), after),
                one.Hurt + hurt,
                FoesTogether(after, one.Way.Pushes.Add(push)),
                one.Away + FromParty(after, target));
        }
    }

    /// <summary>
    /// The best <see cref="CommandChoices.Kept"/> ways that leave different boards: the most ground damage first, and of equals, turns taken
    /// between moving the monsters farthest from the party and leaving them side by side, for an attack on all of them.
    /// </summary>
    private static List<Ranked> Best(IEnumerable<Ranked> ways)
    {
        var different = ways.GroupBy(one => one.Board, StringComparer.Ordinal).Select(same => same.First()).ToList();
        var apart = different.OrderByDescending(one => one.Hurt).ThenByDescending(one => one.Away).ThenByDescending(one => one.Together).ToList();
        var together = different.OrderByDescending(one => one.Hurt).ThenByDescending(one => one.Together).ThenByDescending(one => one.Away).ToList();
        return [.. apart.Zip(together).SelectMany(pair => new[] { pair.First, pair.Second }).Distinct().Take(CommandChoices.Kept)];
    }

    /// <summary>The pairs of a pushed figure and another foe that stand side by side once the pushes are made, each pair counted once.</summary>
    private static int FoesTogether(TurnState state, ImmutableArray<FigurePush> pushes)
    {
        var pushed = pushes.Select(push => push.Figure).ToHashSet();
        return Enumerable.Range(0, state.Live.Figures.Length)
            .Where(other => state.SideOf(other) == Side.Foe)
            .Sum(other => pushed.Count(figure => figure != other
                && !(pushed.Contains(other) && other < figure)
                && state.Grid.IsAdjacent(state.HexOf(figure), state.HexOf(other))));
    }

    private static int FromParty(TurnState state, int figure) =>
        Enumerable.Range(0, state.Live.Figures.Length)
            .Where(other => state.SideOf(other) is Side.Self or Side.Friend)
            .Select(other => state.Grid.ProximityDistances(state.HexOf(other))[state.HexOf(figure)])
            .DefaultIfEmpty(0)
            .Min();
}
