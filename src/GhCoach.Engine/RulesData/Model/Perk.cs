using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>A class perk (<c>Parser: Perk</c>): the modifier cards it adds and removes.</summary>
/// <param name="Available">How many times the perk can be taken.</param>
public sealed record Perk(
    string Id,
    string ClassId,
    string NameKey,
    string? DescriptionKey,
    int Available,
    ImmutableArray<string> CardsToAdd,
    ImmutableArray<string> CardsToRemove,
    bool IgnoreNegativeScenarioEffects,
    bool IgnoreNegativeItemEffects);
