namespace GhCoach.Contracts.Tests;

/// <summary>When a map line is worth writing: the first one, a changed map, or a new scenario (the round number went back).</summary>
public sealed class MapChangeTrackerTests
{
    private static string Map(int round, string hexes = "[[1,1,1,0,-1]]") =>
        "{\"v\":1,\"kind\":\"map\",\"round\":" + round + ",\"width\":4,\"height\":3,\"houseRules\":\"None\",\"hexes\":" + hexes + ",\"props\":[]}";

    [Fact]
    public void Writes_the_first_map()
    {
        Assert.True(new MapChangeTracker().ShouldWrite(Map(1), 1));
    }

    [Fact]
    public void Skips_the_same_map_in_later_rounds()
    {
        var tracker = new MapChangeTracker();
        tracker.ShouldWrite(Map(1), 1);

        Assert.False(tracker.ShouldWrite(Map(1), 1));
        Assert.False(tracker.ShouldWrite(Map(2), 2)); // only the round differs
        Assert.False(tracker.ShouldWrite(Map(5), 5));
    }

    [Fact]
    public void Writes_again_when_the_map_changes()
    {
        var tracker = new MapChangeTracker();
        tracker.ShouldWrite(Map(1), 1);

        Assert.True(tracker.ShouldWrite(Map(2, "[[1,1,1,0,-1],[2,1,1,0,-1]]"), 2)); // a room was revealed
        Assert.False(tracker.ShouldWrite(Map(3, "[[1,1,1,0,-1],[2,1,1,0,-1]]"), 3));
    }

    [Fact]
    public void Writes_again_when_the_scenario_restarts_on_the_same_map()
    {
        var tracker = new MapChangeTracker();
        tracker.ShouldWrite(Map(1), 1);
        tracker.ShouldWrite(Map(5), 5); // five rounds with an unchanged map

        Assert.True(tracker.ShouldWrite(Map(1), 1)); // the round went back: a new scenario needs its own map line
        Assert.False(tracker.ShouldWrite(Map(2), 2));
    }

    [Fact]
    public void Treats_a_line_without_a_width_as_a_change_instead_of_failing()
    {
        var tracker = new MapChangeTracker();

        Assert.True(tracker.ShouldWrite("not a map", 1));
        Assert.True(tracker.ShouldWrite("something else", 2));
        Assert.False(tracker.ShouldWrite("something else", 3));
    }
}
