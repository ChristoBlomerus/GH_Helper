using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// A board prepared once and shared by every situation built from it (a forecast solves one per monster and card, all on the same board).
/// Sharing must change how long the solver takes and nothing it answers.
/// </summary>
public sealed class PreparedBoardTests
{
    private static readonly BoardMap Board = Advisor.BoardSketch.Map(
        "..........",
        "...OOOO...",
        "..........",
        "..D.D.D...",
        "..........");

    private static readonly bool[] NoArea = new bool[MonsterAction.AoeSize];

    private static readonly MonsterAction Walker = new(3, 0, 1, false, false, false, false, NoArea);
    private static readonly MonsterAction Archer = new(3, 3, 1, false, false, false, false, NoArea);
    private static readonly MonsterAction Flyer = new(4, 0, 1, true, false, false, false, NoArea);

    private static LiveBoard Live() => new(1, "ActionSelection",
    [
        Advisor.BoardSketch.Monster("OozeID", 1, 0),
        Advisor.BoardSketch.Monster("OozeID", 8, 4),
        Advisor.BoardSketch.Player("AxeID", 8, 0),
        Advisor.BoardSketch.Player("BowID", 2, 4),
    ]);

    private static int Initiative(BoardFigure figure) => figure.ClassId == "AxeID" ? 20 : 40;

    private static string Describe(IReadOnlyList<MonsterMove> moves) =>
        string.Join(" | ", moves.Select(move => $"focus {move.Focus} from {move.AttackLocation} to [{string.Join(",", move.Destinations)}] hits [{string.Join(",", move.Targets)}]"));

    [Fact]
    public void A_prepared_board_builds_the_situation_the_plain_build_does()
    {
        var live = Live();

        var plain = SituationBuilder.Build(Board, live, 0, Walker, MonsterRules.Gloomhaven, Initiative);
        var prepared = SituationBuilder.Build(SituationBuilder.Prepare(Board, live), live, 0, Walker, MonsterRules.Gloomhaven, Initiative);

        Assert.Equal((plain.Situation.Width, plain.Situation.Height), (prepared.Situation.Width, prepared.Situation.Height));
        Assert.Equal(plain.Situation.Figures, prepared.Situation.Figures);
        Assert.Equal(plain.Situation.Contents, prepared.Situation.Contents);
        Assert.Equal(plain.Situation.Initiatives, prepared.Situation.Initiatives);
        Assert.Equal(plain.Situation.Walls, prepared.Situation.Walls);
        Assert.Equal(plain.ActorHex, prepared.ActorHex);
    }

    [Fact]
    public void Situations_built_from_one_prepared_board_share_what_the_solver_works_out_about_it()
    {
        var live = Live();
        var board = SituationBuilder.Prepare(Board, live);

        var first = SituationBuilder.Build(board, live, 0, Walker, MonsterRules.Gloomhaven, Initiative);
        var second = SituationBuilder.Build(board, live, 1, Archer, MonsterRules.Gloomhaven, Initiative);

        Assert.NotNull(first.Situation.Shared);
        Assert.Same(first.Situation.Shared, second.Situation.Shared);
    }

    [Fact]
    public void Solving_on_a_shared_board_gives_the_plays_a_board_of_its_own_would()
    {
        var live = Live();
        var board = SituationBuilder.Prepare(Board, live);

        foreach (var rules in new[] { MonsterRules.Gloomhaven, MonsterRules.Frosthaven })
        {
            // Every actor and action in turn on one shared board, so what one solve caches is there for the next.
            foreach (var actor in new[] { 0, 1 })
            {
                foreach (var action in new[] { Walker, Archer, Flyer })
                {
                    var shared = SituationBuilder.Build(board, live, actor, action, rules, Initiative).Situation;
                    var alone = shared with { Shared = null };

                    Assert.Equal(Describe(MonsterSolver.Solve(alone)), Describe(MonsterSolver.Solve(shared)));
                }
            }
        }
    }

    /// <summary>
    /// Boards of walls, traps, rubble and obstacles with figures scattered on them, every monster solved for every kind of move on one shared
    /// board and again alone. What is cached on the way (distances, sight, travel graphs) depends on the monster's flags and the characters
    /// standing in the way, so the boards and layouts are varied enough that a key that left one out would show.
    /// </summary>
    [Fact]
    public void Solving_on_a_shared_board_matches_solving_alone_on_many_random_boards()
    {
        var actions = EveryKindOfMove();
        var random = new Random(20261123);
        var compared = 0;

        for (var round = 0; round < 25; round++)
        {
            // Two layouts of the figures on one board, both solved on the board prepared for the first: figures that moved since must not read as they stood.
            BoardFigure[][] layouts = [RandomFigures(random), RandomFigures(random)];
            var board = RandomBoard(random, layouts);
            var prepared = SituationBuilder.Prepare(board, new LiveBoard(1, "ActionSelection", [.. layouts[0]]));

            foreach (var figures in layouts)
            {
                var live = new LiveBoard(1, "ActionSelection", [.. figures]);
                for (var actor = 0; actor < figures.Length; actor++)
                {
                    if (figures[actor].Role != FigureRole.Monster)
                        continue;
                    foreach (var action in actions.OrderBy(_ => random.Next()))
                    {
                        var rules = random.Next(2) == 0 ? MonsterRules.Gloomhaven : MonsterRules.Frosthaven;
                        var shared = SituationBuilder.Build(prepared, live, actor, action, rules, Initiative).Situation;

                        Assert.Equal(Describe(MonsterSolver.Solve(shared with { Shared = null })), Describe(MonsterSolver.Solve(shared)));
                        compared++;
                    }
                }
            }
        }

        Assert.True(compared > 600, $"only {compared} solves were compared");
    }

