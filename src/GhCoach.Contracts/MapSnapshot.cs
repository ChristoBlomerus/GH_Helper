using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace GhCoach.Contracts;

/// <summary>
/// The map as the game's own line-of-sight and pathing code reads it (<c>ScenarioManager.Tiles</c> and <c>PathFinder.Nodes</c>), for the
/// monster-AI port (docs/phase-2-plan.md). Same whitelist rules as <see cref="LiveSnapshot"/>: only named members are read, never GUIDs,
/// and only <b>revealed</b> hexes are written (an unknown or failing reveal check counts as hidden), so the layout of rooms the player
/// hasn't opened never reaches the journal.
/// </summary>
/// <remarks>
/// Output: <c>{"v":1,"kind":"map","round":n,"width":w,"height":h,"houseRules":"…","hexes":[[x,y,flags,map,map2],…],"props":[[x,y,"Trap"],…],"loot":[[x,y,"MoneyToken"],…],"traps":[[x,y,damage,["Stun",…],adjacentRange],…]}</c>.
/// <c>flags</c> is a bit set: 1 walkable, 2 blocked, 4 door, 8 door open, 16 has health (a destructible obstacle), 32 difficult terrain.
/// <c>map</c> and <c>map2</c> number the map tiles (rooms) the hex belongs to, in order of first appearance on this line only; a door hex
/// belongs to two, otherwise <c>map2</c> is -1. Coordinates are the tile's array index, the same as <c>tile</c> in the live line.
/// </remarks>
public static class MapSnapshot
{
    public const int Walkable = 1;
    public const int Blocked = 2;
    public const int Door = 4;
    public const int DoorOpen = 8;
    public const int HasHealth = 16;
    public const int Difficult = 32;

    /// <summary>The props that change how a monster moves or what it can see; loot has its own list, and everything else (visuals) stays out.</summary>
    private static readonly HashSet<string> MovementProps = new HashSet<string>(StringComparer.Ordinal)
    {
        "Door", "Trap", "Obstacle", "PressurePlate", "Portal", "TerrainHotCoals", "TerrainWater", "TerrainRubble", "TerrainThorns",
    };

    /// <summary>
    /// What a figure can pick up, as the game's own looting code lists it (<c>CActor</c>'s loot step): money tokens, treasure chests, the goal
    /// chest, quest items and character resources. Looting takes the prop off the tile, so the list is what is still there. Only the kind is
    /// written, never what a chest holds.
    /// </summary>
    private static readonly HashSet<string> LootProps = new HashSet<string>(StringComparer.Ordinal)
    {
        "MoneyToken", "Chest", "GoalChest", "CarryableQuestItem", "Resource",
    };

    private const int MaxSide = 256;

