namespace GhCoach.Engine.MonsterAi;

/// <summary>What a monster could hit from one hex: the characters, the area patterns that hit them, and the extra single-target victims.</summary>
internal sealed record AttackCombination(HexSet Characters, HashSet<HexSet> Patterns, HexSet Secondary);

/// <summary>
/// The monster's view of one situation: where it can travel, from which hexes it can hit whom, and what its area attack covers. Ported
/// from gloom's <c>gloomhaven_map.py</c>; the three rule sets differ only in the line-of-sight rule and a jumping detail.
/// </summary>
internal sealed class MonsterMap
{
    private readonly char[] _figures;
    private readonly int[] _initiatives;
    private readonly bool _vertexSight;
    private readonly bool _difficultTerrainCountsOnJumpEnd;
    private readonly SharedBoard? _shared;

    private readonly Dictionary<int, (int[] Distances, int[] Traps)> _travelCosts = [];
    private Dictionary<int, Dictionary<HexSet, HashSet<HexSet>>>? _mainAttackers;
    private Dictionary<int, HashSet<int>>? _secondaryAttackers;
    private readonly Dictionary<int, Dictionary<HexSet, HashSet<AttackCombination>>> _combinations = [];

    public MonsterMap(MonsterSituation situation)
    {
        ArgumentNullException.ThrowIfNull(situation);
        Monster = situation.Monster;
        Rules = situation.Rules;
        _figures = (char[])situation.Figures.Clone();
        _initiatives = (int[])situation.Initiatives.Clone();
        _vertexSight = Rules.VertexSight;
        _difficultTerrainCountsOnJumpEnd = Rules.DifficultTerrainCountsWhereJumpEnds;
        _shared = situation.Shared;
        Grid = _shared?.Grid ?? new HexGrid(situation.Width, situation.Height, situation.Walls, situation.Contents);

        ActiveMonsterLocation = Array.IndexOf(_figures, 'A');
        if (ActiveMonsterLocation < 0)
            throw new ArgumentException("The situation has no acting monster ('A').", nameof(situation));
        Characters = Enumerable.Range(0, _figures.Length).Where(i => _figures[i] == 'C').ToArray();
    }

    public MonsterAction Monster { get; }

    public MonsterRules Rules { get; }

    public HexGrid Grid { get; }

    public int ActiveMonsterLocation { get; }

    public int[] Characters { get; }

    public int Size => Grid.Size;

    public int Initiative(int character) => _initiatives[character];

    private char Content(int location) => Grid.Contents[location];

    public bool CanEndMoveOn(int location)
    {
        var allowed = Monster.Flying ? " TOHDI" : " THDI";
        return allowed.Contains(Content(location)) && (_figures[location] is ' ' or 'A');
    }

    public bool CanTarget(int location) => Content(location) is not ('X' or 'O');

    /// <summary>Whether a hex of a ranged area can be the one that puts the area in range.</summary>
    private bool CanBringAreaIntoRange(int location) => Rules.AreaRangeFromObstacles ? Content(location) != 'X' : CanTarget(location);

    private bool CanTravelThrough(int location)
    {
        if (Monster.Teleport)
            return " XTHDOI".Contains(Content(location));
        if (Monster.Flying || Monster.Jumping)
            return " THDOI".Contains(Content(location));
        return " THDI".Contains(Content(location)) && _figures[location] != 'C';
    }

    private bool IsDamaging(int location) => !Monster.Flying && Content(location) is 'T' or 'H';

    private bool IsIcy(int location) => Content(location) == 'I';

    private bool IsDifficult(int location) => Content(location) == 'D';

    public bool CanReach(int[] travelDistances, int destination) => travelDistances[destination] <= Monster.Move;

    public bool AreAtDisadvantage(int locationA, int locationB) =>
        Rules.ConsidersDisadvantage && Monster.IsSusceptibleToDisadvantage && Grid.IsAdjacent(locationB, locationA);

    // --- movement ---------------------------------------------------------------------------------------------------

    private (int Location, bool Slid) Slide(int neighbor, int edge)
    {
        var slid = false;
        if (Monster.Flying || Monster.Jumping || Monster.Teleport)
            return (neighbor, slid);

        while (IsIcy(neighbor))
        {
            slid = true;
            var next = Grid.Neighbors[neighbor][edge];
            if (next == -1 || !CanTravelThrough(next) || _figures[next] == 'M' || Grid.Walls[neighbor][edge])
                break;
            neighbor = next;
        }
        return (neighbor, slid);
    }