    private static MonsterAction[] EveryKindOfMove()
    {
        Assert.True(AreaPattern.TryParse("0,0,R|2,0,R|1,1,R", out var offsets, out var selfIndex));
        return
        [
            Walker,
            Archer,
            Flyer,
            Walker with { Jumping = true },
            Walker with { Teleport = true },
            Archer with { AoeOffsets = offsets, AoeSelfIndex = selfIndex, Targets = 1 },
        ];
    }

    /// <summary>
    /// A forecast solves a monster for every card its deck may draw, and the advisor forecasts the boards of several pairs at once, so threads
    /// meet in what one board keeps (its travel graphs and scores). Each solve is checked against the same solve alone.
    /// </summary>
    [Fact]
    public void Threads_solving_on_one_shared_board_get_the_plays_each_would_get_alone()
    {
        const int Rounds = 12;
        const int Threads = 16;
        var actions = EveryKindOfMove();
        var random = new Random(20261124);

        for (var round = 0; round < Rounds; round++)
        {
            var figures = RandomFigures(random);
            var live = new LiveBoard(1, "ActionSelection", [.. figures]);
            var prepared = SituationBuilder.Prepare(RandomBoard(random, [figures]), live);
            var situations = (
                from actor in Enumerable.Range(0, figures.Length)
                where figures[actor].Role == FigureRole.Monster
                from action in actions
                from rules in new[] { MonsterRules.Gloomhaven, MonsterRules.Frosthaven }
                select SituationBuilder.Build(prepared, live, actor, action, rules, Initiative).Situation).ToList();

            var expected = situations.Select(situation => Describe(MonsterSolver.Solve(situation with { Shared = null }))).ToArray();
            var actual = new string[situations.Count];
            Parallel.For(0, situations.Count, new ParallelOptions { MaxDegreeOfParallelism = Threads }, index => actual[index] = Describe(MonsterSolver.Solve(situations[index])));

            Assert.Equal(expected, actual);
        }
    }

    private static BoardFigure[] RandomFigures(Random random)
    {
        var spots = Enumerable.Range(0, 9 * 8).OrderBy(_ => random.Next()).Take(7).Select(spot => (X: spot % 9, Y: spot / 9)).ToArray();
        return
        [
            Advisor.BoardSketch.Player("AxeID", spots[0].X, spots[0].Y),
            Advisor.BoardSketch.Player("BowID", spots[1].X, spots[1].Y),
            Advisor.BoardSketch.Summon("CatID", spots[2].X, spots[2].Y),
            Advisor.BoardSketch.Monster("OozeID", spots[3].X, spots[3].Y),
            Advisor.BoardSketch.Monster("OozeID", spots[4].X, spots[4].Y),
            Advisor.BoardSketch.Monster("GhoulID", spots[5].X, spots[5].Y),
            Advisor.BoardSketch.Monster("GhoulID", spots[6].X, spots[6].Y),
        ];
    }

    private static BoardMap RandomBoard(Random random, BoardFigure[][] layouts)
    {
        const string Terrain = "........DDTTOO##";
        var occupied = layouts.SelectMany(figures => figures).Select(f => (f.X, f.Y)).ToHashSet();
        return Advisor.BoardSketch.Map(
            [.. Enumerable.Range(0, 8).Select(y => new string([.. Enumerable.Range(0, 9).Select(x => occupied.Contains((x, y)) ? '.' : Terrain[random.Next(Terrain.Length)])]))]);
    }

    [Fact]
    public void A_grid_answers_sight_by_the_rule_it_is_asked_under_whichever_came_first()
    {
        const int Side = 12;
        var contents = Enumerable.Repeat(' ', Side * Side).ToArray();
        foreach (var wall in new[] { 14, 15, 28, 40, 41, 55, 66, 67, 80, 94, 95, 100, 112 })
            contents[wall] = 'X';
        Func<HexGrid> grid = () => new HexGrid(Side, Side, Enumerable.Range(0, Side * Side).Select(_ => new bool[6]).ToArray(), contents);
        var pairs = (from a in Enumerable.Range(0, Side * Side) from b in Enumerable.Range(a + 1, Side * Side - a - 1) select (a, b)).ToList();

        var vertexFresh = grid();
        var fullFresh = grid();
        var both = grid();
        var vertexAnswers = pairs.Select(pair => vertexFresh.HasSight(pair.a, pair.b, true)).ToList();
        var fullAnswers = pairs.Select(pair => fullFresh.HasSight(pair.a, pair.b, false)).ToList();
        var askedVertexFirst = pairs.Select(pair => both.HasSight(pair.a, pair.b, true)).ToList();
        var thenFull = pairs.Select(pair => both.HasSight(pair.a, pair.b, false)).ToList();

        Assert.NotEqual(vertexAnswers, fullAnswers); // the board is one the two rules disagree on, or this proves nothing
        Assert.Equal(vertexAnswers, askedVertexFirst);
        Assert.Equal(fullAnswers, thenFull);
    }
}
