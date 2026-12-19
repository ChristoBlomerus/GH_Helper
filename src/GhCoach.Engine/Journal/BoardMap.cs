using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>One revealed hex of the board, as the plugin's <c>map</c> line writes it (docs/journal-format.md §4a).</summary>
/// <param name="X">Column in the game's tile array.</param>
/// <param name="Y">Row in the game's tile array (odd rows are shifted half a hex right).</param>
/// <param name="Flags">Bit set: 1 walkable, 2 blocked, 4 door, 8 door open (also set on ordinary hexes; only read with 4), 16 has health, 32 difficult.</param>
/// <param name="Room">The map tile (room) number, -1 when none.</param>
/// <param name="SecondRoom">The second room of a door hex, else -1.</param>
public sealed record BoardHex(int X, int Y, int Flags, int Room, int SecondRoom)
{
    public const int WalkableFlag = 1;
    public const int BlockedFlag = 2;
    public const int DoorFlag = 4;
    public const int DoorOpenFlag = 8;
    public const int HasHealthFlag = 16;
    public const int DifficultFlag = 32;

    public bool IsWalkable => (Flags & WalkableFlag) != 0;

    /// <summary>The game lets no walking figure onto the hex: a closed door, or scenery placed on a walkable hex.</summary>
    public bool IsBlocked => (Flags & BlockedFlag) != 0;

    public bool IsDoor => (Flags & DoorFlag) != 0;

    /// <summary>A door hex that is open. The open flag is set on ordinary hexes too, so it only counts on a door.</summary>
    public bool IsOpenDoor => IsDoor && (Flags & DoorOpenFlag) != 0;

    public bool IsDifficult => (Flags & DifficultFlag) != 0;

    /// <summary>Whether the two hexes share a room, which is what the game needs for them to be adjacent.</summary>
    public bool SharesRoomWith(BoardHex other) =>
        (Room >= 0 && (Room == other.Room || Room == other.SecondRoom))
        || (SecondRoom >= 0 && (SecondRoom == other.Room || SecondRoom == other.SecondRoom));
}

/// <summary>A prop on the board: a door, trap, obstacle, pressure plate, portal or terrain such as hot coals or water; or, in <see cref="BoardMap.Loot"/>, a token to pick up.</summary>
public sealed record BoardProp(int X, int Y, string Kind);

/// <summary>What a trap does when it springs (docs/journal-format.md §4a).</summary>
/// <param name="Damage">What it does to the figure that springs it, 0 for a trap that only gives conditions.</param>
/// <param name="Conditions">The conditions it puts on that figure.</param>
/// <param name="AdjacentRange">How far around it the trap also reaches; 0 for only the figure that springs it.</param>
public sealed record BoardTrap(int X, int Y, int Damage, ImmutableArray<string> Conditions, int AdjacentRange);

/// <summary>The revealed board of a scenario as the plugin's last <c>map</c> line says. Only revealed hexes are listed; every other hex is hidden or off the map.</summary>
public sealed record BoardMap(int Width, int Height, string HouseRules, ImmutableArray<BoardHex> Hexes, ImmutableArray<BoardProp> Props)
{
    /// <summary>The Frosthaven line-of-sight house rule is on (the game then uses a full-hex rule, not corner to corner).</summary>
    public bool UsesFrosthavenSight => HouseRules.Contains("FrosthavenLOS", StringComparison.Ordinal);

    /// <summary>The house rule that offers to bring a summon with nobody to focus on back to its owner (<c>CAbilityMove.cs:645-694</c>).</summary>
    public bool ReturnsSummonsToOwner => HouseRules.Contains("FrosthavenSummonFocus", StringComparison.Ordinal);

    /// <summary>
    /// What is still there to pick up on revealed hexes: <c>MoneyToken</c>, <c>Chest</c>, <c>GoalChest</c>, <c>CarryableQuestItem</c>,
    /// <c>Resource</c>. Empty on a line written before the plugin sent loot.
    /// </summary>
    public ImmutableArray<BoardProp> Loot { get; init; } = [];

