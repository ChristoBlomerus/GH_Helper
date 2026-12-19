using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Reads the <c>Consumes:</c> block of a card half or a monster card.</summary>
public static class ConsumeParser
{
    /// <summary>
    /// The consumes that take elements. An entry that takes something else (a cost paid in damage, say) is not a choice about elements, and is
    /// left out; a few cards write the singular <c>Element:</c>.
    /// </summary>
    public static ImmutableArray<ElementConsume> ParseAll(YMapping? consumes)
    {
        if (consumes is null)
            return [];

        var read = ImmutableArray.CreateBuilder<ElementConsume>();
        foreach (var (name, node) in consumes.Entries)
        {
            if (node is not YMapping body)
                continue;

            var elements = body.StrList("Elements");
            if (elements.IsEmpty)
                elements = body.StrList("Element");
            if (elements.IsEmpty)
                continue;

            read.Add(new ElementConsume(name, elements, Overrides(body.Map("AbilityOverrides")), Added(body.Map("Abilities")), body.StrList("Infuse")));
        }
        return read.ToImmutable();
    }

    private static ImmutableArray<AbilityOverride> Overrides(YMapping? overrides) =>
        overrides is null
            ? []
            : [.. overrides.Entries.Where(entry => entry.Value is YMapping).Select(entry =>
                new AbilityOverride(entry.Key, ((YMapping)entry.Value).Str("ParentName") ?? "", (YMapping)entry.Value))];

    private static ImmutableArray<Ability> Added(YMapping? abilities) => abilities is null ? [] : AbilityParser.ParseAll(abilities);
}
