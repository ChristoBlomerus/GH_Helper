using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Progress;

/// <summary>One character on the board, for where it is to go: its hex, the hexes it usually moves in a turn and how far it attacks.</summary>
internal sealed record Traveller(string ClassId, int Hex, int Move, int AttackRange);

/// <summary>
/// Where the acting character is heading (docs/phase-3-completion-plan.md §3s): its own goal hex of a reach objective; else, with no enemy
/// in view, the nearest loot token of a loot objective, or the one door the party goes to; else, with no enemy able to come to the party
/// (each asleep, or of a kind that never moves), the nearest of them.
/// </summary>
internal static class ProgressSetup
{
    private const string MoveType = "Move";
    private const string AttackType = "Attack";

    /// <summary>The least a usual move is: the default action any card may be played as.</summary>
    private const int DefaultMove = 2;

    /// <summary>The range of an attack that prints none, the default one among them: the hex beside.</summary>
    private const int Beside = 1;

    /// <summary>The most goal hexes tried: every way of giving them out is looked at.</summary>
    private const int MostGoals = 8;

    /// <summary>The objective types that ask characters to stand on goal hexes.</summary>
    private static readonly ImmutableHashSet<string> ReachTypes = ["ActorReachPosition", "AnyActorReachPosition"];

    private const string AnyReachType = "AnyActorReachPosition";
    private const string LootType = "LootX";

    /// <param name="before">The journal's lines up to the moment; the last map line says the board and loot, the last live line the objectives.</param>
    /// <param name="roundWorth">What a round of the character is worth, in health; <see cref="ScenarioPace.UsualRoundValue"/> when it says nothing.</param>
    /// <returns>Null for anyone but a character, and when nothing calls for moving.</returns>
    public static ProgressGoals? For(
        TurnState state,
        RulesDatabase rules,
        IReadOnlyList<LivePlayer> players,
        IReadOnlyList<JournalEvent> before,
        double roundWorth)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(before);

        if (state.Actor.Role != FigureRole.Player)
            return null;

        var party = Party(state.Live, state.Board, rules, players);
        var actor = party.FirstOrDefault(traveller => traveller.ClassId == state.Actor.ClassId);
        if (actor is null)
            return null;

        var worth = roundWorth > 0 ? roundWorth : ScenarioPace.UsualRoundValue;
        ProgressGoals Goals(GoalKind kind, ImmutableArray<int> distance, int floor) => new(kind, actor.ClassId, distance, floor, actor.Move, worth);

        var objectives = LastObjectives(before);
        if (ReachObjective(objectives) is { } reach && !reach.Positions.IsEmpty)
        {
            var assigned = Assign(state.Board, state.Grid, party, HexesOf(state.Board, reach.Positions), Needed(reach, party.Length));
            return assigned.TryGetValue(actor.ClassId, out var own) ? Goals(GoalKind.GoalHex, own.Distance, 0) : null;
        }

        // A room with an enemy in view is for the enemy; the walk is for when there is none, or when none of them can come to the party,
        // which then has to go to them.
        if (AnyEnemy(state.Live))
            return Waiting(state, rules, actor) is { } waiting ? Goals(GoalKind.Waiting, waiting, 1) : null;

        if (objectives?.Any(objective => objective is { IsWin: true, Complete: false, Type: LootType }) == true && LootOf(before, state.Board) is { IsEmpty: false } tokens)
            return Goals(GoalKind.Loot, ProgressGoals.DistancesTo(state.Board, state.Grid, tokens), 0) with { Tokens = tokens };

