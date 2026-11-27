using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>AttackModifier</c>, <c>AttackModifierDeck</c> and <c>Perk</c> files.</summary>
public static class AttackModifierParser
{
    /// <summary>Reads <c>"+1"</c>, <c>"-2"</c>, <c>"*2"</c> (critical) or <c>"*0"</c> (null).</summary>
    /// <exception cref="RulesDataException">The text is none of those forms.</exception>
    public static ModifierMath ParseMath(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var trimmed = text.Trim();
        if (trimmed.StartsWith('*') && YNodeExtensions.TryParseInt(trimmed[1..], out var factor))
            return new ModifierMath(ModifierOperation.Multiply, factor);
        if (trimmed.Length > 0 && YNodeExtensions.TryParseInt(trimmed, out var delta))
            return new ModifierMath(ModifierOperation.Add, delta);
        throw new RulesDataException($"Unknown MathModifier '{text}'.");
    }

    /// <exception cref="RulesDataException">The name or math is missing or unreadable.</exception>
    public static AttackModifierCard ParseCard(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new AttackModifierCard(
            Name: root.RequireStr("Name"),
            MathModifier: ParseMath(root.RequireStr("MathModifier")),
            Shuffle: root.Bool("Shuffle"),
            Rolling: root.Bool("Rolling"),
            IsBless: root.Bool("IsBless"),
            IsCurse: root.Bool("IsCurse"),
            AddTarget: root.Bool("AddTarget"),
            Raw: root);
    }

    /// <exception cref="RulesDataException">The deck lists no cards, or an entry isn't <c>[Name, Count]</c>.</exception>
    public static AttackModifierDeck ParseDeck(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (root["AttackModifierCards"] is not YSequence cards)
            throw new RulesDataException("Required list 'AttackModifierCards' is missing.");

        return new AttackModifierDeck(
            Name: root.RequireStr("Name"),
            IsMonsterDeck: root.Bool("IsMonsterDeck"),
            IsReducedRandomness: root.Bool("IsReducedRandomnessDeck"),
            Cards: [.. cards.Items.Select(ParseEntry)]);
    }

    /// <exception cref="RulesDataException">A required field is missing.</exception>
    public static Perk ParsePerk(YMapping root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new Perk(
            Id: root.RequireStr("ID"),
            ClassId: root.RequireStr("CharacterID"),
            NameKey: root.RequireStr("Name"),
            DescriptionKey: root.Str("Description"),
            Available: root.Int("Available") ?? 1,
            CardsToAdd: root.StrList("CardsToAdd"),
            CardsToRemove: root.StrList("CardsToRemove"),
            IgnoreNegativeScenarioEffects: root.Bool("IgnoreNegativeScenarioEffects"),
            IgnoreNegativeItemEffects: root.Bool("IgnoreNegativeItemEffects"));
    }

    private static DeckEntry ParseEntry(YNode entry) => entry is YSequence { Items: [YScalar name, YScalar count] }
        ? new DeckEntry(name.Value.Trim(), YNodeExtensions.ParseInt(count.Value, "AttackModifierCards"))
        : throw new RulesDataException("Each AttackModifierCards entry must be [Name, Count].");
}
