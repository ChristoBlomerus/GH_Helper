using System.Text.Json;

namespace GhCoach.Contracts.Tests;

/// <summary>
/// The map line gives the monster-AI port what the game's own line-of-sight and pathing read: which hexes exist, which map tile each
/// belongs to, what is walkable, doors and their state, and the props that matter to movement. Only revealed hexes are written.
/// The fakes copy the member names found in the decompile (<c>CTile</c>, <c>CNode</c>, <c>CMap</c>, <c>CObjectProp</c>).
/// </summary>
public sealed class MapSnapshotTests
{
    private const string Secret = "SECRET-VALUE";

    public sealed class FMap
    {
        public bool Revealed { get; set; }
        public string MapGuid { get; set; } = Secret;
    }

    public enum FPropType { Tile, Door, Trap, Obstacle, TerrainWater, GenericProp, Chest, GoalChest, MoneyToken, CarryableQuestItem, Resource, MonsterGrave }

    public sealed class FProp
    {
        public FPropType ObjectType { get; set; }
        public string PropGuid { get; set; } = Secret;
    }

    public sealed class FTile
    {
        public FMap? m_HexMap;
        public FMap? m_Hex2Map;
        public List<FProp> m_Props = [];
    }

    public sealed class FNode
    {
        public bool Walkable { get; set; } = true;
        public bool Blocked { get; set; }
        public bool IsBridge { get; set; }
        public bool IsBridgeOpen { get; set; }
        public bool HasHealth { get; set; }
        public bool IsDifficultTerrain { get; set; }
    }

    public sealed class FPathFinder
    {
        public FNode[,] Nodes { get; set; } = new FNode[0, 0];
    }

    private static readonly FMap Room1 = new() { Revealed = true };
    private static readonly FMap Room2 = new() { Revealed = true };
    private static readonly FMap Hidden = new() { Revealed = false };