    private (int Traps, int Distance) StepCost(int neighbor, bool slid)
    {
        var distance = !IsDifficult(neighbor) || Monster.Flying || Monster.Teleport || slid || Monster.Jumping ? 1 : 2;
        var traps = Monster.Jumping || Monster.Teleport || !IsDamaging(neighbor) ? 0 : 1;
        return (traps, distance);
    }

    private List<(int Neighbor, int Traps, int Distance)> StepsFrom(int location)
    {
        var steps = new List<(int, int, int)>();
        for (var edge = 0; edge < 6; edge++)
        {
            var neighbor = Grid.Neighbors[location][edge];
            if (neighbor == -1 || !CanTravelThrough(neighbor) || Grid.Walls[location][edge])
                continue;

            var (landing, slid) = Slide(neighbor, edge);
            var (traps, distance) = StepCost(landing, slid);
            steps.Add((landing, traps, distance));
        }
        return steps;
    }

    /// <summary>The travel graph, shared with the other monsters on the board that move the same way and meet the same obstacles.</summary>
    private List<(int Neighbor, int Traps, int Distance)>[] TravelGraph(bool reversed) =>
        _shared is null
            ? BuildTravelGraph(reversed)
            : _shared.TravelGraph(Monster.Flying, Monster.Jumping, Monster.Teleport, reversed, _figures, () => BuildTravelGraph(reversed));

    private List<(int Neighbor, int Traps, int Distance)>[] BuildTravelGraph(bool reversed)
    {
        var graph = new List<(int, int, int)>[Size];
        for (var i = 0; i < Size; i++)
            graph[i] = [];

        for (var current = 0; current < Size; current++)
        {
            foreach (var (neighbor, traps, distance) in StepsFrom(current))
            {
                if (reversed)
                    graph[neighbor].Add((current, traps, distance));
                else
                    graph[current].Add((neighbor, traps, distance));
            }
        }
        return graph;
    }

    /// <summary>
    /// Cheapest travel from the acting monster to every hex (or, with <paramref name="destination"/>, from every hex to that hex): hexes of
    /// movement and traps stepped on. Unreachable hexes show 999.
    /// </summary>
    public (int[] Distances, int[] Traps) TravelCost(int destination = -1)
    {
        if (_travelCosts.TryGetValue(destination, out var cached))
            return cached;

        var start = destination == -1 ? ActiveMonsterLocation : destination;
        var reversed = destination != -1;
        var scores = _shared is null
            ? SolverCollections.Dijkstra(start, TravelGraph(reversed))
            : _shared.TravelScores(Monster.Flying, Monster.Jumping, Monster.Teleport, reversed, _figures, start, () => SolverCollections.Dijkstra(start, TravelGraph(reversed)));

        var distances = new int[Size];
        var traps = new int[Size];
        for (var i = 0; i < Size; i++)
        {
            distances[i] = scores[i].Distance + (IsDifficult(i) && Monster.Jumping && _difficultTerrainCountsOnJumpEnd ? 1 : 0);
            traps[i] = scores[i].Traps + (IsDamaging(i) && (Monster.Jumping || Monster.Teleport) ? 1 : 0);
        }
        return _travelCosts[destination] = (distances, traps);
    }

    // --- attacking --------------------------------------------------------------------------------------------------

    private bool Sees(int locationA, int locationB) => Grid.HasSight(locationA, locationB, _vertexSight);

    /// <summary>Hexes from which each character can be hit by a plain attack, and which the monster can reach and stop on.</summary>
    private Dictionary<int, HashSet<int>> SecondaryAttackers()
    {
        if (_secondaryAttackers is not null)
            return _secondaryAttackers;

        var (distances, _) = TravelCost();
        _secondaryAttackers = SolverCollections.InvertKeyValues(
            Characters,
            character => Grid.LocationsWithinRange(character, Monster.AttackRange)
                .Where(location => distances[location] != SolverCollections.Unreachable && CanEndMoveOn(location) && Sees(character, location)));
        return _secondaryAttackers;
    }

