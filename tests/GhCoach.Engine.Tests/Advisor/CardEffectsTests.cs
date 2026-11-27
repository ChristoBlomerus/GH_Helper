using GhCoach.Engine.Advisor;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

public sealed class CardEffectsTests
{
    private static AbilityCard Charge => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge));

    private static AbilityCard Bulwark => AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardBulwark));

    [Fact]
    public void An_attack_has_its_amount_and_its_pierce()
    {
        var attack = Assert.Single(CardEffects.Of(Charge.Top));

        Assert.Equal(("Attack", 2, 1), (attack.Type, attack.Amount, attack.Pierce));
        Assert.False(attack.Jump);
        Assert.Null(attack.Range);
    }

    [Fact]
    public void A_merged_ability_keeps_its_parts_in_order()
    {
        var merged = Assert.Single(CardEffects.Of(Charge.Bottom));

        Assert.Equal("MergedMoveAttack", merged.Type);
        Assert.Equal(["Move", "Attack"], merged.Parts.Select(part => part.Type));
        var move = merged.Parts[0];
        Assert.Equal((3, true), (move.Amount, move.Jump));
        Assert.Equal(1, merged.Parts[1].Amount);
    }

    [Fact]
    public void A_heal_has_its_range_and_who_it_can_target()
    {
        var heal = Assert.Single(CardEffects.Of(Bulwark.Bottom));

        Assert.Equal(("Heal", 3, 1), (heal.Type, heal.Amount, heal.Range));
        Assert.Equal(["Ally", "Self"], heal.Filter);
    }

    [Fact]
    public void An_ability_that_lasts_says_for_how_long()
    {
        var retaliate = Assert.Single(CardEffects.Of(Bulwark.Top));

        Assert.Equal(("Retaliate", 1, "Round"), (retaliate.Type, retaliate.Amount, retaliate.Duration));
        Assert.Null(Assert.Single(CardEffects.Of(Charge.Top)).Duration);
    }

    [Fact]
    public void An_ability_keeps_its_author_given_name_and_its_whole_body()
    {
        var attack = Assert.Single(CardEffects.Of(Charge.Top));

        Assert.Equal("TAttack", attack.Name);
        Assert.NotNull(attack.Raw["Attack"]);
    }

    [Fact]
    public void Flying_and_targets_are_read_from_where_the_game_puts_them()
    {
        var yaml = Samples.Lf(Samples.AbilityCardCharge).Replace(
            "            TAttack:\n                Attack:\n                    Amount: 2\n",
            "            TAttack:\n                Target: 3\n                Range: 4\n                Attack:\n                    Amount: 2\n                    Fly: True\n",
            StringComparison.Ordinal);

        var attack = Assert.Single(CardEffects.Of(AbilityCardParser.Parse(Samples.Root(yaml)).Top));

        Assert.Equal((true, 3, 4), (attack.Fly, attack.Targets, attack.Range));
    }

    [Fact]
    public void A_value_that_is_not_a_number_is_left_out_and_does_not_throw()
    {
        var yaml = Samples.Lf(Samples.AbilityCardCharge).Replace("Pierce: 1\n", "Pierce: lots\n", StringComparison.Ordinal);

        var attack = Assert.Single(CardEffects.Of(AbilityCardParser.Parse(Samples.Root(yaml)).Top));

        Assert.Equal(("Attack", 2, 0), (attack.Type, attack.Amount, attack.Pierce));
    }

    [Fact]
    public void A_type_the_game_names_differently_from_its_key_still_finds_its_own_map()
    {
        // The key is MergedDisarmTrapDestroyObstacle; the game's type is MergedDisarmTrapDestroyObstacles.
        var abilities = Samples.Root(
            "Abilities:\n    BTrap:\n        MergedDisarmTrapDestroyObstacle:\n            Abilities:\n                BDisarm:\n                    DisarmTrap:\n                        Amount: 1\n                BDestroy:\n                    DestroyObstacle:\n                        Amount: 1\n");

        var merged = CardEffects.From(Assert.Single(AbilityParser.ParseAll(abilities.Map("Abilities"))));

        Assert.Equal("MergedDisarmTrapDestroyObstacles", merged.Type);
        Assert.Equal(["DisarmTrap", "DestroyObstacle"], merged.Parts.Select(part => part.Type));
    }

    [Fact]
    public void An_empty_half_has_no_effects()
    {
        Assert.Empty(CardEffects.Of(CardHalf.Empty));
    }

    [Fact]
    public void An_ability_with_no_type_is_kept_as_other_so_nothing_is_lost()
    {
        var yaml = Samples.Lf(Samples.AbilityCardCharge).Replace(
            "            TAttack:\n                Attack:\n                    Amount: 2\n",
            "            TAttack:\n                Mystery:\n                    Amount: 2\n", StringComparison.Ordinal);

        var effect = Assert.Single(CardEffects.Of(AbilityCardParser.Parse(Samples.Root(yaml)).Top));

        Assert.Equal(("Other", 0), (effect.Type, effect.Amount));
    }
}
