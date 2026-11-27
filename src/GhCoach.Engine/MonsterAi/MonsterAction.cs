namespace GhCoach.Engine.MonsterAi;

/// <summary>Which rule set the monster AI follows. The numbers match the *gloom* solver's <c>Rule</c> enum.</summary>
public enum MonsterRule
{
    /// <summary>Frosthaven: full-hex line of sight, no disadvantage-avoidance or secondary-target ranking.</summary>
    Frosthaven = 0,

    /// <summary>Gloomhaven: vertex-to-vertex line of sight.</summary>
    Gloomhaven = 1,

    /// <summary>Jaws of the Lion: full-hex line of sight, and proximity is ignored when choosing a focus.</summary>
    JawsOfTheLion = 2,
}

/// <summary>
/// What a monster's ability card asks of it for one turn: move, attack range, number of targets, movement traits and the area-of-effect
/// pattern. <see cref="Aoe"/> is a 7 x 7 mask (column-major like the map, <see cref="AoeHeight"/> rows per column); an empty mask means
/// a plain attack. The array is read, never changed.
/// </summary>
public sealed record MonsterAction(
    int Move,
    int Range,
    int Targets,
    bool Flying,
    bool Jumping,
    bool Muddled,
    bool Teleport,
    bool[] Aoe)
{
    public const int AoeWidth = 7;
    public const int AoeHeight = 7;
    public const int AoeSize = AoeWidth * AoeHeight;

    /// <summary>The middle of the 7 x 7 mask, where a melee area attack has the monster itself.</summary>
    public const int AoeCenter = (AoeSize - 1) / 2;

    /// <summary>The number of targets that means "every enemy in range".</summary>
    public const int AllTargets = 6;

    /// <summary>
    /// The area pattern as explicit offsets, for shapes that do not fit the 7 x 7 mask (the game's cards go up to a line of six). When set,
    /// <see cref="Aoe"/> is ignored. Only the shape matters: the solver tries every rotation and mirror.
    /// </summary>
    public IReadOnlyList<HexOffset>? AoeOffsets { get; init; }

    /// <summary>Which of <see cref="AoeOffsets"/> is the attacker's own hex in a melee area attack; -1 for a pattern placed freely.</summary>
    public int AoeSelfIndex { get; init; } = -1;

    public bool HasAttack => Targets > 0;

    public bool IsAoe => HasAttack && (AoeOffsets is { Count: > 0 } || Aoe.Contains(true));

    public bool IsMeleeAoe => IsAoe && Range == 0;

    public bool IsMaxTargets => Targets == AllTargets;

    /// <summary>Range to attack from; a melee attack reaches 1.</summary>
    public int AttackRange => Range == 0 || Targets == 0 ? 1 : Range;

    /// <summary>Ranged attacks suffer disadvantage next to an enemy, unless the monster is muddled (it already has it).</summary>
    public bool IsSusceptibleToDisadvantage => Range != 0 && !Muddled;

    /// <summary>Targets beyond the first one of a plain attack.</summary>
    public int ExtraTargets => HasAttack ? Targets - 1 : 0;

    /// <summary>The pattern of a ranged area attack: the offsets of its hexes from the first one.</summary>
    public IReadOnlyList<HexOffset> AoePattern() => AoeOffsets ?? OffsetsOf(Aoe);

    /// <summary>
    /// The pattern of a melee area attack and which of its hexes is the attacker. From a mask, the attacker is the middle of the 7 x 7
    /// grid (forced on) and its place in the list is the number of set hexes before it.
    /// </summary>
    public (IReadOnlyList<HexOffset> Offsets, int SelfIndex) MeleeAoePattern()
    {
        if (AoeOffsets is not null)
            return (AoeOffsets, AoeSelfIndex);

        var withCenter = (bool[])Aoe.Clone();
        withCenter[AoeCenter] = true;
        return (OffsetsOf(withCenter), withCenter.Take(AoeCenter).Count(b => b));
    }

    private static List<HexOffset> OffsetsOf(bool[] mask)
    {
        var anchor = Array.IndexOf(mask, true);
        var offsets = new List<HexOffset>();
        for (var location = 0; location < AoeSize; location++)
        {
            if (mask[location])
                offsets.Add(HexOffsets.Between(anchor, location, AoeHeight));
        }
        return offsets;
    }
}
