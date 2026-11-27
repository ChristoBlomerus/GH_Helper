using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>The building blocks of the monster-AI port, and the shape of its answers in simple cases. The scenario-level behaviour is pinned by <see cref="GloomGoldenTests"/>.</summary>
public sealed class MonsterAiUnitTests
{
    private const int Height = 7;
    private const int Width = 16;

    private static MonsterSituation Situation(MonsterAction action, Dictionary<int, char> figures, MonsterRule rule = MonsterRule.Frosthaven)
    {
        var size = Width * Height;
        var placed = Enumerable.Repeat(' ', size).ToArray();
        foreach (var (location, figure) in figures)
            placed[location] = figure;
        return new MonsterSituation(
            Width,
            Height,
            rule,
            action,
            placed,
            Enumerable.Repeat(' ', size).ToArray(),
            new int[size],
            Enumerable.Range(0, size).Select(_ => new bool[6]).ToArray());
    }

    private static MonsterAction Action(int move = 0, int range = 0, int targets = 1) =>
        new(move, range, targets, false, false, false, false, new bool[MonsterAction.AoeSize]);

    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void An_obstacle_can_bring_an_area_attack_into_range_only_by_the_digital_games_rules(bool digital, int targets)
    {
        // The attacker on 21 reaches 2. The triangle 23-24-31 holds both characters, but only its obstacle on 23 is that near. Another
        // triangle reaches the character on 31 through the floor hex 30.
        const int attacker = 21, obstacle = 23, first = 24, second = 31;
        var triangle = new bool[MonsterAction.AoeSize];
        triangle[obstacle] = triangle[first] = triangle[second] = true;
        var situation = Situation(Action(range: 2) with { Aoe = triangle }, new() { [attacker] = 'A', [first] = 'C', [second] = 'C' });
        var contents = (char[])situation.Contents.Clone();
        contents[obstacle] = 'O';
        var rules = digital ? MonsterRules.Observed : MonsterRules.Observed with { AreaRangeFromObstacles = false };

        var plays = MonsterSolver.Solve(situation with { Contents = contents, Rules = rules });

        Assert.NotEmpty(plays);
        Assert.All(plays, play => Assert.Equal(targets, play.Targets.Count()));
    }

    [Fact]
    public void The_tabletop_rules_need_a_hex_that_can_be_hit_in_range() =>
        Assert.All(
            new[] { MonsterRules.Gloomhaven, MonsterRules.Frosthaven, MonsterRules.JawsOfTheLion },
            rules => Assert.False(rules.AreaRangeFromObstacles));

    [Fact]
    public void Offset_between_hexes_applies_back_to_the_same_hex_on_both_column_parities()
    {
        // Arrange
        const int side = 21;
        const int size = side * side;
        var centers = new[] { 0, 7, 20, 220, 221, 300, 440 };
        var targets = new[] { 0, 1, 21, 22, 43, 100, 219, 220, 221, 222, 439, 440 };

        foreach (var center in centers)
        {
            foreach (var target in targets)
            {
                // Act
                var offset = HexOffsets.Between(center, target, side);

                // Assert
                Assert.Equal(target, HexOffsets.Apply(center, offset, side, size));
            }
        }
    }

    [Fact]
    public void Offsets_round_down_like_python_when_the_target_column_is_to_the_right()
    {
        // Column 1 to column 3 is two columns right: a truncating division would give (0, 0, -2) instead.
        var offset = HexOffsets.Between(7, 21, Height);

        Assert.Equal(new HexOffset(0, -1, -1), offset);
        Assert.Equal(21, HexOffsets.Apply(7, offset, Height, Width * Height));
    }

    [Fact]
    public void Offset_that_leaves_the_board_gives_minus_one()
    {
        Assert.Equal(-1, HexOffsets.Apply(0, new HexOffset(-1, 0, 0), Height, Width * Height));
        Assert.Equal(-1, HexOffsets.Apply(6, new HexOffset(1, 0, 0), Height, Width * Height));
    }

