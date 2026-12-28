using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Which ability cards leave a shield for the round that reaches the allies around their owner (docs/phase-4-play-plan.md §4m M3). The shape is the
/// Tinkerer's Flamethrower bottom: a Shield of the owner with an <c>ActiveBonus</c> that is an aura for the round whose filter names the allies.
/// </summary>
public sealed class ShieldAuraTests
{
    private static AbilityCard Card(string top, string bottom = "BMove:\n                Move: 3") =>
        AbilityCardParser.Parse(YamlReader.Parse(
            $"Parser: AbilityCard\nID: 32\nCharacter: TinkererID\nName: $Card32$\nLevel: 1\nInitiative: 10\nDiscard: [Discard, Lost]\nData:\n    Top:\n        Abilities:\n            {top}\n    Bottom:\n        Abilities:\n            {bottom}\n").Root);

    private const string Flamethrower =
        "BShield:\n                Shield:\n                    Amount: 1\n                Range: 1\n                Filter: [Self]\n                ActiveBonus:\n                    Duration: Round\n                    IsAura: True\n                    AuraFilter: [Self, Ally]";

    [Fact]
    public void A_shield_with_a_round_aura_that_reaches_allies_is_a_shield_aura() =>
        Assert.True(ShieldAura.Has(Card("TAttack:\n                Attack: 3", Flamethrower)));

    [Fact]
    public void An_aura_on_the_top_half_counts_too() =>
        Assert.True(ShieldAura.Has(Card(Flamethrower.Replace("BShield", "TShield", StringComparison.Ordinal))));

    [Fact]
    public void An_aura_for_the_owner_alone_reaches_nobody_else() =>
        Assert.False(ShieldAura.Has(Card("TAttack:\n                Attack: 3", Flamethrower.Replace("[Self, Ally]", "[Self]", StringComparison.Ordinal))));

    [Fact]
    public void A_shield_without_an_aura_is_not_one() =>
        Assert.False(ShieldAura.Has(Card("TAttack:\n                Attack: 3", "BShield:\n                Shield: 2\n                Filter: [Self]")));

    [Fact]
    public void An_aura_that_is_not_a_shield_is_not_a_shield_aura() =>
        Assert.False(ShieldAura.Has(Card("TAttack:\n                Attack: 3", Flamethrower.Replace("Shield:\n                    Amount: 1", "Heal:\n                    Amount: 1", StringComparison.Ordinal))));

    [Fact]
    public void An_aura_that_does_not_last_the_round_is_not_read() =>
        Assert.False(ShieldAura.Has(Card("TAttack:\n                Attack: 3", Flamethrower.Replace("Duration: Round", "Duration: Persistent", StringComparison.Ordinal))));
}
