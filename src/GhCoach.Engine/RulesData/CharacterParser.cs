using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>Parser: Character</c> files.</summary>
public static class CharacterParser
{
    public const int Levels = 9;

    /// <exception cref="RulesDataException">A required field is missing, or the health table doesn't have 9 levels.</exception>
    public static CharacterClass Parse(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var health = root.IntList("HealthTable");
        if (health.Length != Levels)
            throw new RulesDataException($"HealthTable has {health.Length} levels; expected {Levels}.");

        return new CharacterClass(
            Id: root.RequireStr("ID"),
            LocKey: root.RequireStr("LocKey"),
            HandSize: root.RequireInt("NumberAbilityCardsInBattle"),
            HealthByLevel: health,
            RoleKey: root.Str("Role"),
            CompanionSummonId: root.Str("CompanionSummonData"));
    }
}