    private static (FTile?[,] Tiles, FPathFinder Nodes) Grid(int width, int height)
    {
        var tiles = new FTile?[width, height];
        var nodes = new FNode[width, height];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
                nodes[x, y] = new FNode();
        }
        return (tiles, new FPathFinder { Nodes = nodes });
    }

    private static bool? Reveal(FTile?[,] tiles, int x, int y)
    {
        var tile = tiles[x, y];
        if (tile?.m_HexMap == null && tile?.m_Hex2Map == null)
            return null;
        return tile!.m_HexMap?.Revealed == true || tile.m_Hex2Map?.Revealed == true;
    }

    private static JsonElement Run(FTile?[,] tiles, FPathFinder nodes, string houseRules = "None", int round = 3, Func<int, int, bool?>? reveal = null)
    {
        var json = MapSnapshot.ToJson(tiles, nodes, houseRules, round, reveal ?? ((x, y) => Reveal(tiles, x, y)));
        Assert.NotNull(json);
        return JsonDocument.Parse(json!).RootElement;
    }

    private static int[][] Hexes(JsonElement root) =>
        root.GetProperty("hexes").EnumerateArray().Select(h => h.EnumerateArray().Select(v => v.GetInt32()).ToArray()).ToArray();

    [Fact]
    public void Writes_the_header_and_only_the_revealed_hexes_with_their_coordinates()
    {
        var (tiles, nodes) = Grid(4, 3);
        tiles[1, 0] = new FTile { m_HexMap = Room1 };
        tiles[2, 1] = new FTile { m_HexMap = Room1 };
        tiles[3, 2] = new FTile { m_HexMap = Hidden }; // a room the player hasn't opened

        var root = Run(tiles, nodes, houseRules: "FrosthavenLOS", round: 5);

        Assert.Equal((1, "map", 5, 4, 3, "FrosthavenLOS"), (
            root.GetProperty("v").GetInt32(), root.GetProperty("kind").GetString(), root.GetProperty("round").GetInt32(),
            root.GetProperty("width").GetInt32(), root.GetProperty("height").GetInt32(), root.GetProperty("houseRules").GetString()));
        Assert.Equal([[1, 0], [2, 1]], Hexes(root).Select(h => new[] { h[0], h[1] }));
    }

    [Fact]
    public void Packs_what_the_game_reads_for_line_of_sight_and_pathing_into_flags()
    {
        var (tiles, nodes) = Grid(6, 1);
        for (var x = 0; x < 6; x++)
            tiles[x, 0] = new FTile { m_HexMap = Room1 };
        nodes.Nodes[0, 0] = new FNode(); // plain floor
        nodes.Nodes[1, 0] = new FNode { Walkable = false };
        nodes.Nodes[2, 0] = new FNode { Blocked = true };
        nodes.Nodes[3, 0] = new FNode { IsBridge = true };
        nodes.Nodes[4, 0] = new FNode { IsBridge = true, IsBridgeOpen = true };
        nodes.Nodes[5, 0] = new FNode { HasHealth = true, IsDifficultTerrain = true };

        var flags = Hexes(Run(tiles, nodes)).Select(h => h[2]).ToArray();

        // 1 walkable, 2 blocked, 4 door, 8 door open, 16 has health (destructible obstacle), 32 difficult terrain
        Assert.Equal([1, 0, 1 | 2, 1 | 4, 1 | 4 | 8, 1 | 16 | 32], flags);
    }

    [Fact]
    public void Numbers_the_map_tiles_per_line_and_keeps_a_door_between_two_of_them()
    {
        var (tiles, nodes) = Grid(3, 1);
        tiles[0, 0] = new FTile { m_HexMap = Room1 };
        tiles[1, 0] = new FTile { m_HexMap = Room1, m_Hex2Map = Room2 }; // a door joins two rooms
        tiles[2, 0] = new FTile { m_HexMap = Room2 };

        var hexes = Hexes(Run(tiles, nodes));

        Assert.Equal(hexes[0][3], hexes[1][3]); // same room as the door's first map
        Assert.Equal(hexes[2][3], hexes[1][4]); // the door's second map is the next room
        Assert.NotEqual(hexes[0][3], hexes[2][3]);
        Assert.Equal(-1, hexes[0][4]); // no second map
    }

    [Fact]
    public void Writes_only_the_props_that_matter_to_movement_with_their_hex()
    {
        var (tiles, nodes) = Grid(2, 1);
        tiles[0, 0] = new FTile
        {
            m_HexMap = Room1,
            m_Props = [new FProp { ObjectType = FPropType.Trap }, new FProp { ObjectType = FPropType.Tile }, new FProp { ObjectType = FPropType.Chest }],
        };
        tiles[1, 0] = new FTile { m_HexMap = Room1, m_Props = [new FProp { ObjectType = FPropType.Obstacle }, new FProp { ObjectType = FPropType.TerrainWater }] };

        var props = Run(tiles, nodes).GetProperty("props").EnumerateArray().Select(p => (p[0].GetInt32(), p[1].GetInt32(), p[2].GetString())).ToArray();

        Assert.Equal([(0, 0, "Trap"), (1, 0, "Obstacle"), (1, 0, "TerrainWater")], props);
    }

    private static (int X, int Y, string? Kind)[] Loot(JsonElement root) =>
        root.GetProperty("loot").EnumerateArray().Select(p => (p[0].GetInt32(), p[1].GetInt32(), p[2].GetString())).ToArray();

    [Fact]
    public void Lists_the_loot_still_on_the_board_with_its_hex_apart_from_the_props()
    {
        // The game takes a token off the tile's props when it is looted, so what is listed is what is left to pick up.
        var (tiles, nodes) = Grid(2, 1);
        tiles[0, 0] = new FTile
        {
            m_HexMap = Room1,
            m_Props = [new FProp { ObjectType = FPropType.MoneyToken }, new FProp { ObjectType = FPropType.Trap }, new FProp { ObjectType = FPropType.Chest }],
        };
        tiles[1, 0] = new FTile
        {
            m_HexMap = Room1,
            m_Props =
            [
                new FProp { ObjectType = FPropType.GoalChest }, new FProp { ObjectType = FPropType.CarryableQuestItem },
                new FProp { ObjectType = FPropType.Resource }, new FProp { ObjectType = FPropType.GenericProp }, new FProp { ObjectType = FPropType.MonsterGrave },
            ],
        };

        var root = Run(tiles, nodes);

        Assert.Equal([(0, 0, "MoneyToken"), (0, 0, "Chest"), (1, 0, "GoalChest"), (1, 0, "CarryableQuestItem"), (1, 0, "Resource")], Loot(root));
        Assert.Equal(["Trap"], root.GetProperty("props").EnumerateArray().Select(p => p[2].GetString()));
    }

    [Fact]
    public void Withholds_props_and_loot_on_hexes_that_are_not_revealed()
    {
        var (tiles, nodes) = Grid(1, 1);
        tiles[0, 0] = new FTile { m_HexMap = Hidden, m_Props = [new FProp { ObjectType = FPropType.Trap }, new FProp { ObjectType = FPropType.Chest }] };

        var root = Run(tiles, nodes);

        Assert.Empty(Hexes(root));
        Assert.Equal(0, root.GetProperty("props").GetArrayLength());
        Assert.Empty(Loot(root));
    }

    [Fact]
    public void A_token_picked_up_changes_the_line_so_the_tracker_writes_it_again()
    {
        var (tiles, nodes) = Grid(1, 1);
        tiles[0, 0] = new FTile { m_HexMap = Room1, m_Props = [new FProp { ObjectType = FPropType.MoneyToken }] };
        var tracker = new MapChangeTracker();
        var before = MapSnapshot.ToJson(tiles, nodes, "None", 2, (_, _) => true)!;
        tiles[0, 0]!.m_Props.Clear();
        var after = MapSnapshot.ToJson(tiles, nodes, "None", 2, (_, _) => true)!;

        Assert.Equal((true, false, true), (tracker.ShouldWrite(before, 2), tracker.ShouldWrite(before, 2), tracker.ShouldWrite(after, 2)));
    }

    [Fact]
    public void Never_writes_guids_or_other_members_it_was_not_asked_for()
    {
        var (tiles, nodes) = Grid(1, 1);
        tiles[0, 0] = new FTile { m_HexMap = Room1, m_Props = [new FProp { ObjectType = FPropType.Trap }] };

        var json = MapSnapshot.ToJson(tiles, nodes, "None", 1, (x, y) => true)!;

        Assert.DoesNotContain(Secret, json);
    }

    [Fact]
    public void Treats_an_unknown_or_failing_reveal_check_as_hidden()
    {
        var (tiles, nodes) = Grid(3, 1);
        for (var x = 0; x < 3; x++)
            tiles[x, 0] = new FTile { m_HexMap = Room1 };

        var unknown = Run(tiles, nodes, reveal: (_, _) => null);
        var failing = Run(tiles, nodes, reveal: (x, _) => x == 1 ? throw new InvalidOperationException("no") : true);
        var missing = MapSnapshot.ToJson(tiles, nodes, "None", 1, null);

        Assert.Empty(Hexes(unknown));
        Assert.Equal([0, 2], Hexes(failing).Select(h => h[0]));
        Assert.Equal(0, JsonDocument.Parse(missing!).RootElement.GetProperty("hexes").GetArrayLength());
    }

    [Fact]
    public void Gives_nothing_without_the_map_or_the_pathfinder()
    {
        var (tiles, nodes) = Grid(1, 1);

        Assert.Null(MapSnapshot.ToJson(null, nodes, "None", 1, (_, _) => true));
        Assert.Null(MapSnapshot.ToJson(tiles, null, "None", 1, (_, _) => true));
    }

    [Fact]
    public void Skips_a_hex_whose_pathfinder_node_is_missing_instead_of_failing()
    {
        var (tiles, nodes) = Grid(2, 1);
        tiles[0, 0] = new FTile { m_HexMap = Room1 };
        tiles[1, 0] = new FTile { m_HexMap = Room1 };
        nodes.Nodes[1, 0] = null!;

        Assert.Equal([0], Hexes(Run(tiles, nodes)).Select(h => h[0]));
    }
}
