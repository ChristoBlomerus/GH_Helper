using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Parses <c>Abilities:</c> blocks, which ability cards, monster cards, items and modifiers share.</summary>
public static class AbilityParser
{
    /// <summary>Each entry's key is an author-chosen name; its body holds the type key and the properties.</summary>
    /// <exception cref="RulesDataException">An ability has no fields.</exception>
    public static ImmutableArray<Ability> ParseAll(YMapping? abilities) =>
        abilities is null ? [] : [.. abilities.Entries.Select(entry => Parse(entry.Key, entry.Value))];

    /// <summary>
    /// Like the game, walks the keys in order and lets each type key overwrite the type, so the last one wins.
    /// Keys such as <c>AnimOverload</c>, <c>Range</c> or <c>Target</c> are properties wherever they appear.
    /// </summary>
    /// <exception cref="RulesDataException">The ability has no fields.</exception>
    public static Ability Parse(string name, YNode body)
    {
        if (body is not YMapping map || map.Entries.IsEmpty)
            throw new RulesDataException($"Ability '{name}' has no fields.");

        string? type = null;
        int? amount = null;
        foreach (var (key, value) in map.Entries)
        {
            if (AbilityTypes.TypeOf(key, value) is not { } found)
                continue;
            type = found;
            // With an explicit AbilityType, the number is in Strength. Read leniently like any other amount.
            var amountNode = key == AbilityTypes.ExplicitTypeKey ? map["Strength"] : value;
            amount = amountNode is null ? null : YNodeExtensions.AmountOf(amountNode);
        }
        return new Ability(name, type, amount, map);
    }
}
