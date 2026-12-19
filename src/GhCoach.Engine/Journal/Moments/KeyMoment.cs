namespace GhCoach.Engine.Journal.Moments;

/// <summary>What a key moment was (docs/phase-4-review-plan.md §4k, decision 1).</summary>
public enum MomentKind
{
    /// <summary>A heal after which the healed character's lowest health, less what the heal restored, would have been zero or below.</summary>
    KeptIn,

    /// <summary>A monster killed before it acted, one the Threat forecast expected real damage from.</summary>
    KillBeforeAct,

    /// <summary>A shield that took off the part of a hit that would have downed a character.</summary>
    ShieldSaved,

    /// <summary>Cards lost to negate damage that would have downed a character.</summary>
    CardsLost,

    /// <summary>A character was exhausted.</summary>
    Exhaustion,

    /// <summary>A round that moved the win chance by ten points or more.</summary>
    RoundSwing,
}

/// <summary>How a moment's <see cref="KeyMoment.Size"/> is counted.</summary>
public enum MomentUnit
{
    /// <summary>Percentage points of win chance: what the moment changed in the party's chance of winning.</summary>
    Points,

    /// <summary>Health, when the chance has no model: the health a heal or shield saved, or the damage a kill removed.</summary>
    Health,
}

/// <summary>
/// One moment of a scenario that made a difference the stats do not show (docs/phase-4-review-plan.md §4k). Class ids only, never a name:
/// the host names them.
/// </summary>
/// <param name="Round">The round it happened in.</param>
/// <param name="EventIndex">Where it came among the scenario's events, to order the moments of one round; -1 for a round swing.</param>
/// <param name="Actor">The class that did it: a healer, or a killer; null when nobody did (a shield, cards lost, an exhaustion, a swing).</param>
/// <param name="Subject">The class it happened to or for: the one kept in, shielded, exhausted, or the monster killed; null for a swing.</param>
/// <param name="Amount">Health restored, damage shielded or avoided, or damage a monster was expected to do; 0 when it has none.</param>
/// <param name="Detail">How an exhaustion came about (<c>NoMoreCards</c>, <c>Damage</c>, …); null for every other kind.</param>
/// <param name="Later">For a kept-in character: the damage they dealt in the rest of that round and the next; null for the others.</param>
/// <param name="Health">For a kill: the health the monster had left when the lethal hit landed (that hit's effective part); null for the others.</param>
/// <param name="Size">How big it was, in <paramref name="Unit"/>; 0 until it has been sized.</param>
/// <param name="ChanceBefore">For a swing: the win chance at the start of the round, and <paramref name="ChanceAfter"/> at the start of the next.</param>
public sealed record KeyMoment(
    MomentKind Kind,
    int Round,
    int EventIndex,
    string? Actor,
    string? Subject,
    double Amount,
    string? Detail = null,
    int? Later = null,
    int? Health = null,
    double Size = 0,
    MomentUnit Unit = MomentUnit.Health,
    double? ChanceBefore = null,
    double? ChanceAfter = null);
