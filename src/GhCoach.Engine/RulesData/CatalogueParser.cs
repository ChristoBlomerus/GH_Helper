using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses the smaller catalogue files: <c>HeroSummon</c>, <c>ItemCard</c>, <c>Difficulty</c> and <c>MonsterData</c>.</summary>
public static class CatalogueParser
{
    /// <exception cref="RulesDataException">A required field is missing or a stat isn't a number.</exception>
    public static HeroSummon ParseHeroSummon(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new HeroSummon(
            Id: root.RequireStr("ID"),
            LocKey: root.RequireStr("LocKey"),
            HealthByLevel: root.IntList("HealthTable"),
            Health: root.Int("Health"),
            Move: root.Int("Move") ?? 0,
            Attack: root.Int("Attack") ?? 0,
            Range: root.Int("Range") ?? 0,
            Raw: root);
    }

    /// <exception cref="RulesDataException">A required field is missing.</exception>
    public static ItemCard ParseItem(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new ItemCard(
            Id: root.RequireInt("ID"),
            StringId: root.RequireStr("StringID"),
            NameKey: root.RequireStr("Name"),
            Slot: root.Str("Slot") ?? string.Empty,
            Usage: root.Str("Usage") ?? string.Empty,
            Trigger: root.Str("Trigger") ?? string.Empty,
            Rarity: root.Str("Rarity") ?? string.Empty,
            Cost: root.Int("Cost") ?? 0,
            TotalInGame: root.Int("TotalInGame") ?? 0,
            ProsperityRequirement: root.Int("ProsperityRequirement"),
            Raw: root);
    }

    /// <summary>One setting per entry under each mode section (<c>Campaign:</c>, <c>Guildmaster:</c>).</summary>
    public static ImmutableArray<DifficultySetting> ParseDifficulties(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var settings = ImmutableArray.CreateBuilder<DifficultySetting>();
        foreach (var (mode, section) in root.Entries)
        {
            if (section is not YMapping entries)
                continue;
            foreach (var (key, value) in entries.Entries)
            {
                if (value is YMapping setting)
                    settings.Add(ParseDifficulty(mode, key, setting));
            }
        }
        return settings.ToImmutable();
    }

    /// <exception cref="RulesDataException">A threat entry isn't <c>[normal, elite]</c>.</exception>
    public static ImmutableArray<MonsterThreat> ParseThreats(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.Map("Threats") is { } threats ? [.. threats.Entries.Select(ParseThreat)] : [];
    }

    /// <summary>The trap and hazard damage of a <c>Headquarters</c> file; null when it has no <c>ScenarioLevelTable</c>, as a DLC's has none.</summary>
    /// <exception cref="RulesDataException">A damage isn't a number.</exception>
    public static GroundDamageTable? ParseGroundDamage(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.Map("ScenarioLevelTable") is { } table
            ? new GroundDamageTable(table.IntList("TrapDamage"), table.IntList("HazardousTerrainDamage"))
            : null;
    }

    private static DifficultySetting ParseDifficulty(string mode, string key, YMapping setting) => new(
        Mode: mode,
        Key: key,
        TextKey: setting.Str("Text") ?? key,
        ScenarioLevelModifier: setting.Int("ScenarioLevelModifier") ?? 0,
        HeroHealthMultiplier: setting.Double("HeroHealth") ?? 1.0,
        BlessCards: setting.Int("BlessCards") ?? 0,
        Threat: setting.Double("Threat"),
        PositiveEffect: setting.Bool("PositiveEffect"));

    private static MonsterThreat ParseThreat(KeyValuePair<string, YNode> entry) =>
        entry.Value is YSequence { Items: [YScalar normal, YScalar elite] }
            ? new MonsterThreat(entry.Key, YNodeExtensions.ParseInt(normal.Value, entry.Key), YNodeExtensions.ParseInt(elite.Value, entry.Key))
            : throw new RulesDataException($"Threat for '{entry.Key}' must be [normal, elite].");
}
