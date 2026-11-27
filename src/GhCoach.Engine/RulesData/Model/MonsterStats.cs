using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

public enum MonsterKind
{
    Monster,
    Boss,
    Object,
}

/// <summary>A monster variant's stats at one scenario level.</summary>
/// <param name="Level">The scenario level these stats are for (0–7); level-based formulas use it.</param>
/// <param name="Formulas">
/// Stats computed from game state (<c>StatIsBasedOnX</c>), by stat name, e.g. Health from party size or Shield from dead actors.
/// For such a stat, the plain value is only a base: prefer the live value from game state.
/// </param>
public sealed record MonsterStats(
    int Level,
    int Health,
    int Move,
    int Attack,
    int Range,
    int Target,
    int Shield,
    int Retaliate,
    int RetaliateRange,
    int Pierce,
    bool Flying,
    ImmutableArray<string> Conditions,
    ImmutableArray<string> Immunities,
    ImmutableDictionary<string, StatFormula> Formulas,
    YMapping Raw)
{
    public StatFormula? HealthFormula => Formulas.GetValueOrDefault("Health");

    /// <summary>Max HP for a party of <paramref name="partySize"/> at this level. Null when the formula depends on live state; use live HP from game state then.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="partySize"/> is less than 1.</exception>
    public int? HealthFor(int partySize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(partySize, 1);
        return HealthFormula is null ? Health : HealthFormula.ApplyTo(Health, partySize, Level);
    }
}
