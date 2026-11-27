namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// Predicts what a monster does on its turn from the board: whom it focuses on, where it attacks from, which hexes it may end on and which
/// characters its attack hits. Ported from the <i>gloom</i> Monster Mover (MIT licence, Daniel Nelson; Python 3 fork by Toucan4Life),
/// <c>solver.py</c>, and checked against its scenarios (<c>tests/GhCoach.Engine.Tests/MonsterAi/GloomGoldenTests.cs</c>).
/// </summary>
/// <remarks>
/// Every move returned is an equally good outcome by the rules; where the physical game would let the player choose, several are returned.
/// The explanation text and the drawn sight lines of gloom's solver are not ported.
/// </remarks>
public sealed class MonsterSolver
{
    private readonly MonsterMap _map;
    private readonly bool _proximityIgnoredForFocus;
    private readonly bool _avoidDisadvantageFirst;
    private readonly bool _planForFutureMultiAttack;
    private readonly bool _rankSecondaryTargets;

    private MonsterSolver(MonsterSituation situation)
    {
        _map = new MonsterMap(situation);
        var rules = situation.Rules;
        _proximityIgnoredForFocus = rules.ProximityIgnoredForFocus;
        _avoidDisadvantageFirst = rules.AvoidDisadvantageFirst;
        _planForFutureMultiAttack = rules.PlanFutureMultiAttack;
        _rankSecondaryTargets = rules.RankSecondaryTargets;
    }

    /// <summary>The possible plays for the acting monster (the hex marked <c>A</c> in <paramref name="situation"/>).</summary>
    public static IReadOnlyList<MonsterMove> Solve(MonsterSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        return new MonsterSolver(situation).Run();
    }

    private sealed record Plan(HexSet Targets, int AttackLocation, int Focus, IReadOnlyList<int> Reachable);

    private List<MonsterMove> Run()
    {
        var proximity = _map.Grid.ProximityDistances(_map.ActiveMonsterLocation);
        var (travel, traps) = _map.TravelCost();
        var ranks = SecondaryFocusRanks(proximity);

        var moves = new List<MonsterMove>();
        foreach (var plan in Solve(travel, ranks, traps, proximity))
        {
            if (plan.Reachable.Count == 1 && plan.Reachable[0] == plan.AttackLocation && _map.Monster.HasAttack)
            {
                var patterns = _map.AttackableCombinations(plan.AttackLocation)[plan.Targets]
                    .SelectMany(combination => combination.Patterns)
                    .ToList();
                moves.Add(new MonsterMove(plan.Focus, plan.AttackLocation, plan.Reachable, plan.Targets, patterns));
            }
            else
            {
                moves.Add(new MonsterMove(plan.Focus, plan.AttackLocation, plan.Reachable, HexSet.Empty, []));
            }
        }

        if (moves.Count == 0)
            return [new MonsterMove(-1, -1, [_map.ActiveMonsterLocation], HexSet.Empty, [])];
        return moves;
    }

    private List<Plan> Solve(int[] travel, Dictionary<int, int> ranks, int[] traps, int[] proximity)
    {
        var candidates = _map.AttackableCharacterLocations();
        candidates = SolverCollections.Minima(candidates, pair => traps[pair.Location]);
        candidates = SolverCollections.Minima(candidates, pair => travel[pair.Location]);
        if (!_proximityIgnoredForFocus)
            candidates = SolverCollections.Minima(candidates, pair => proximity[pair.Character]);
        candidates = SolverCollections.Minima(candidates, pair => _map.Initiative(pair.Character));

        var focuses = candidates.Select(pair => pair.Character).Distinct().ToList();

        var attackLocationsByFocus = focuses.ToDictionary(focus => focus, focus => AttackLocationsForFocus(focus, travel, traps));
        var groupIndex = IndexTargetGroups(attackLocationsByFocus);

        var plans = new List<Plan>();
        foreach (var focus in focuses)
        {
            groupIndex.TryGetValue(focus, out var indexed);
            plans.AddRange(SolveForFocus(focus, attackLocationsByFocus[focus], indexed ?? [], travel, ranks, traps));
        }
        return plans;
    }

    /// <summary>The hexes to attack the focus from: fewest traps, reachable this turn if possible, and out of disadvantage if possible.</summary>
    private List<int> AttackLocationsForFocus(int focus, int[] travel, int[] traps)
    {
        var locations = _map.AttackableCharacterLocations().Where(pair => pair.Character == focus).Select(pair => pair.Location).ToList();
        locations = SolverCollections.Minima(locations, location => traps[location]);
        locations = SolverCollections.Minima(locations, location => _map.CanReach(travel, location) ? 0 : 1);
        return SolverCollections.Minima(
            locations,
            location => _avoidDisadvantageFirst && _map.AreAtDisadvantage(focus, location) ? 1 : 0);
    }

