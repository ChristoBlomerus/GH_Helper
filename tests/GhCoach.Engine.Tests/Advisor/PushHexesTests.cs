using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Where a push or a pull can end (docs/phase-3-plan.md §3j, C2), as the game's GetPushTiles and GetPullTiles have it.</summary>
public sealed class PushHexesTests
{
    private const int TrapHurt = 8;

    private static readonly ForcedMove PushOne = new(1, Pulls: false);
    private static readonly ForcedMove PushTwo = new(2, Pulls: false);
    private static readonly ForcedMove PushThree = new(3, Pulls: false);

    /// <summary>The ends, as tiles, of the second figure moved by the first.</summary>
    private static (int X, int Y)[] Ends(TurnState state, ForcedMove move, bool flies = false) =>
        BoardSketch.Tiles(state, PushHexes.Of(WithTraps(state, flies), 1, state.ActorHex, move).Select(end => end.Hex));

    private static TurnState WithTraps(TurnState state, bool flies = false) => state.WithGround(new GroundRules(_ => flies, TrapHurt, 0));

    private static BoardFigure Pusher(int x = 0, int y = 0) => BoardSketch.Player("KnightID", x, y);

    private static BoardFigure Ooze(int x, int y = 0) => BoardSketch.Monster("OozeID", x, y);

    [Fact]
    public void Each_step_of_a_push_is_farther_from_the_pusher()
    {
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), Ooze(1));

        Assert.Equal([(2, 0), (3, 0)], Ends(state, PushTwo));
    }

    [Fact]
    public void Each_step_of_a_pull_is_nearer_and_never_onto_the_one_who_pulls()
    {
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), Ooze(3));

        Assert.Equal([(1, 0), (2, 0)], Ends(state, new ForcedMove(3, Pulls: true)));
    }

    [Fact]
    public void A_push_passes_its_own_side_but_does_not_end_on_it()
    {
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), Ooze(1), Ooze(2));

        Assert.Equal([(3, 0)], Ends(state, PushTwo));
    }

    [Theory]
    [InlineData("party")]
    [InlineData("neutral")]
    [InlineData("enemy2")]
    public void A_push_does_not_pass_a_figure_of_another_side(string side)
    {
        var other = side == "party" ? BoardSketch.Summon("WolfID", 2) : BoardSketch.Monster("ImpID", 2, faction: side);
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), Ooze(1), other);

        Assert.Empty(Ends(state, PushThree));
    }

    [Theory]
    [InlineData("..#...")]
    [InlineData("..+11.")]
    public void A_wall_or_a_closed_door_stops_a_push(string row)
    {
        var state = BoardSketch.State(BoardSketch.Map(row), Pusher(), Ooze(1));

        Assert.Empty(Ends(state, PushThree, flies: true));
    }

    [Fact]
    public void An_obstacle_stops_a_push_unless_the_figure_flies()
    {
        var state = BoardSketch.State(BoardSketch.Map("..O..."), Pusher(), Ooze(1));

        Assert.Empty(Ends(state, PushTwo));
        Assert.Equal([(2, 0), (3, 0)], Ends(state, PushTwo, flies: true));
    }

    [Fact]
    public void Of_two_ways_to_a_hex_the_one_with_more_trap_damage_is_taken()
    {
        // From (1,1) a push of 2 reaches (3,0) through (2,0) or through (2,1); (2,0) has a trap.
        var state = BoardSketch.State(BoardSketch.Map("..T..", ".....", "....."), Pusher(0, 1), Ooze(1, 1));

        var end = Assert.Single(PushHexes.Of(WithTraps(state), 1, state.ActorHex, PushTwo), end => end.Hex == state.Board.HexOf(3, 0));

        Assert.Equal([(2, 0), (3, 0)], end.Way.Select(state.Board.TileOf));
    }

    [Fact]
    public void An_immovable_monster_is_not_moved()
    {
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), BoardSketch.Monster("OozeID", 1, conditions: "Immovable"));

        Assert.Empty(Ends(state, PushOne));
    }

    [Fact]
    public void A_monster_immune_to_push_is_not_pushed_but_is_pulled()
    {
        var immune = new ConditionRules((_, condition) => condition == "Push", _ => false, 20);
        var state = BoardSketch.State(BoardSketch.Map("......"), Pusher(), Ooze(2)).WithConditionRules(immune);

        Assert.Empty(Ends(state, PushOne));
        Assert.Equal([(1, 0)], Ends(state, new ForcedMove(1, Pulls: true)));
    }
}

