using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>
/// What a trap does that an ability lays, as the card says it (<c>Trap:</c> in the ability, the game's <c>AbilityData.TrapData</c>). A trap
/// somebody lays does this and not the scenario level's damage (<c>CObjectTrap.cs:195-197</c>).
/// </summary>
/// <param name="Name">The kind of trap, such as <c>BearTrap</c>.</param>
/// <param name="Damage">What it does to the figure that sets it off; 0 for a trap that only gives conditions.</param>
/// <param name="Conditions">The conditions it puts on that figure.</param>
/// <param name="AdjacentRange">How far around it the trap also reaches; 0 for only the figure that sets it off.</param>
public sealed record TrapCard(string Name, int Damage, ImmutableArray<string> Conditions, int AdjacentRange)
{
    /// <summary>Whether the two traps do the same, which the records' own equality does not say for their lists.</summary>
    public bool DoesTheSameAs(TrapCard other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Damage == other.Damage && AdjacentRange == other.AdjacentRange && Conditions.AsSpan().SequenceEqual(other.Conditions.AsSpan());
    }
}
