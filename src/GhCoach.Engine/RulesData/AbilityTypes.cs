using System.Collections.Frozen;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Which keys of an ability set its type, and to what, as in the game's <c>AbilityData.ParseAbilityProperties</c>
/// (game build of 2024-04-11; docs/game-internals.md §5.2). Every other key is a property such as <c>Range</c> or <c>Target</c>.
/// </summary>
internal static class AbilityTypes
{
    /// <summary>The key whose value names the type, e.g. <c>AbilityType: Heal</c>.</summary>
    public const string ExplicitTypeKey = "AbilityType";

    /// <summary>The 107 keys that set the type. Most name it; <see cref="Renamed"/> lists the rest.</summary>
    private static readonly FrozenSet<string> TypeKeys = new[]
    {
        "ActivateSpawner", "AddActiveBonus", "AddAugment", "AddCondition", "AddDoom", "AddDoomSlot", "AddHeal",
        "AddModifiersToMonsterDeck", "AddRange", "AddSong", "AddTarget", "AdjustInitiative", "Advantage", "AllowOverheal",
        "Attack", "AttackersGainDisadvantage", "Bless", "BlockHealing", "ChangeAllegiance", "ChangeAttackModifier",
        "ChangeCharacterModel", "ChangeCondition", "Choose", "ChooseAbility", "Consume", "ConsumeElements", "ConsumeItems",
        "ControlActor", "Create", "Curse", "Damage", "DeactivateSpawner", "DestroyObstacle", "DestroyObstacleData",
        "DisableCardAction", "Disarm", "DisarmTrap", "DiscardCards", "ExtraTurn", "Fear", "ForgoActionsForCompanion", "GainXP",
        "GiveSupplyCard", "Heal", "HealthReduction", "Immobilize", "Immovable", "ImmunityTo", "ImmunityToAttackTypes",
        "ImprovedShortRest", "IncreaseCardLimit", "Infuse", "Invisible", "Invulnerability", "ItemLock", "Kill", "Loot",
        "LootData", "LoseCards", "LoseGoalChestRewards", "MergedCreateAttack", "MergedDestroyObstacleAttack",
        "MergedDisarmTrapDestroyObstacle", "MergedKillCreate", "MergedMoveAttack", "MergedMoveObstacleAttack", "Move",
        "MoveObstacle", "MoveTrap", "Muddle", "NeutralizeShield", "Null", "NullHex", "NullTargeting",
        "OverrideAugmentAttackType", "PierceInvulnerability", "PlaySong", "Poison", "PreventDamage", "Pull", "Push",
        "RecoverDiscardedCards", "RecoverLostCards", "RecoverResources", "Redirect", "RedistributeDamage", "RefreshItems",
        "RemoveActorFromMap", "RemoveConditions", "Retaliate", "Revive", "Revives", "Shield", "ShuffleModifierDeck", "Sleep",
        "StopFlying", "Strengthen", "Stun", "Summon", "Summons", "Swap", "Teleport", "TeleportData", "TransferDooms", "Trap",
        "Untargetable", "Wound",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Keys whose type has a different name in the game's <c>EAbilityType</c>.</summary>
    private static readonly FrozenDictionary<string, string> Renamed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["AddDoomSlot"] = "AddDoomSlots",
        ["AddModifiersToMonsterDeck"] = "AddModifierToMonsterDeck",
        ["AllowOverheal"] = "Overheal",
        ["ChangeAttackModifier"] = "ChangeModifier",
        ["ConsumeElements"] = "ConsumeElement",
        ["ConsumeItems"] = "ConsumeItemCards",
        ["DestroyObstacleData"] = "DestroyObstacle",
        ["ImmunityToAttackTypes"] = "ImmunityTo",
        ["LootData"] = "Loot",
        ["LoseGoalChestRewards"] = "LoseGoalChestReward",
        ["MergedDisarmTrapDestroyObstacle"] = "MergedDisarmTrapDestroyObstacles",
        ["RefreshItems"] = "RefreshItemCards",
        ["Revives"] = "Revive",
        ["Summons"] = "Summon",
        ["TeleportData"] = "Teleport",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The type this entry sets, or null when the key is a property.</summary>
    public static string? TypeOf(string key, YNode value) => key switch
    {
        ExplicitTypeKey => value is YScalar scalar && scalar.Value.Trim() is { Length: > 0 } name ? name : null,
        // The game's quirk: written as a map, RecoverDiscardedCards recovers *lost* cards.
        "RecoverDiscardedCards" when value is YMapping => "RecoverLostCards",
        _ when TypeKeys.Contains(key) => Renamed.GetValueOrDefault(key, key),
        _ => null,
    };
}
