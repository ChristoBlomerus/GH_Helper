using System.Collections.Immutable;
using GhCoach.Engine.Journal;

namespace GhCoach.Host.State;

/// <summary>What a row of the Damage or Support tile is.</summary>
internal enum RowKind
{
    /// <summary>A character's own row.</summary>
    Character,

    /// <summary>A hero summon with a known owner, under that character.</summary>
    Summon,

    /// <summary>A monster a character controlled, under that character.</summary>
    Controlled,

    /// <summary>The sum of a character and everything under it.</summary>
    Total,
}

/// <summary>One row to show: whose figures, what kind of row, and the character it sits under.</summary>
/// <param name="Key">Whose figures the row shows; a total has its character's key.</param>
/// <param name="Owner">The character's class ID for a summon or controlled monster; null otherwise.</param>
/// <param name="Group">For a total, the keys whose figures it adds; empty otherwise.</param>
internal readonly record struct RowSlot(ActorKey Key, RowKind Kind, string? Owner, ImmutableArray<ActorKey> Group)
{
    /// <summary>Whose luck the row shows: the actor's own, or for a total the whole group's.</summary>
    public ImmutableArray<ActorKey> Keys => Kind == RowKind.Total ? Group : [Key];
}

/// <summary>
/// Puts the rows of Damage and Support in groups (docs/phase-4-play-plan.md §4n): each character, then its summons, then the monsters it
/// controlled, then a total row when there is anything under it; then the summons whose owner is not known. One function for both tiles, so
/// they group the same way.
/// </summary>
internal static class RowGroups
{
    private const string PlayerType = "Player";
    private const string SummonType = "HeroSummon";

    /// <param name="members">The party's characters and hero summons, in order of first appearance.</param>
    /// <param name="summonOwners">Summon class ID to the class ID of its owner (the rules data); a summon missing here has no single owner.</param>
    /// <param name="controllers">The monsters a character controlled, and who controlled each.</param>
    /// <param name="hasRow">Whether a sub-row has something to show, for a tile that leaves empty sub-rows out; characters always have a row.</param>
    public static ImmutableArray<RowSlot> Arrange(
        ImmutableArray<ActorKey> members,
        IReadOnlyDictionary<string, string> summonOwners,
        IReadOnlyDictionary<ActorKey, string> controllers,
        Func<ActorKey, bool> hasRow)
    {
        var characters = members.Where(key => key.Type == PlayerType).ToList();
        var summons = members.Where(key => key.Type == SummonType).ToList();
        var slots = ImmutableArray.CreateBuilder<RowSlot>();
        var placed = new HashSet<ActorKey>();

        foreach (var character in characters)
        {
            slots.Add(new RowSlot(character, RowKind.Character, null, []));
            var under = new List<RowSlot>();
            foreach (var summon in summons.Where(summon => summonOwners.TryGetValue(summon.ClassId, out var owner) && owner == character.ClassId && hasRow(summon)))
            {
                under.Add(new RowSlot(summon, RowKind.Summon, character.ClassId, []));
                placed.Add(summon);
            }
            foreach (var controlled in controllers.Where(pair => pair.Value == character.ClassId && hasRow(pair.Key)).Select(pair => pair.Key).OrderBy(key => key.ClassId, StringComparer.Ordinal))
                under.Add(new RowSlot(controlled, RowKind.Controlled, character.ClassId, []));

            slots.AddRange(under);
            if (under.Count > 0)
                slots.Add(new RowSlot(character, RowKind.Total, null, [character, .. under.Select(slot => slot.Key)]));
        }

        foreach (var summon in summons.Where(summon => !placed.Contains(summon)))
            slots.Add(new RowSlot(summon, RowKind.Summon, null, []));
        return slots.ToImmutable();
    }

    /// <summary>The word the protocol uses for a kind of row.</summary>
    public static string Wire(RowKind kind) => kind switch
    {
        RowKind.Summon => "summon",
        RowKind.Controlled => "controlled",
        RowKind.Total => "total",
        _ => "character",
    };
}
