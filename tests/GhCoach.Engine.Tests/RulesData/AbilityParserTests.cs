using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>The ability type follows the game's own parser (docs/game-internals.md §5.2).</summary>
public sealed class AbilityParserTests
{
    private static Ability Parse(string body) => AbilityParser.Parse("TAbility", Samples.Root(body));

    [Fact]
    public void Properties_after_the_type_do_not_change_it()
    {
        var ability = Parse("Attack: 2\nRange: 3\nTarget: 2\nConditions: [Poison]\nPierce: 1\n");

        Assert.Equal(("Attack", (int?)2), (ability.Type, ability.Amount));
    }

    [Fact]
    public void A_later_type_key_overwrites_an_earlier_one_as_in_the_game()
    {
        var ability = Parse("Attack: 2\nMove: 3\n");

        Assert.Equal(("Move", (int?)3), (ability.Type, ability.Amount));
    }

    [Theory]
    [InlineData("Summon: SentryID", "Summon")]
    [InlineData("Summons: [SentryID]", "Summon")]
    [InlineData("LootData:\n    Range: 1", "Loot")]
    [InlineData("ChangeAttackModifier: 1", "ChangeModifier")]
    [InlineData("AllowOverheal: True", "Overheal")]
    [InlineData("AddDoomSlot: 1", "AddDoomSlots")]
    [InlineData("AddModifiersToMonsterDeck: [Curse]", "AddModifierToMonsterDeck")]
    [InlineData("ConsumeElements: [Fire]", "ConsumeElement")]
    [InlineData("ConsumeItems: 1", "ConsumeItemCards")]
    [InlineData("DestroyObstacleData:\n    Range: 1", "DestroyObstacle")]
    [InlineData("ImmunityToAttackTypes: [Melee]", "ImmunityTo")]
    [InlineData("LoseGoalChestRewards: True", "LoseGoalChestReward")]
    [InlineData("MergedDisarmTrapDestroyObstacle:\n    Range: 1", "MergedDisarmTrapDestroyObstacles")]
    [InlineData("RefreshItems: 1", "RefreshItemCards")]
    [InlineData("Revives: [SentryID]", "Revive")]
    [InlineData("TeleportData:\n    Range: 3", "Teleport")]
    [InlineData("RecoverDiscardedCards: 2", "RecoverDiscardedCards")]
    [InlineData("RecoverDiscardedCards:\n    Strength: 1", "RecoverLostCards")]
    public void Names_the_type_the_game_assigns_to_each_key(string body, string type) =>
        Assert.Equal(type, Parse(body + "\n").Type);

    [Fact]
    public void Reads_an_explicit_ability_type_and_its_strength()
    {
        var ability = Parse("AbilityType: Heal\nStrength: 3\nRange: 2\n");

        Assert.Equal(("Heal", (int?)3), (ability.Type, ability.Amount));
    }

    [Fact]
    public void Leaves_the_amount_empty_when_an_explicit_types_strength_is_not_a_number()
    {
        var ability = Parse("AbilityType: Heal\nStrength: X\n");

        Assert.Equal(("Heal", (int?)null), (ability.Type, ability.Amount));
    }

    [Theory]
    [InlineData("Range: 2\nTarget: 1\n")]
    [InlineData("AbilityType: \nRange: 2\n")]
    [InlineData("AbilityType:\n    Name: Heal\n")]
    public void Flags_an_ability_without_a_type_key(string body)
    {
        var ability = Parse(body);

        Assert.Null(ability.Type);
        Assert.True(ability.HasUnexpectedShape);
    }

    [Fact]
    public void Rejects_an_ability_with_no_fields() =>
        Assert.Throws<RulesDataException>(() => AbilityParser.Parse("TEmpty", new YScalar("")));
}
