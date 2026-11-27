namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// The rule switches of the monster AI. gloom bundles them per game (Gloomhaven, Frosthaven, Jaws of the Lion), but the digital game can mix
/// them (it runs Gloomhaven's AI and lets a house rule change only the line-of-sight rule), so each one stands alone.
/// A <see cref="MonsterRule"/> converts to its preset.
/// </summary>
/// <param name="VertexSight">Line of sight is corner to corner (Gloomhaven) rather than full hex (Frosthaven, Jaws of the Lion).</param>
/// <param name="DifficultTerrainCountsWhereJumpEnds">A jumping monster pays the extra move for difficult terrain on the hex it lands on (Gloomhaven).</param>
/// <param name="ProximityIgnoredForFocus">Distance to the monster is not a focus tie-breaker (Jaws of the Lion).</param>
/// <param name="AvoidDisadvantageFirst">Prefer a hex to attack the focus from that is not at disadvantage (not Frosthaven).</param>
/// <param name="PlanFutureMultiAttack">When the attack hex is out of reach, still move toward the hex that hits the most targets (not Frosthaven).</param>
/// <param name="RankSecondaryTargets">Prefer groups with the higher-ranked secondary targets (not Frosthaven).</param>
public sealed record MonsterRules(
    bool VertexSight,
    bool DifficultTerrainCountsWhereJumpEnds,
    bool ProximityIgnoredForFocus,
    bool AvoidDisadvantageFirst,
    bool PlanFutureMultiAttack,
    bool RankSecondaryTargets)
{
    /// <summary>
    /// Whether disadvantage affects where a monster attacks from at all. Always true in gloom; switching it off shows whether the game's
    /// monsters ever step out of melee range of their target to avoid it.
    /// </summary>
    public bool ConsidersDisadvantage { get; init; } = true;

    /// <summary>
    /// A ranged area attack is in range when any hex of its area in sight is, an obstacle included, though an obstacle still can't be hit.
    /// The digital game does this (<c>CAreaEffect.cs:228-246</c>); in gloom the hex in range must be one that can be hit.
    /// </summary>
    public bool AreaRangeFromObstacles { get; init; }

    public static MonsterRules Frosthaven { get; } = new(false, false, false, false, false, false);

    public static MonsterRules Gloomhaven { get; } = new(true, true, false, true, true, true);

    public static MonsterRules JawsOfTheLion { get; } = new(false, false, true, true, true, true);

    /// <summary>
    /// The AI the digital game's monsters were found to follow (docs/phase-2-plan.md §3b): Gloomhaven's rules with full-hex line of sight,
    /// and areas placed as the digital game places them.
    /// </summary>
    public static MonsterRules Observed { get; } = Gloomhaven.WithSight(false) with { AreaRangeFromObstacles = true };

    public static implicit operator MonsterRules(MonsterRule rule) => rule switch
    {
        MonsterRule.Frosthaven => Frosthaven,
        MonsterRule.Gloomhaven => Gloomhaven,
        MonsterRule.JawsOfTheLion => JawsOfTheLion,
        _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown rule set."),
    };

    /// <summary>The same rules with the line-of-sight rule replaced.</summary>
    public MonsterRules WithSight(bool vertexSight) => this with { VertexSight = vertexSight };
}
