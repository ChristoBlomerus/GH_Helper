using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>What each hex of a <c>map</c> line is to the solver and the advisor.</summary>
public sealed class BoardGridTests
{
    private static char ContentOf(int flags, params string[] props)
    {
        var listed = string.Join(",", props.Select(kind => $"[1,0,\"{kind}\"]"));
        var line = $"{{\"v\":1,\"kind\":\"map\",\"round\":1,\"width\":3,\"height\":1,\"houseRules\":\"\",\"hexes\":[[0,0,9,0,-1],[1,0,{flags},0,-1],[2,0,9,0,-1]],\"props\":[{listed}]}}";
        var grid = BoardGrid.From(BoardMap.From(JournalReader.Read([line]).Events.Single()), []);
        return grid.ContentAt(grid.HexOf(1, 0));
    }

    // 11 is walkable and blocked: what the game makes of a hex when it places an obstacle during play.
    [Theory]
    [InlineData(11)]
    [InlineData(9)] // For a moment after a room is revealed the blocked bit is missing, and only the prop tells.
    [InlineData(8)] // An obstacle the map started with is not walkable at all.
    public void A_hex_with_an_obstacle_prop_is_an_obstacle(int flags) =>
        Assert.Equal(BoardGrid.Obstacle, ContentOf(flags, "Obstacle"));

    [Fact]
    public void A_walkable_hex_the_game_has_blocked_is_an_obstacle_without_a_prop() =>
        Assert.Equal(BoardGrid.Obstacle, ContentOf(11)); // The further hexes of scenery that covers more than one.

    [Fact]
    public void A_hex_that_cannot_be_walked_on_and_holds_no_obstacle_is_a_wall() =>
        Assert.Equal(BoardGrid.Wall, ContentOf(8));

    [Theory]
    [InlineData(7, BoardGrid.Wall)] // A closed door is blocked too.
    [InlineData(15, BoardGrid.Floor)]
    [InlineData(13, BoardGrid.Floor)]
    public void A_door_is_a_wall_until_it_is_open(int flags, char expected) =>
        Assert.Equal(expected, ContentOf(flags, "Door"));

    [Theory]
    [InlineData(9, "Trap", BoardGrid.Trap)]
    [InlineData(9, "TerrainThorns", BoardGrid.Hazard)]
    [InlineData(41, "TerrainRubble", BoardGrid.Difficult)]
    public void Other_terrain_is_read_as_before(int flags, string prop, char expected) =>
        Assert.Equal(expected, ContentOf(flags, prop));
}