    [Fact]
    public void Hex_sets_with_the_same_members_are_equal_and_share_a_hash()
    {
        var a = HexSet.Of(3, 1, 2);
        var b = HexSet.Of(new[] { 2, 3, 1, 1 });

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, HexSet.Of(1, 2));
        Assert.True(a.Contains(2));
        Assert.Equal(HexSet.Of(1, 2, 3, 9), a.Union(HexSet.Of(9)));
        Assert.Equal(HexSet.Of(1, 2), a.Intersect([1, 2, 7]));
    }

    [Fact]
    public void Minima_keeps_every_item_tied_for_the_lowest_score_in_order()
    {
        var result = SolverCollections.Minima(new[] { "bb", "a", "cc", "d" }, s => s.Length);

        Assert.Equal(["a", "d"], result);
        Assert.Empty(SolverCollections.Minima(Array.Empty<string>(), s => s.Length));
    }

    [Fact]
    public void Dijkstra_prefers_fewer_traps_over_a_shorter_path_and_leaves_unreachable_hexes_at_999()
    {
        // 0 -> 1 steps on a trap; 0 -> 2 -> 1 avoids it with two steps. Hex 3 has no way in.
        var graph = new List<(int Neighbor, int Traps, int Distance)>[]
        {
            [(1, 1, 1), (2, 0, 1)],
            [],
            [(1, 0, 1)],
            [],
        };

        var scores = SolverCollections.Dijkstra(0, graph);

        Assert.Equal((0, 2), scores[1]);
        Assert.Equal((0, 1), scores[2]);
        Assert.Equal((999, 999), scores[3]);
    }

    [Theory]
    [InlineData(MonsterRule.Frosthaven)]
    [InlineData(MonsterRule.Gloomhaven)]
    [InlineData(MonsterRule.JawsOfTheLion)]
    public void Ranged_monster_with_a_character_in_clear_range_attacks_without_moving(MonsterRule rule)
    {
        // Same column: monster on row 0, character on row 3, range 3.
        var situation = Situation(Action(move: 2, range: 3), new() { [14] = 'A', [17] = 'C' }, rule);

        var moves = MonsterSolver.Solve(situation);

        var move = Assert.Single(moves);
        Assert.Equal(17, move.Focus);
        Assert.Equal(14, move.AttackLocation);
        Assert.Equal([14], move.Destinations);
        Assert.Equal(HexSet.Of(17), move.Targets);
    }

    [Fact]
    public void Monster_with_nobody_to_attack_stays_put_and_names_no_focus()
    {
        var situation = Situation(Action(move: 3), new() { [14] = 'A' });

        var move = Assert.Single(MonsterSolver.Solve(situation));

        Assert.Equal(-1, move.Focus);
        Assert.Equal(-1, move.AttackLocation);
        Assert.Equal([14], move.Destinations);
        Assert.Empty(move.Targets);
    }

    [Fact]
    public void Monster_that_cannot_reach_its_target_moves_toward_it_and_lists_no_targets()
    {
        // Melee monster with move 2, character 5 hexes away in the same column: it ends 2 hexes closer and attacks nobody yet.
        var situation = Situation(Action(move: 2), new() { [14] = 'A', [19] = 'C' });

        var move = Assert.Single(MonsterSolver.Solve(situation));

        Assert.Equal(19, move.Focus);
        Assert.Equal(18, move.AttackLocation);
        Assert.Equal([16], move.Destinations);
        Assert.Empty(move.Targets);
    }

    [Fact]
    public void Situation_without_an_acting_monster_is_rejected()
    {
        var situation = Situation(Action(move: 2), new() { [17] = 'C' });

        Assert.Throws<ArgumentException>(() => MonsterSolver.Solve(situation));
    }

    [Fact]
    public void Muddled_ranged_monster_is_not_susceptible_to_disadvantage_and_melee_never_is()
    {
        Assert.True(Action(range: 3).IsSusceptibleToDisadvantage);
        Assert.False((Action(range: 3) with { Muddled = true }).IsSusceptibleToDisadvantage);
        Assert.False(Action().IsSusceptibleToDisadvantage);
    }
}