    /// <summary>For each focus, the target groups some candidate hex can hit together, with the hexes that can.</summary>
    private Dictionary<int, List<(HexSet Group, HashSet<int> Locations)>> IndexTargetGroups(Dictionary<int, List<int>> attackLocationsByFocus)
    {
        var locationsByGroup = new Dictionary<HexSet, HashSet<int>>();
        foreach (var location in attackLocationsByFocus.Values.SelectMany(l => l).Distinct())
        {
            foreach (var group in _map.AttackableCombinations(location).Keys)
            {
                if (!locationsByGroup.TryGetValue(group, out var set))
                    locationsByGroup[group] = set = [];
                set.Add(location);
            }
        }

        var byFocus = new Dictionary<int, List<(HexSet, HashSet<int>)>>();
        foreach (var (group, locations) in locationsByGroup)
        {
            foreach (var focus in group)
            {
                if (!byFocus.TryGetValue(focus, out var list))
                    byFocus[focus] = list = [];
                list.Add((group, locations));
            }
        }
        return byFocus;
    }

    private List<(HexSet Group, int Location)> GroupsWithLocations(
        int focus,
        List<int> attackLocations,
        List<(HexSet Group, HashSet<int> Locations)> indexed,
        int[] travel,
        Dictionary<int, int> ranks)
    {
        var allowed = attackLocations.ToHashSet();
        var groups = new List<(HexSet Group, List<int> Locations)>();
        foreach (var (group, locations) in indexed)
        {
            var matching = locations.Where(allowed.Contains).ToList();
            if (matching.Count > 0)
                groups.Add((group, matching));
        }

        groups = SolverCollections.Minima(groups, g => -g.Group.Count);
        groups = SolverCollections.Minima(groups, g => g.Locations.Min(location => travel[location]));
        if (_rankSecondaryTargets)
            groups = SolverCollections.Minima(groups, g => TargetCountForEachRank(ranks, g.Group), SolverCollections.LexicographicComparer.Instance);

        var withLocations = groups.SelectMany(g => g.Locations.Select(location => (g.Group, location))).ToList();
        return SolverCollections.Minima(withLocations, pair => pair.Group.Count(target => _map.AreAtDisadvantage(target, pair.location)));
    }

    private static int[] TargetCountForEachRank(Dictionary<int, int> ranks, HexSet group)
    {
        var counts = new int[ranks.Count];
        foreach (var target in group)
            counts[ranks[target]]--;
        return counts;
    }

    private List<Plan> SolveForFocus(
        int focus,
        List<int> attackLocations,
        List<(HexSet Group, HashSet<int> Locations)> indexed,
        int[] travel,
        Dictionary<int, int> ranks,
        int[] traps)
    {
        if (attackLocations.Count == 0)
            return [];

        List<(HexSet Group, int Location)> candidates;
        if (!_planForFutureMultiAttack && !_map.CanReach(travel, attackLocations[0]))
            candidates = attackLocations.Select(location => (HexSet.Of(focus), location)).ToList();
        else
            candidates = GroupsWithLocations(focus, attackLocations, indexed, travel, ranks);

        candidates = SolverCollections.Minima(candidates, pair => travel[pair.Location]);

        return candidates
            .Select(pair => new Plan(pair.Group, pair.Location, focus, ReachableThisTurn(travel, traps, pair.Location)))
            .ToList();
    }

    /// <summary>Where to end the move: the destination itself when it is in reach, else the reachable hex that gets closest (traps first).</summary>
    private List<int> ReachableThisTurn(int[] travel, int[] traps, int destination)
    {
        if (_map.CanReach(travel, destination))
            return [destination];

        var (distanceToDestination, trapsToDestination) = _map.TravelCost(destination);
        var reachable = Enumerable.Range(0, _map.Size)
            .Where(location => _map.CanReach(travel, location) && _map.CanEndMoveOn(location))
            .ToList();
        reachable = SolverCollections.Minima(reachable, location => trapsToDestination[location] + traps[location]);
        reachable = SolverCollections.Minima(reachable, location => distanceToDestination[location]);
        return SolverCollections.Minima(reachable, location => travel[location]);
    }

    /// <summary>Ranks characters by how the rules order the focus: nearest first (unless the rule set ignores proximity), then lowest initiative.</summary>
    private Dictionary<int, int> SecondaryFocusRanks(int[] proximity)
    {
        var scores = _map.Characters
            .Select(character => (Score: (Proximity: _proximityIgnoredForFocus ? 0 : proximity[character], Initiative: _map.Initiative(character)), Character: character))
            .ToList();
        var rankOfScore = scores.Select(s => s.Score).Distinct().Order().Select((score, rank) => (score, rank)).ToDictionary(p => p.score, p => p.rank);
        return scores.ToDictionary(s => s.Character, s => rankOfScore[s.Score]);
    }
}
