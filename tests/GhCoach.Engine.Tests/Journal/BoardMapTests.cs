using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>Reading the plugin's <c>map</c> line (docs/journal-format.md §4a): the revealed hexes, the props that change movement, and the loot left.</summary>
public sealed class BoardMapTests
{
    private static BoardMap Read(string body) =>
        BoardMap.From(JournalReader.Read([$"{{\"v\":1,\"kind\":\"map\",\"round\":3,\"width\":17,\"height\":18,\"houseRules\":\"FrosthavenLOS\",{body}}}"]).Events.Single());

    [Fact]
    public void Reads_the_hexes_the_props_and_the_loot_apart()
    {
        var map = Read("\"hexes\":[[2,11,9,0,-1]],\"props\":[[4,9,\"Door\"]],\"loot\":[[2,11,\"MoneyToken\"],[2,11,\"Chest\"],[5,6,\"GoalChest\"]]");

        Assert.Equal((17, 18, true), (map.Width, map.Height, map.UsesFrosthavenSight));
        Assert.Equal(new BoardHex(2, 11, 9, 0, -1), Assert.Single(map.Hexes));
        Assert.Equal(new BoardProp(4, 9, "Door"), Assert.Single(map.Props));
        Assert.Equal([new BoardProp(2, 11, "MoneyToken"), new BoardProp(2, 11, "Chest"), new BoardProp(5, 6, "GoalChest")], map.Loot);
    }

    [Fact]
    public void A_line_written_before_the_plugin_sent_loot_has_none()
    {
        var map = Read("\"hexes\":[],\"props\":[]");

        Assert.Empty(map.Loot);
    }

    [Fact]
    public void Skips_a_loot_entry_that_is_too_short_or_has_no_kind()
    {
        var map = Read("\"hexes\":[],\"props\":[],\"loot\":[[1,1],[1,2,3],\"MoneyToken\",[3,3,\"Chest\"]]");

        Assert.Equal([new BoardProp(3, 3, "Chest")], map.Loot);
    }

    [Fact]
    public void A_loot_field_of_the_wrong_kind_gives_none_instead_of_failing()
    {
        Assert.Empty(Read("\"hexes\":[],\"props\":[],\"loot\":\"soon\"").Loot);
    }

    [Fact]
    public void Reads_what_each_trap_does()
    {
        var map = Read("\"hexes\":[],\"props\":[[4,5,\"Trap\"]],\"traps\":[[4,5,8,[\"Stun\",\"Poison\"],1]]");

        var trap = Assert.Single(map.Traps);
        Assert.Equal((4, 5, 8, 1), (trap.X, trap.Y, trap.Damage, trap.AdjacentRange));
        Assert.Equal(["Stun", "Poison"], trap.Conditions);
    }

    [Fact]
    public void A_line_written_before_the_plugin_sent_traps_has_none()
    {
        Assert.Empty(Read("\"hexes\":[],\"props\":[[4,5,\"Trap\"]]").Traps);
    }

    [Fact]
    public void Skips_a_trap_entry_of_the_wrong_shape()
    {
        var map = Read("\"hexes\":[],\"props\":[],\"traps\":[[1,1,8,[]],[1,2,\"8\",[],0],[1,3,8,\"Stun\",0],[3,3,4,[1,\"Wound\"],0]]");

        var trap = Assert.Single(map.Traps);
        Assert.Equal((3, 3, 4), (trap.X, trap.Y, trap.Damage));
        Assert.Equal(["Wound"], trap.Conditions);
    }

    [Fact]
    public void The_same_board_ignores_the_loot_but_not_a_hex_or_a_prop()
    {
        var before = Read("\"hexes\":[[2,11,9,0,-1]],\"props\":[[4,9,\"Door\"]],\"loot\":[[2,11,\"MoneyToken\"]]");

        Assert.True(before.SameBoardAs(Read("\"hexes\":[[2,11,9,0,-1]],\"props\":[[4,9,\"Door\"]],\"loot\":[]")));
        Assert.False(before.SameBoardAs(Read("\"hexes\":[[2,11,9,0,-1],[3,11,9,0,-1]],\"props\":[[4,9,\"Door\"]],\"loot\":[]")));
        Assert.False(before.SameBoardAs(Read("\"hexes\":[[2,11,9,0,-1]],\"props\":[],\"loot\":[[2,11,\"MoneyToken\"]]")));
        Assert.False(before.SameBoardAs(Read("\"hexes\":[[2,11,25,0,-1]],\"props\":[[4,9,\"Door\"]],\"loot\":[[2,11,\"MoneyToken\"]]")));
    }
}
