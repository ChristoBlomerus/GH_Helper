using System.Collections.Immutable;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.RulesData;

/// <summary>Everything imported from one export for one ruleset selection. Immutable.</summary>
/// <param name="AbilityCards">Class ability cards by ID.</param>
/// <param name="SharedCards">Cards every class has, such as the long rest (ID −1), by ID.</param>
public sealed record RulesDatabase(
    ImmutableDictionary<string, CharacterClass> Classes,
    ImmutableDictionary<int, AbilityCard> AbilityCards,
    ImmutableDictionary<int, SharedCard> SharedCards,
    ImmutableDictionary<string, AttackModifierCard> Modifiers,
    ImmutableDictionary<string, AttackModifierDeck> ModifierDecks,
    ImmutableDictionary<string, Perk> Perks,
    ImmutableDictionary<string, MonsterClass> Monsters,
    ImmutableDictionary<int, MonsterAbilityCard> MonsterCards,
    ImmutableDictionary<string, HeroSummon> Summons,
    ImmutableDictionary<string, ItemCard> Items,
    ImmutableArray<DifficultySetting> Difficulties,
    ImmutableDictionary<string, MonsterThreat> Threats,
    LocalizationTable Text,
    ImportDiagnostics Diagnostics)
{
    /// <summary>What a trap and hazardous terrain do by scenario level, from the played mode's <c>Headquarters.yml</c>.</summary>
    public GroundDamageTable GroundDamage { get; init; } = GroundDamageTable.None;

    /// <summary>A class's ability cards in ID order.</summary>
    public ImmutableArray<AbilityCard> CardsOf(string classId) =>
        [.. AbilityCards.Values.Where(card => card.ClassId == classId).OrderBy(card => card.Id)];

    /// <summary>Plain English for a text key such as <c>$InoxGuard$</c>.</summary>
    public string DisplayName(string locKey) => Text.DisplayName(locKey);
}
