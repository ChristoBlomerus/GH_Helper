using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Reads the <c>Trap:</c> an ability lays, which the monster cards and some class cards have (docs/phase-3-plan.md §3j, "Traps the cards lay").</summary>
public static class TrapReader
{
    private const string TrapType = "Trap";

    /// <summary>What the trap the ability lays does; null for an ability that lays none.</summary>
    /// <exception cref="RulesDataException">A field of the trap is not what the game reads there.</exception>
    public static TrapCard? Of(Ability ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        if (ability.Type != TrapType || ability.Body.Map(TrapType) is not { } data)
            return null;
        return new TrapCard(data.Str("TrapName") ?? "", data.Int("Damage") ?? 0, data.StrList("Conditions"), data.Int("AdjacentRange") ?? 0);
    }

    /// <summary>The traps the abilities lay, in order.</summary>
    public static ImmutableArray<TrapCard> Of(IEnumerable<Ability> abilities)
    {
        ArgumentNullException.ThrowIfNull(abilities);
        return [.. abilities.Select(Of).OfType<TrapCard>()];
    }
}
