using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Which character class owns each hero summon. The live lines and events never say, but the export does: an ability card that reads
/// <c>Summon: NailSphereID</c> makes that summon for its class, and a class's <c>CompanionSummonData</c> names its companion. A summon that
/// cards of two classes can make has no single owner and is left out, so callers fall back to not knowing rather than guessing.
/// </summary>
public static class SummonOwners
{
    private const string SummonKey = "Summon";

    private static readonly ConditionalWeakTable<RulesDatabase, ImmutableDictionary<string, string>> Cache = [];

    /// <summary>Summon class ID to the class ID of its owner. Computed once per database.</summary>
    public static ImmutableDictionary<string, string> Of(RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Cache.GetValue(rules, Build);
    }

    private static ImmutableDictionary<string, string> Build(RulesDatabase rules)
    {
        var owners = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        void Note(string summonId, string classId)
        {
            if (!owners.TryGetValue(summonId, out var classes))
                owners[summonId] = classes = new HashSet<string>(StringComparer.Ordinal);
            classes.Add(classId);
        }

        foreach (var character in rules.Classes.Values.Where(c => !string.IsNullOrEmpty(c.CompanionSummonId)))
            Note(character.CompanionSummonId!, character.Id);
        foreach (var card in rules.AbilityCards.Values)
        {
            foreach (var summonId in SummonsIn(card.Top.Raw).Concat(SummonsIn(card.Bottom.Raw)))
                Note(summonId, card.ClassId);
        }

        return owners
            .Where(pair => pair.Value.Count == 1)
            .ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Single(), StringComparer.Ordinal);
    }

    private static IEnumerable<string> SummonsIn(YNode node)
    {
        switch (node)
        {
            case YMapping map:
                foreach (var (key, value) in map.Entries)
                {
                    if (key == SummonKey && value is YScalar { Value.Length: > 0 } scalar)
                        yield return scalar.Value;
                    else
                    {
                        foreach (var nested in SummonsIn(value))
                            yield return nested;
                    }
                }
                break;
            case YSequence list:
                foreach (var nested in list.Items.SelectMany(SummonsIn))
                    yield return nested;
                break;
        }
    }
}