/// <summary>
/// The pushes and pulls your side made in the saved journals, each read from the board before and after it, against where the advisor says
/// they can end (docs/phase-3-plan.md §3j, C2). The journals don't say how far anything moved. Skipped without GHCOACH_JOURNAL_DIR.
/// </summary>
public sealed class PushHexesRealTests(ITestOutputHelper output)
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    private static readonly string[] Forced = ["SEventAbilityPush", "SEventAbilityPull"];

    [Fact]
    public void Every_push_and_pull_your_side_made_ends_where_the_advisor_allows()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var (pushes, checkedMoves) = (0, 0);
        var misses = new List<string>();
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events.ToList();
            for (var at = 0; at < events.Count; at++)
            {
                if (YourPush(events, at) is not { } push)
                    continue;
                pushes++;
                foreach (var (line, hit) in Checked(push, $"{Path.GetFileName(journal)} line {at}"))
                {
                    output.WriteLine(line);
                    checkedMoves++;
                    if (!hit)
                        misses.Add(line);
                }
            }
        }

        output.WriteLine($"{pushes} pushes and pulls by your side on journals with board snapshots");
        Assert.SkipWhen(checkedMoves == 0, $"None of the saved journals has a push or pull by your side that moved a monster ({pushes} by your side moved none).");
        output.WriteLine($"{checkedMoves} monsters moved by your pushes and pulls; {misses.Count} not where the advisor allows");
        Assert.True(misses.Count == 0, string.Join(Environment.NewLine, misses));
    }

    /// <summary>A push or pull by your side: the board before it with the one who makes it, and the first board after it.</summary>
    private sealed record Push(string Actor, ForcedMove Move, TurnState State, LiveBoard After);

    /// <summary>
    /// The push or pull of yours that starts at <paramref name="start"/>; null for any other line, a monster's, or one the journal doesn't
    /// have a map line and a board before and after for.
    /// </summary>
    private static Push? YourPush(IReadOnlyList<JournalEvent> events, int start)
    {
        var entry = events[start];
        if (!Forced.Contains(entry.Type) || entry.Str("AbilitySubType") != "AbilityStart" || entry.Str("ActorClassID") is not { } actor)
            return null;
        var before = Enumerable.Range(0, start).Reverse().FirstOrDefault(index => events[index].Kind == JournalKind.Live, -1);
        var ended = Enumerable.Range(start, events.Count - start)
            .FirstOrDefault(index => events[index].Type == entry.Type && events[index].Str("ActorClassID") == actor && events[index].Str("AbilitySubType") == "AbilityEnded", -1);
        var after = ended < 0 ? -1 : Enumerable.Range(ended, events.Count - ended).FirstOrDefault(index => events[index].Kind == JournalKind.Live, -1);
        var drawn = events.Take(start).LastOrDefault(line => line.Kind == JournalKind.Map);
        if (before < 0 || after < 0 || drawn is null)
            return null;

        var board = LiveBoard.From(events[before]);
        var pusher = board.Figures.ToList().FindIndex(figure => figure.ClassId == actor && figure.Role != FigureRole.Monster);
        return pusher < 0
            ? null
            : new Push(
                actor,
                new ForcedMove(entry.Int("Strength"), entry.Type == "SEventAbilityPull"),
                TurnState.For(BoardMap.From(drawn), board, pusher),
                LiveBoard.From(events[after]));
    }

    /// <summary>
    /// The monsters that are on another tile on <paramref name="after"/>: each by its game id, or, on journals written before the plugin
    /// sent it, by its class where only one monster of the class moved.
    /// </summary>
    private static IEnumerable<(int Index, BoardFigure Now)> Moved(LiveBoard before, LiveBoard after)
    {
        var was = before.Figures.Select((figure, index) => (Figure: figure, Index: index)).Where(one => one.Figure.Role == FigureRole.Monster).ToList();
        var now = after.Figures.Where(figure => figure.Role == FigureRole.Monster).ToList();
        if (was.All(one => one.Figure.Guid.Length > 0))
        {
            var later = now.ToDictionary(figure => figure.Guid);
            return was.Where(one => later.TryGetValue(one.Figure.Guid, out var there) && (there.X, there.Y) != (one.Figure.X, one.Figure.Y))
                .Select(one => (one.Index, later[one.Figure.Guid]));
        }

        return was.GroupBy(one => one.Figure.ClassId).SelectMany(group =>
        {
            var left = group.Where(one => !now.Any(there => there.ClassId == group.Key && (there.X, there.Y) == (one.Figure.X, one.Figure.Y))).ToList();
            var arrived = now.Where(there => there.ClassId == group.Key && !group.Any(one => (one.Figure.X, one.Figure.Y) == (there.X, there.Y))).ToList();
            return left.Count == 1 && arrived.Count == 1 ? [(left[0].Index, arrived[0])] : Enumerable.Empty<(int, BoardFigure)>();
        });
    }

    /// <summary>Each monster the push moved, in words, and whether the advisor allows where it went.</summary>
    private static IEnumerable<(string Line, bool Allowed)> Checked(Push push, string where)
    {
        var (state, move) = (push.State, push.Move);
        var pusher = state.Actor;
        foreach (var (index, now) in Moved(state.Live, push.After))
        {
            var monster = state.Live.Figures[index];
            var ends = BoardSketch.Tiles(state, PushHexes.Of(state, index, state.ActorHex, move).Select(end => end.Hex));
            yield return (
                $"{where}: {push.Actor} at ({pusher.X},{pusher.Y}) {(move.Pulls ? "pulls" : "pushes")} {move.Distance} "
                    + $"the {monster.ClassId} at ({monster.X},{monster.Y}) to ({now.X},{now.Y}); allowed {string.Join(' ', ends)}",
                ends.Contains((now.X, now.Y)));
        }
    }
}