    /// <summary>For each hex the monster can attack from: the groups of characters it hits from there, with the area patterns that do it.</summary>
    private Dictionary<int, Dictionary<HexSet, HashSet<HexSet>>> MainAttackers()
    {
        if (_mainAttackers is not null)
            return _mainAttackers;

        if (!Monster.IsAoe)
        {
            return _mainAttackers = SecondaryAttackers().ToDictionary(
                pair => pair.Key,
                pair => pair.Value.ToDictionary(character => HexSet.Of(character), _ => new HashSet<HexSet>()));
        }

        var (distances, _) = TravelCost();
        Dictionary<int, HashSet<HexSet>> byLocation;
        if (Monster.IsMeleeAoe)
        {
            byLocation = PatternsWithFixedCenter();
        }
        else
        {
            var patterns = Grid.PatternsHittingHexes(Characters, Monster.AoePattern()).Select(HexSet.Of).Distinct();
            byLocation = SolverCollections.InvertKeyValues(
                patterns,
                pattern => pattern
                    .Where(CanBringAreaIntoRange)
                    .SelectMany(hex => Grid.LocationsWithinRange(hex, Monster.AttackRange).Where(location => Sees(hex, location))));
        }

        var main = new Dictionary<int, Dictionary<HexSet, HashSet<HexSet>>>();
        foreach (var (location, patterns) in byLocation)
        {
            if (distances[location] != SolverCollections.Unreachable && CanEndMoveOn(location))
                main[location] = CharactersByPattern(patterns, location);
        }
        return _mainAttackers = main;
    }

    /// <summary>A melee area attack keeps its shape around the monster: every placement of the pattern with the monster's own hex as the centre.</summary>
    private Dictionary<int, HashSet<HexSet>> PatternsWithFixedCenter()
    {
        var (offsets, indexOfCenter) = Monster.MeleeAoePattern();

        var byCenter = new Dictionary<int, HashSet<HexSet>>();
        foreach (var placement in Grid.PatternsHittingHexes(Characters, offsets))
        {
            // gloom indexes the shortened list when part of the pattern falls off the board; one that loses its centre cannot be placed.
            if (indexOfCenter >= placement.Length)
                continue;
            var center = placement[indexOfCenter];
            if (!byCenter.TryGetValue(center, out var set))
                byCenter[center] = set = [];
            set.Add(HexSet.Of(placement.Where(l => l != center)));
        }
        return byCenter;
    }

    private Dictionary<HexSet, HashSet<HexSet>> CharactersByPattern(IEnumerable<HexSet> patterns, int location)
    {
        var result = new Dictionary<HexSet, HashSet<HexSet>>();
        foreach (var pattern in patterns)
        {
            var visible = HexSet.Of(pattern.Intersect(Characters).Where(character => Sees(character, location)));
            if (!result.TryGetValue(visible, out var group))
                result[visible] = group = [];
            group.Add(pattern);
        }
        return result;
    }

    /// <summary>Every (character, hex to attack it from) pair, in a stable order.</summary>
    public List<(int Character, int Location)> AttackableCharacterLocations() =>
        MainAttackers()
            .SelectMany(pair => pair.Value.Keys.SelectMany(group => group.Select(character => (Character: character, Location: pair.Key))))
            .Distinct()
            .OrderBy(pair => pair.Location)
            .ThenBy(pair => pair.Character)
            .ToList();

    /// <summary>From <paramref name="location"/>, each set of characters the monster can hit together (main targets plus any extra single targets).</summary>
    public Dictionary<HexSet, HashSet<AttackCombination>> AttackableCombinations(int location)
    {
        if (_combinations.TryGetValue(location, out var cached))
            return cached;

        var secondary = HexSet.Empty;
        if (Monster.ExtraTargets > 0 && SecondaryAttackers().TryGetValue(location, out var extra))
            secondary = HexSet.Of(extra);

        var attackPatterns = MainAttackers()[location]
            .Select(pair => new AttackCombination(pair.Key, pair.Value, secondary))
            .ToList();

        var pickSize = Math.Min(Monster.ExtraTargets, secondary.Count);
        var grouped = SolverCollections.InvertKeyValues(
            attackPatterns,
            attack => SolverCollections.Combinations(secondary.ToArray(), pickSize).Select(picked => HexSet.Of(picked.Concat(attack.Characters))));
        return _combinations[location] = grouped.ToDictionary(pair => pair.Key, pair => pair.Value);
    }
}
