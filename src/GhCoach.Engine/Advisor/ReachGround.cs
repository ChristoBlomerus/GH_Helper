using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the traps and hazardous terrain on the way of a move of the acting figure's own do (docs/phase-3-completion-plan.md §3y, O1). A
/// walk sets off each one it enters, so the way to an end is the one that sets off the least damage among those that fit the move: the
/// game's own path goes round when a way round fits, and the player can set the way through the fewest otherwise. A tie goes to fewer
/// traps, then to fewer points. Ground that would take all the figure's health, or a trap that stuns, immobilizes or puts it to sleep,
/// can be ended on but not walked past (<c>CAbilityMove.cs:756-781</c>, <c>:1139-1165</c>).
/// </summary>
internal static class ReachGround
{
    private static readonly HashSet<string> Halting = new(StringComparer.Ordinal) { "Stun", "Immobilize", "Sleep" };

    private const int NoParent = -1;

    /// <summary>The best walk found to a hex that spends exactly some points: nothing when none was.</summary>
    private struct Walk
    {
        public bool Reached;
        public bool Stops;
        public int Damage;
        public int Traps;
        public int From;
    }

    /// <summary>Whether entering the hex does anything to the figure; a trap with no damage and no condition does not.</summary>
    internal static bool Hurts(GroundHit? hit) => hit is not null && (hit.Damage > 0 || !hit.Conditions.IsDefaultOrEmpty);

    /// <summary>What a jump that lands on <paramref name="hex"/> sets off: only the ground there, and nothing on the hex it starts on.</summary>
    public static GroundOnWay? Landing(TurnState state, int hex) =>
        hex != state.ActorHex && state.GroundAt(state.ActorIndex, hex) is { } hit && Hurts(hit) ? new GroundOnWay([(hex, hit)]) : null;

    /// <summary>
    /// The way of the least damage to each hex a walk can end on, by hex (null for a way that enters no ground). Null when there is no
    /// ground that does anything within the hexes the move reaches, which is when the cheapest way is the only one that matters; a hex
    /// that every walk to it is stopped short of is not in it.
    /// </summary>
    /// <param name="costs">The cheapest path to every hex within the move (<see cref="Reach"/>).</param>
    public static Dictionary<int, GroundOnWay?>? LeastHurtWays(TurnState state, int amount, Dictionary<int, int> costs)
    {
        var ground = new Dictionary<int, GroundHit>();
        foreach (var hex in costs.Keys)
        {
            if (hex != state.ActorHex && state.GroundAt(state.ActorIndex, hex) is { } hit && Hurts(hit))
                ground[hex] = hit;
        }
        if (ground.Count == 0)
            return null;

        var layers = Layers(state, amount, costs, ground);
        var ways = new Dictionary<int, GroundOnWay?>();
        foreach (var (hex, cheapest) in costs)
        {
            if (hex != state.ActorHex && BestPoints(layers, hex, cheapest, amount) is var points and >= 0)
                ways[hex] = WayBack(layers, ground, state, hex, points);
        }
        return ways;
    }

    /// <summary>For each number of points spent, the least damage that reaches each hex by a walk that spends exactly that many.</summary>
    private static Walk[][] Layers(TurnState state, int amount, Dictionary<int, int> costs, Dictionary<int, GroundHit> ground)
    {
        var grid = state.Grid;
        var health = state.Actor.Health;
        var layers = new Walk[amount + 1][];
        var hexes = grid.Neighbors.Keys.Max() + 1;
        for (var points = 0; points <= amount; points++)
            layers[points] = new Walk[hexes];
        layers[0][state.ActorHex] = new Walk { Reached = true, From = NoParent };

        for (var points = 0; points < amount; points++)
        {
            foreach (var hex in costs.Keys)
            {
                var here = layers[points][hex];
                // A closed door is stepped onto and not past, and so is ground that stops the move.
                if (!here.Reached || here.Stops || state.Board.ClosedDoors.Contains(hex))
                    continue;
                for (var edge = 0; edge < 6; edge++)
                {
                    var next = grid.Neighbors[hex][edge];
                    if (next == -1 || grid.Walls[hex][edge] || !Reach.CanEnter(state, next, passOver: false))
                        continue;
                    var reaching = points + StepInto(state, next);
                    if (reaching > amount)
                        continue;

                    var hit = ground.GetValueOrDefault(next);
                    var damage = here.Damage + (hit?.Damage ?? 0);
                    var traps = here.Traps + (hit is { IsTrap: true } ? 1 : 0);
                    ref var there = ref layers[reaching][next];
                    if (there.Reached && (there.Damage < damage || (there.Damage == damage && there.Traps <= traps)))
                        continue;
                    there = new Walk { Reached = true, Damage = damage, Traps = traps, From = hex, Stops = hit is not null && Stops(hit, damage, health) };
                }
            }
        }
        return layers;
    }

    /// <summary>Whether the figure is stopped on the ground it has entered: it has taken all its health there (a health the line does not give is never run out), or it is held.</summary>
    internal static bool Stops(GroundHit hit, int damageSoFar, int health) =>
        (health > 0 && damageSoFar >= health) || (hit.IsTrap && hit.Conditions.Any(Halting.Contains));

    /// <summary>The points of the walk to <paramref name="hex"/> that sets off the least damage, then the fewest traps, then spends the fewest; -1 when no walk gets there.</summary>
    private static int BestPoints(Walk[][] layers, int hex, int cheapest, int amount)
    {
        var best = -1;
        for (var points = cheapest; points <= amount; points++)
        {
            var walk = layers[points][hex];
            if (walk.Reached && (best < 0 || walk.Damage < layers[best][hex].Damage || (walk.Damage == layers[best][hex].Damage && walk.Traps < layers[best][hex].Traps)))
                best = points;
        }
        return best;
    }

    /// <summary>The ground the walk that spent <paramref name="points"/> to reach <paramref name="end"/> entered, in order; null when it entered none.</summary>
    private static GroundOnWay? WayBack(Walk[][] layers, Dictionary<int, GroundHit> ground, TurnState state, int end, int points)
    {
        var entered = new List<(int Hex, GroundHit Hit)>();
        var hex = end;
        while (layers[points][hex] is { From: not NoParent } walk)
        {
            if (ground.TryGetValue(hex, out var hit))
                entered.Add((hex, hit));
            points -= StepInto(state, hex);
            hex = walk.From;
        }
        entered.Reverse();
        return entered.Count == 0 ? null : new GroundOnWay([.. entered]);
    }

    private static int StepInto(TurnState state, int hex) => state.Board.ContentAt(hex) == BoardGrid.Difficult ? Reach.DifficultStepCost : 1;
}
