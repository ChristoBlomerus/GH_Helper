using System.Text.Json;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What traps and hazardous terrain do to a monster that enters their hex (docs/phase-3-plan.md §3j, C3).</summary>
public sealed class GroundRulesTests
{
    private static readonly GroundRules Level6 = new(_ => false, TrapDamage: 8, HazardDamage: 4);

    /// <summary>A made-up export with a monster that flies at level 1 and not at level 0, and the level table.</summary>
    private static RulesDatabase Rules() => ExportLoader.Load(
        new InMemoryExportSource(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Campaign/Headquarters/Headquarters.yml"] = Samples.Headquarters,
            ["Campaign/Enemy/Sentry.yml"] = Samples.MonsterNormal,
        }),
        RulesetSelection.For(GameMode.Campaign));

    /// <summary>An Ooze on (1,0), with a trap on (2,0), hot coals on (3,0) and floor on (4,0).</summary>
    private static TurnState Board(GroundRules ground, BoardMap? map = null) =>
        BoardSketch.State(map ?? BoardSketch.Map("..TH."), BoardSketch.Player("KnightID", 0), BoardSketch.Monster("OozeID", 1)).WithGround(ground);

    private static GroundHit? Entering(TurnState state, int x) => state.GroundAt(1, state.Board.HexOf(x, 0));

    private static JournalEvent Snapshot(int? level) =>
        new(JournalKind.Snapshot, null, "StartTurn", 1, default(JsonElement)) { ScenarioLevel = level };

    [Fact]
    public void At_level_6_a_trap_does_8_and_hazardous_terrain_4()
    {
        var ground = GroundRules.From(Rules(), 6);

        Assert.Equal((8, 4), (ground.TrapDamage, ground.HazardDamage));
    }

    [Fact]
    public void A_monster_flies_when_its_stats_at_its_level_say_so()
    {
        var ground = GroundRules.From(Rules(), 1);
        var sentry = BoardSketch.Monster("SentryID", 0);

        Assert.True(ground.Flies(sentry));
        Assert.False(ground.Flies(sentry with { Level = 0 }));
        Assert.False(ground.Flies(BoardSketch.Monster("UnknownID", 0)));
    }

    [Fact]
    public void The_scenario_level_is_the_last_snapshots_before_the_moment()
    {
        var board = new LiveBoard(1, "ActionSelection", [BoardSketch.Monster("OozeID", 1) with { Level = 3 }]);

        Assert.Equal(6, GroundRules.LevelOf([Snapshot(5), Snapshot(6), Snapshot(null)], board));
    }

    [Fact]
    public void Without_a_snapshot_that_says_it_the_scenario_level_is_the_monsters()
    {
        var board = new LiveBoard(1, "ActionSelection", [BoardSketch.Player("KnightID", 0), BoardSketch.Monster("OozeID", 1) with { Level = 3 }]);

        Assert.Equal(3, GroundRules.LevelOf([Snapshot(null)], board));
        Assert.Equal(0, GroundRules.LevelOf([], new LiveBoard(1, "ActionSelection", [BoardSketch.Player("KnightID", 0)])));
    }

    [Fact]
    public void A_trap_does_the_levels_damage_and_hazardous_terrain_its_own()
    {
        var state = Board(Level6);

        Assert.Equal((8, true), (Entering(state, 2)!.Damage, Entering(state, 2)!.IsTrap));
        Assert.Equal((4, false), (Entering(state, 3)!.Damage, Entering(state, 3)!.IsTrap));
        Assert.Null(Entering(state, 4));
    }

    [Fact]
    public void A_flyer_sets_off_neither()
    {
        var state = Board(Level6 with { Flies = _ => true });

        Assert.Null(Entering(state, 2));
        Assert.Null(Entering(state, 3));
    }

    [Fact]
    public void A_trap_gone_off_is_used_up_and_hazardous_terrain_stays()
    {
        var state = Board(Level6);
        var sprung = state.WithSprung([state.Board.HexOf(2, 0), state.Board.HexOf(3, 0)]);

        Assert.Null(Entering(sprung, 2));
        Assert.Equal(4, Entering(sprung, 3)!.Damage);
        Assert.Equal(8, Entering(state, 2)!.Damage);
    }

    [Fact]
    public void What_the_map_says_a_trap_does_replaces_the_levels_damage()
    {
        var map = BoardSketch.Map("..TH.") with { Traps = [new BoardTrap(2, 0, 3, ["Immobilize"], 1)] };

        var hit = Entering(Board(Level6, map), 2)!;

        Assert.Equal((3, 1), (hit.Damage, hit.AdjacentRange));
        Assert.Equal(["Immobilize"], hit.Conditions);
    }

    [Fact]
    public void A_push_takes_the_way_through_the_trap_and_not_through_one_used_up()
    {
        // From (1,1) a push of 2 reaches (3,0) through (2,0) or through (2,1); (2,0) has a trap.
        var state = BoardSketch.State(BoardSketch.Map("..T..", ".....", "....."), BoardSketch.Player("KnightID", 0, 1), BoardSketch.Monster("OozeID", 1, 1))
            .WithGround(Level6);
        var trap = state.Board.HexOf(2, 0);
        var end = state.Board.HexOf(3, 0);

        var way = PushHexes.Of(state, 1, state.ActorHex, new ForcedMove(2, false)).Single(push => push.Hex == end).Way;
        var sprung = state.WithSprung([trap]);
        var next = PushHexes.Of(sprung, 1, sprung.ActorHex, new ForcedMove(2, false)).Single(push => push.Hex == end).Way;

        Assert.Contains(trap, way);
        Assert.Equal(0, next.Sum(hex => sprung.GroundAt(1, hex)?.Damage ?? 0));
    }
}

