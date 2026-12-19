using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData.Model;

/// <summary>A change a consume makes to an ability of the same half or monster card (<c>AbilityOverrides</c>).</summary>
/// <param name="Name">The author-chosen key of the change.</param>
/// <param name="ParentName">The name of the ability it changes; empty when it names none.</param>
/// <param name="Body">The whole change, kept so nothing the advisor does not read is lost.</param>
public sealed record AbilityOverride(string Name, string ParentName, YMapping Body);

/// <summary>
/// What using elements adds to a card half or a monster card (docs/phase-3-completion-plan.md §3o): changes to abilities it has, abilities it
/// adds and elements it infuses. Using it takes every element it names, and <c>Any</c> takes whichever one is there.
/// </summary>
/// <param name="Elements">Element names (<c>Air</c>, <c>Any</c>), at least one.</param>
/// <param name="Infusions">Elements the consume itself infuses.</param>
public sealed record ElementConsume(
    string Name,
    ImmutableArray<string> Elements,
    ImmutableArray<AbilityOverride> Overrides,
    ImmutableArray<Ability> Added,
    ImmutableArray<string> Infusions);
