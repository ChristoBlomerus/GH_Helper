namespace GhCoach.Engine.RulesData.Model;

/// <summary>One entry of an <c>Abilities:</c> block.</summary>
/// <param name="Name">The author-chosen key, e.g. <c>TAttack</c> or <c>Move1</c>.</param>
/// <param name="Type">
/// The ability type as the game names it (<c>EAbilityType</c>), e.g. <c>Attack</c>, <c>Loot</c> for a <c>LootData:</c> key,
/// or the value of <c>AbilityType:</c>. Set by the last type key, as in the game. Null when the body has none.
/// </param>
/// <param name="Amount">The type's number when it has one (<c>Move: 3</c>, <c>Attack: {Amount: 3}</c>, or <c>Strength</c> with an explicit <c>AbilityType</c>). On monster cards it is a delta on base stats.</param>
/// <param name="Body">The whole ability map, kept so no field is lost.</param>
public sealed record Ability(string Name, string? Type, int? Amount, YMapping Body)
{
    /// <summary>True when no key sets the type. The game rejects such an ability.</summary>
    public bool HasUnexpectedShape => Type is null;
}