    /// <param name="tiles">The game's <c>ScenarioManager.Tiles</c> (a two-dimensional array of <c>CTile</c>, null where there is no hex).</param>
    /// <param name="pathFinder">The game's <c>ScenarioManager.PathFinder</c>; its <c>Nodes</c> array is indexed like the tiles.</param>
    /// <param name="houseRules">The active house-rule flags as text (it includes whether the Frosthaven line of sight is on).</param>
    /// <param name="isTileRevealed">Whether the hex at (x, y) is revealed: true, false, or null if unknown. No function hides every hex.</param>
    /// <param name="scenario">The game's <c>CScenario</c>, for the scenario level's trap damage; without it, a trap that uses it isn't listed in <c>traps</c>.</param>
    public static string? ToJson(object? tiles, object? pathFinder, string? houseRules, int round, Func<int, int, bool?>? isTileRevealed, object? scenario = null)
    {
        if (!(tiles is Array grid) || grid.Rank != 2 || pathFinder == null)
            return null;
        if (!(StateSnapshot.Member(pathFinder, "Nodes") is Array nodes) || nodes.Rank != 2)
            return null;

        var width = Math.Min(grid.GetLength(0), MaxSide);
        var height = Math.Min(grid.GetLength(1), MaxSide);
        var maps = new List<object>();
        var hexes = new StringBuilder();
        var props = new StringBuilder();
        var loot = new StringBuilder();
        var traps = new StringBuilder();
        var levelTrapDamage = StateSnapshot.ToInt(StateSnapshot.Member(StateSnapshot.Member(scenario, "SLTE"), "TrapDamage"), -1);
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                var tile = grid.GetValue(x, y);
                if (tile == null || !Revealed(isTileRevealed, x, y))
                    continue;
                var node = x < nodes.GetLength(0) && y < nodes.GetLength(1) ? nodes.GetValue(x, y) : null;
                if (node == null)
                    continue;
                AppendHex(hexes, x, y, Flags(node), MapNumber(maps, StateSnapshot.Member(tile, "m_HexMap")), MapNumber(maps, StateSnapshot.Member(tile, "m_Hex2Map")));
                AppendProps(props, loot, x, y, tile);
                AppendTraps(traps, x, y, tile, levelTrapDamage);
            }
        }

        return new StringBuilder(1024 + hexes.Length + props.Length + loot.Length + traps.Length)
            .Append("{\"v\":1,\"kind\":\"map\",\"round\":").Append(Int(round))
            .Append(",\"width\":").Append(Int(grid.GetLength(0)))
            .Append(",\"height\":").Append(Int(grid.GetLength(1)))
            .Append(",\"houseRules\":").Append(ObjectSnapshot.Quote(houseRules ?? ""))
            .Append(",\"hexes\":[").Append(hexes)
            .Append("],\"props\":[").Append(props)
            .Append("],\"loot\":[").Append(loot)
            .Append("],\"traps\":[").Append(traps)
            .Append("]}").ToString();
    }

    /// <summary>Whether the caller's check says the hex is revealed; a missing check, an unknown answer or a failing check all count as hidden.</summary>
    internal static bool Revealed(Func<int, int, bool?>? isTileRevealed, int x, int y)
    {
        if (isTileRevealed == null)
            return false;
        try
        {
            return isTileRevealed(x, y) == true;
        }
        catch (Exception)
        {
            return false; // The caller's check failed for any reason: hide this hex, keep the snapshot.
        }
    }

    private static int Flags(object node)
    {
        var flags = 0;
        flags |= Bit(node, "Walkable", Walkable);
        flags |= Bit(node, "Blocked", Blocked);
        flags |= Bit(node, "IsBridge", Door);
        flags |= Bit(node, "IsBridgeOpen", DoorOpen);
        flags |= Bit(node, "HasHealth", HasHealth);
        flags |= Bit(node, "IsDifficultTerrain", Difficult);
        return flags;
    }

    private static int Bit(object node, string member, int bit) => StateSnapshot.Member(node, member) is true ? bit : 0;

    /// <summary>The map tile's number on this line (first seen first); -1 when the hex has no such map.</summary>
    private static int MapNumber(List<object> maps, object? map)
    {
        if (map == null)
            return -1;
        var index = maps.FindIndex(known => ReferenceEquals(known, map));
        if (index >= 0)
            return index;
        maps.Add(map);
        return maps.Count - 1;
    }

    private static void AppendHex(StringBuilder hexes, int x, int y, int flags, int map, int map2)
    {
        if (hexes.Length > 0)
            hexes.Append(',');
        hexes.Append('[').Append(Int(x)).Append(',').Append(Int(y)).Append(',').Append(Int(flags)).Append(',').Append(Int(map)).Append(',').Append(Int(map2)).Append(']');
    }

    private static void AppendProps(StringBuilder props, StringBuilder loot, int x, int y, object tile)
    {
        foreach (var prop in StateSnapshot.Items(StateSnapshot.Member(tile, "m_Props")))
        {
            var type = StateSnapshot.Member(prop, "ObjectType");
            if (type == null || !type.GetType().IsEnum)
                continue;
            var kind = type.ToString();
            if (MovementProps.Contains(kind))
                AppendProp(props, x, y, kind);
            else if (LootProps.Contains(kind))
                AppendProp(loot, x, y, kind);
        }
    }

    private static void AppendTraps(StringBuilder traps, int x, int y, object tile, int levelDamage)
    {
        foreach (var prop in StateSnapshot.Items(StateSnapshot.Member(tile, "m_Props")))
        {
            if (StateSnapshot.Member(prop, "ObjectType")?.ToString() != "Trap" || !(TrapDamage(prop, levelDamage) is { } damage))
                continue;
            var conditions = StateSnapshot.Items(StateSnapshot.Member(prop, "Conditions"))
                .Where(condition => condition.GetType().IsEnum && condition.ToString() != "NA")
                .Select(condition => ObjectSnapshot.Quote(condition.ToString()));
            if (traps.Length > 0)
                traps.Append(',');
            traps.Append('[').Append(Int(x)).Append(',').Append(Int(y)).Append(',').Append(Int(damage))
                .Append(",[").Append(string.Join(",", conditions)).Append("],")
                .Append(Int(StateSnapshot.ToInt(StateSnapshot.Member(prop, "AdjacentRange"), 0))).Append(']');
        }
    }

    /// <summary>
    /// What a trap does when it springs, by the game's own rule (<c>CObjectTrap.cs:195-211</c>): nothing unless it deals damage, then its own
    /// value if one was set or somebody owns it, else the scenario level's. The game's <c>GetTrapDamage</c> isn't called, since it writes to
    /// the game's log. Null when it can't be told, such as for a prop without a trap's members.
    /// </summary>
    private static int? TrapDamage(object trap, int levelDamage)
    {
        if (!(StateSnapshot.Member(trap, "Damage") is bool deals))
            return null;
        if (!deals)
            return 0;
        var own = StateSnapshot.Member(trap, "HasCustomDamageSet") is true || StateSnapshot.Member(trap, "Owner") != null;
        var damage = own ? StateSnapshot.ToInt(StateSnapshot.Member(trap, "DamageValue"), -1) : levelDamage;
        return damage < 0 ? null : (int?)damage;
    }

    private static void AppendProp(StringBuilder list, int x, int y, string kind)
    {
        if (list.Length > 0)
            list.Append(',');
        list.Append('[').Append(Int(x)).Append(',').Append(Int(y)).Append(',').Append(ObjectSnapshot.Quote(kind)).Append(']');
    }

    private static string Int(int value) => value.ToString(CultureInfo.InvariantCulture);
}