    /// <summary>What each trap on a revealed hex does; a trap the plugin couldn't tell about, and every trap on an older line, is in <see cref="Props"/> only.</summary>
    public ImmutableArray<BoardTrap> Traps { get; init; } = [];

    /// <summary>
    /// Whether the two maps are the same board: the same size, rules, hexes and props. The loot is left out, since a token picked up changes
    /// where nobody can step or aim, so a play recorded across it is still one board.
    /// </summary>
    public bool SameBoardAs(BoardMap other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Width == other.Width && Height == other.Height && HouseRules == other.HouseRules
            && Hexes.AsSpan().SequenceEqual(other.Hexes.AsSpan()) && Props.AsSpan().SequenceEqual(other.Props.AsSpan());
    }

    /// <summary>Reads a <c>map</c> line. Missing or wrongly typed parts give an empty board rather than failing.</summary>
    /// <exception cref="ArgumentException">The entry is not a map line.</exception>
    public static BoardMap From(JournalEvent map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (map.Kind != JournalKind.Map)
            throw new ArgumentException("Not a map line.", nameof(map));

        var hexes = ImmutableArray.CreateBuilder<BoardHex>();
        if (map.Data.TryGetProperty("hexes", out var hexList) && hexList.ValueKind == JsonValueKind.Array)
        {
            foreach (var hex in hexList.EnumerateArray())
            {
                if (hex.ValueKind != JsonValueKind.Array || hex.GetArrayLength() < 5)
                    continue;
                hexes.Add(new BoardHex(Number(hex, 0), Number(hex, 1), Number(hex, 2), Number(hex, 3), Number(hex, 4)));
            }
        }

        return new BoardMap(map.Int("width"), map.Int("height"), map.Str("houseRules") ?? "", hexes.ToImmutable(), PropsIn(map, "props"))
        {
            Loot = PropsIn(map, "loot"),
            Traps = TrapsIn(map),
        };
    }

    /// <summary>A list of <c>[x, y, damage, [conditions], adjacent range]</c> entries; an entry of the wrong shape is skipped, and a missing list is empty.</summary>
    private static ImmutableArray<BoardTrap> TrapsIn(JournalEvent map)
    {
        var traps = ImmutableArray.CreateBuilder<BoardTrap>();
        if (!map.Data.TryGetProperty("traps", out var list) || list.ValueKind != JsonValueKind.Array)
            return traps.ToImmutable();
        foreach (var trap in list.EnumerateArray())
        {
            if (trap.ValueKind != JsonValueKind.Array || trap.GetArrayLength() < 5 || !IsNumber(trap[0]) || !IsNumber(trap[1]) || !IsNumber(trap[2])
                || trap[3].ValueKind != JsonValueKind.Array || !IsNumber(trap[4]))
                continue;
            ImmutableArray<string> conditions =
                [.. trap[3].EnumerateArray().Where(condition => condition.ValueKind == JsonValueKind.String).Select(condition => condition.GetString()!)];
            traps.Add(new BoardTrap(Number(trap, 0), Number(trap, 1), Number(trap, 2), conditions, Number(trap, 4)));
        }
        return traps.ToImmutable();
    }

    private static bool IsNumber(JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _);

    /// <summary>A list of <c>[x, y, "Kind"]</c> entries; an entry of the wrong shape is skipped, and a missing list is empty.</summary>
    private static ImmutableArray<BoardProp> PropsIn(JournalEvent map, string field)
    {
        var props = ImmutableArray.CreateBuilder<BoardProp>();
        if (!map.Data.TryGetProperty(field, out var list) || list.ValueKind != JsonValueKind.Array)
            return props.ToImmutable();
        foreach (var prop in list.EnumerateArray())
        {
            if (prop.ValueKind != JsonValueKind.Array || prop.GetArrayLength() < 3 || prop[2].ValueKind != JsonValueKind.String)
                continue;
            props.Add(new BoardProp(Number(prop, 0), Number(prop, 1), prop[2].GetString()!));
        }
        return props.ToImmutable();
    }

    private static int Number(JsonElement array, int index) =>
        array[index].ValueKind == JsonValueKind.Number && array[index].TryGetInt32(out var value) ? value : 0;
}
