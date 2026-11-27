using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>Parser: EnemyCard</c> files (monster ability cards).</summary>
public static class MonsterCardParser
{
    /// <exception cref="RulesDataException">A required field is missing, or an ability has no fields.</exception>
    public static MonsterAbilityCard Parse(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new MonsterAbilityCard(
            Id: root.RequireInt("ID"),
            Initiative: root.RequireInt("Initiative"),
            Shuffle: root.Bool("Shuffle"),
            Abilities: AbilityParser.ParseAll(root.Map("Data")?.Map("Abilities")));
    }
}