        return Door(state, party, actor, Goals);
    }

    /// <summary>Whether an enemy is in view: a neutral figure or an ally of the party is not one.</summary>
    public static bool AnyEnemy(LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(board);
        return board.Figures.Any(IsEnemy);
    }

    private static bool IsEnemy(BoardFigure figure) => figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2";

    /// <summary>
    /// The steps from every hex to the enemy it is nearest, when none in view can come to the party; null while one can. The walk to a
    /// sleeper goes to the hex beside it, which is what wakes it. A kind that never moves already attacks, so the walk to it ends where a
    /// move and an attack reach: its steps are counted short of that, and a turn that walked in to hit is not paid for both.
    /// </summary>
    private static ImmutableArray<int>? Waiting(TurnState state, RulesDatabase rules, Traveller actor)
    {
        var enemies = state.Live.Figures.Where(IsEnemy).ToList();
        var asleep = enemies.Where(figure => figure.Has("Sleep")).ToList();
        var shooting = enemies.Except(asleep).ToList();
        if (shooting.Any(figure => !NeverMoves(figure, rules)))
            return null;

        ImmutableArray<int> StepsTo(IEnumerable<BoardFigure> figures) =>
            ProgressGoals.DistancesTo(state.Board, state.Grid, figures.Select(figure => state.Board.HexOf(figure.X, figure.Y)));

        var shortOf = Math.Max(0, actor.Move + actor.AttackRange - 1);
        var steps = new ImmutableArray<int>?[]
        {
            asleep.Count == 0 ? null : StepsTo(asleep),
            shooting.Count == 0 ? null : StepsTo(shooting).Select(away => away == ProgressGoals.Unreached ? away : Math.Max(0, away - shortOf)).ToImmutableArray(),
        };
        return [.. Enumerable.Range(0, state.Grid.Size).Select(hex => steps.Where(found => found is not null).Min(found => found!.Value[hex]))];
    }

    /// <summary>Whether the figure's kind has a move of 0, as Ancient Artillery and Deep Terrors do.</summary>
    private static bool NeverMoves(BoardFigure figure, RulesDatabase rules) =>
        rules.Monsters.TryGetValue(figure.ClassId, out var monster) && monster.StatsByLevel.TryGetValue(figure.Level, out var stats) && stats.Move == 0;

    /// <summary>The reach objective still to be met; null when there is none.</summary>
    public static LiveObjective? ReachObjective(IReadOnlyList<LiveObjective>? objectives) =>
        objectives?.FirstOrDefault(objective => objective.IsWin && !objective.Complete && ReachTypes.Contains(objective.Type));

    /// <summary>How many more characters a reach objective needs on its goals, of <paramref name="party"/> on the board.</summary>
    public static int Needed(LiveObjective reach, int party)
    {
        ArgumentNullException.ThrowIfNull(reach);
        var target = reach.Target ?? (reach.Type == AnyReachType ? 1 : party);
        return Math.Clamp(target - (reach.Current ?? 0), 0, party);
    }

    /// <summary>
    /// The rounds a reach objective still needs: the most any character it is given to needs, its steps over its usual move, rounded up.
    /// Null when no goal is in view, or the goals in view are too few or out of reach for those still needed.
    /// </summary>
    public static int? RoundsToReach(BoardMap map, LiveBoard live, RulesDatabase rules, IReadOnlyList<LivePlayer> players, LiveObjective reach)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(reach);
        if (reach.Positions.IsEmpty)
            return null;

        var board = BoardGrid.From(map, live.Figures.Select(figure => (figure.X, figure.Y)));
        var party = Party(live, board, rules, players);
        var needed = Needed(reach, party.Length);
        if (needed == 0)
            return 0;

        var assigned = Assign(board, board.ToHexGrid(), party, HexesOf(board, reach.Positions), needed);
        return assigned.Count < needed
            ? null
            : party.Where(traveller => assigned.ContainsKey(traveller.ClassId))
                .Max(traveller => (assigned[traveller.ClassId].Steps + traveller.Move - 1) / traveller.Move);
    }

    /// <summary>The party's characters on the board, each with its usual move and attack range.</summary>
    private static ImmutableArray<Traveller> Party(LiveBoard live, BoardGrid board, RulesDatabase rules, IReadOnlyList<LivePlayer> players) =>
    [
        .. live.Figures
            .Where(figure => figure.Role == FigureRole.Player)
            .Select(figure =>
            {
                var player = players.FirstOrDefault(one => one.ClassId == figure.ClassId);
                return new Traveller(
                    figure.ClassId,
                    board.HexOf(figure.X, figure.Y),
                    Usual(rules, player, figure.Level, MoveType, effect => effect.Amount, DefaultMove),
                    Usual(rules, player, figure.Level, AttackType, effect => effect.Range ?? Beside, Beside));
            }),
    ];

    /// <summary>
    /// The middle of what the character's cards give of one kind of ability: for each card the better of its halves, and never less than
    /// what any card may be played as.
    /// </summary>
    private static int Usual(RulesDatabase rules, LivePlayer? player, int level, string type, Func<CardEffect, int> value, int least)
    {
        if (player is null)
            return least;

        // Every card the character has, or, with its cards hidden, may have (§4d D3).
        var best = KnownDeck.Everything(rules.AbilityCards, player, level)
            .Select(card => CardEffects.Leaves([.. CardEffects.Of(card.Top), .. CardEffects.Of(card.Bottom)])
                .Where(effect => effect.Type == type)
                .Select(value)
                .Append(least)
                .Max())
            .Order()
            .ToList();
        return best.Count == 0 ? least : best[best.Count / 2];
    }

    /// <summary>
    /// The goals given to the characters still needed, to different hexes, for the fewest steps in all: every way is tried. Characters with no
    /// way to any goal are left out.
    /// </summary>
    private static Dictionary<string, (ImmutableArray<int> Distance, int Steps)> Assign(
        BoardGrid board,
        HexGrid grid,
        ImmutableArray<Traveller> party,
        ImmutableArray<int> goals,
        int needed)
    {
        var distances = goals.Take(MostGoals).Select(goal => ProgressGoals.DistancesTo(board, grid, [goal])).ToList();
        var best = new Dictionary<string, (ImmutableArray<int>, int)>(StringComparer.Ordinal);
        var bestCount = 0;
        var bestSteps = long.MaxValue;
        var chosen = new List<(int Traveller, int Goal)>();

        void Try(int next, long steps)
        {
            var count = chosen.Count;
            if (count > bestCount || (count == bestCount && steps < bestSteps))
            {
                (bestCount, bestSteps) = (count, steps);
                best = chosen.ToDictionary(
                    pair => party[pair.Traveller].ClassId,
                    pair => (distances[pair.Goal], distances[pair.Goal][party[pair.Traveller].Hex]),
                    StringComparer.Ordinal);
            }
            if (count >= needed || next >= party.Length)
                return;

            for (var goal = 0; goal < distances.Count; goal++)
            {
                var away = distances[goal][party[next].Hex];
                if (away == ProgressGoals.Unreached || chosen.Any(pair => pair.Goal == goal))
                    continue;
                chosen.Add((next, goal));
                Try(next + 1, steps + away);
                chosen.RemoveAt(chosen.Count - 1);
            }
            Try(next + 1, steps);
        }

        Try(0, 0);
        return best;
    }

    /// <summary>The closed door with the fewest steps from the characters in all, the lowest hex of those level; null when there is none.</summary>
    private static ProgressGoals? Door(TurnState state, ImmutableArray<Traveller> party, Traveller actor, Func<GoalKind, ImmutableArray<int>, int, ProgressGoals> goals)
    {
        var doors = state.Board.ClosedDoors
            .Order()
            .Select(door => (Door: door, Distance: ProgressGoals.DistancesTo(state.Board, state.Grid, [door])))
            .Where(found => party.All(traveller => found.Distance[traveller.Hex] != ProgressGoals.Unreached))
            .OrderBy(found => party.Sum(traveller => (long)found.Distance[traveller.Hex]))
            .ThenBy(found => found.Door)
            .ToList();
        if (doors.Count == 0)
            return null;

        var distance = doors[0].Distance;
        return goals(GoalKind.Door, distance, actor.Move) with
        {
            OthersAtDoor = party.Where(traveller => traveller.ClassId != actor.ClassId).All(traveller => distance[traveller.Hex] <= traveller.Move),
        };
    }

    private static ImmutableArray<int> HexesOf(BoardGrid board, ImmutableArray<(int X, int Y)> tiles) =>
        [.. tiles.Where(tile => tile.X >= 0 && tile.X < board.Rows && tile.Y >= 0 && tile.Y < board.Columns).Select(tile => board.HexOf(tile.X, tile.Y))];

    /// <summary>The loot tokens on the latest map line, by hex.</summary>
    private static ImmutableHashSet<int> LootOf(IReadOnlyList<JournalEvent> before, BoardGrid board)
    {
        for (var index = before.Count - 1; index >= 0; index--)
        {
            if (before[index].Kind == JournalKind.Map)
                return [.. HexesOf(board, [.. BoardMap.From(before[index]).Loot.Select(token => (token.X, token.Y))])];
        }
        return [];
    }

    private static IReadOnlyList<LiveObjective>? LastObjectives(IReadOnlyList<JournalEvent> before)
    {
        for (var index = before.Count - 1; index >= 0; index--)
        {
            if (before[index].Kind == JournalKind.Live)
                return LiveObjectives.From(before[index]);
        }
        return null;
    }
}