/// <summary>
/// The real export's table, and the traps that sprang in the saved journals against the damage the advisor would give them
/// (docs/phase-3-plan.md §3j, C3). Skipped without GHCOACH_EXPORT_DIR, and the journals' part without GHCOACH_JOURNAL_DIR too.
/// </summary>
public sealed class GroundRulesRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    [Fact]
    public void At_level_6_both_modes_give_a_trap_8_and_hazardous_terrain_4()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        foreach (var rules in new[] { fixture.Database!, fixture.Guildmaster! })
            Assert.Equal((8, 4), (rules.GroundDamage.TrapAt(6), rules.GroundDamage.HazardAt(6)));
    }

    [Fact]
    public void Every_trap_the_journals_record_that_nobody_placed_did_the_levels_damage()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(
            fixture.Database is null || string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory),
            $"Set {RealExportFixture.Variable} and {JournalVariable} to run this test.");

        var (levelTraps, placed) = (0, 0);
        var misses = new List<string>();
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            for (var at = 0; at < events.Length; at++)
            {
                var entry = events[at];
                if (entry.Type != "SEventObjectPropTrap" || entry.Str("ObjectPropSubType") != "Activated")
                    continue;
                var before = events.Take(at).ToList();
                var level = GroundRules.LevelOf(before, LiveBoard.From(before.Last(line => line.Kind == JournalKind.Live)));
                var table = GroundRules.From(fixture.Database!, level).TrapDamage;
                var line = $"{Path.GetFileName(journal)} line {at}: level {level}, {entry.Int("Damage")} damage";
                if (entry.Str("OwnerGuid") is { Length: > 0 })
                {
                    output.WriteLine($"{line}, from a trap somebody placed, which has its own damage");
                    placed++;
                    continue;
                }

                output.WriteLine($"{line}, the table says {table}");
                levelTraps++;
                if (entry.Int("Damage") != table)
                    misses.Add(line);
            }
        }

        output.WriteLine($"{levelTraps} traps nobody placed sprang; {placed} more were somebody's own");
        Assert.SkipWhen(levelTraps == 0, "No saved journal has a trap that nobody placed going off.");
        Assert.True(misses.Count == 0, string.Join(Environment.NewLine, misses));
    }
}
