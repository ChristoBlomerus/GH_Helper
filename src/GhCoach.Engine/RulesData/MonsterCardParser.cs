using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>Parser: EnemyCard</c> files (monster ability cards).</summary>
public static class MonsterCardParser
{
    /// <exception cref="RulesDataException">A required field is missing, or an ability has no fields.</exception>
    public static MonsterAbilityCard Parse(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var data = root.Map("Data");
        return new MonsterAbilityCard(
            Id: root.RequireInt("ID"),
            Initiative: root.RequireInt("Initiative"),
            Shuffle: root.Bool("Shuffle"),
            Abilities: AbilityParser.ParseAll(data?.Map("Abilities")))
        {
            Consumes = ConsumeParser.ParseAll(data?.Map("Consumes")),
            Infusions = data?.StrList("Infuse") ?? [],
        };
    }
}
