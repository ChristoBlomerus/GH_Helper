using GhCoach.Engine.Advisor;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Whom a character's attack, heal or shield can pick (docs/phase-3-plan.md, P3-M3).</summary>
public sealed class TargetingTests
{
    private static (int X, int Y)[] TilesOf(TurnState state, IEnumerable<int> figures) =>
        [.. figures.Select(index => (state.Live.Figures[index].X, state.Live.Figures[index].Y)).OrderBy(t => t.Y).ThenBy(t => t.X)];

    [Fact]
    public void A_melee_attack_reaches_only_the_enemies_next_to_the_attacker()
    {
        var state = State(Map("......"), Player("Axe", 1), Monster("Ooze", 0), Monster("Ooze", 2), Monster("Ooze", 3));

        Assert.Equal([(0, 0), (2, 0)], TilesOf(state, Targeting.Foes(state, state.ActorHex, range: null)));
    }

    [Fact]
    public void A_wall_between_two_neighbours_stops_a_melee_attack()
    {
        var state = State(Map("..11"), Player("Axe", 1), Monster("Ooze", 2));

        Assert.Empty(Targeting.Foes(state, state.ActorHex, range: null));
    }

    [Fact]
    public void A_ranged_attack_reaches_the_enemies_within_its_range()
    {
        var state = State(Map("........"), Player("Axe", 0), Monster("Ooze", 2), Monster("Ooze", 3), Monster("Ooze", 5));

        Assert.Equal([(2, 0), (3, 0)], TilesOf(state, Targeting.Foes(state, state.ActorHex, range: 3)));
    }

    [Fact]
    public void A_ranged_attack_cannot_reach_through_a_wall()
    {
        var state = State(Map("..#..", "..#..", "..#.."), Player("Axe", 0, 1), Monster("Ooze", 4, 1));

        Assert.Empty(Targeting.Foes(state, state.ActorHex, range: 6));
    }

    [Fact]
    public void A_ranged_ability_can_be_aimed_at_any_hex_in_range_and_sight_empty_or_not_but_not_at_the_attackers_own()
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Ooze", 1));

        var hexes = Targeting.Hexes(state, state.ActorHex, range: 2);

        Assert.Equal(2, hexes.Length); // the two hexes in range, one with the ooze on it
        Assert.DoesNotContain(state.ActorHex, hexes);
        Assert.Contains(state.HexOf(1), hexes);
    }

    [Fact]
    public void A_wall_is_not_a_hex_to_aim_at_and_nothing_behind_it_is_in_sight()
    {
        var state = State(Map("..#...."), Player("Axe", 0), Monster("Ooze", 1));

        Assert.Equal([state.HexOf(1)], Targeting.Hexes(state, state.ActorHex, range: 5));
    }

    [Fact]
    public void A_melee_ability_can_be_aimed_only_at_the_hexes_next_to_the_attacker()
    {
        var state = State(Map("....."), Player("Axe", 2));

        Assert.Equal(2, Targeting.Hexes(state, state.ActorHex, range: null).Length);
    }

    [Fact]
    public void An_obstacle_does_not_block_a_ranged_attack()
    {
        var state = State(Map(".O.."), Player("Axe", 0), Monster("Ooze", 2));

        Assert.Single(Targeting.Foes(state, state.ActorHex, range: 2));
    }

    [Fact]
    public void Allies_neutral_figures_and_invisible_enemies_are_not_attack_targets()
    {
        var state = State(
            Map("......"),
            Player("Axe", 2),
            Player("Ally", 1),
            Summon("Wolf", 3),
            Monster("Escort", 4, 0, "ally"),
            Monster("Crate", 0, 0, "neutral"),
            Monster("Ghost", 5, 0, "enemy", "Invisible"));

        Assert.Empty(Targeting.Foes(state, state.ActorHex, range: 4));
    }

    [Fact]
    public void Monsters_of_the_second_enemy_faction_are_attack_targets_too()
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Bandit", 1, 0, "enemy2"));

        Assert.Single(Targeting.Foes(state, state.ActorHex, range: null));
    }

    [Fact]
    public void An_attack_can_be_made_from_another_hex_than_where_the_attacker_stands()
    {
        var state = State(Map("......"), Player("Axe", 0), Monster("Ooze", 4));

        Assert.Single(Targeting.Foes(state, state.Board.HexOf(3, 0), range: null));
    }

    private static (int X, int Y)[] FriendsOf(TurnState state, CardEffect effect) =>
        TilesOf(state, Targeting.Friends(state, state.ActorHex, effect));

    [Fact]
    public void A_heal_with_no_filter_heals_only_the_healer()
    {
        var state = State(Map("...."), Player("Axe", 0), Player("Ally", 1));

        Assert.Equal([0], Targeting.Friends(state, state.ActorHex, Effect("Heal", 2)));
    }

    [Fact]
    public void A_heal_with_a_range_reaches_the_healer_and_the_allies_within_it()
    {
        var state = State(Map("......"), Player("Axe", 0), Player("Ally", 1), Summon("Wolf", 2), Player("Far", 5), Monster("Ooze", 3));

        Assert.Equal([(0, 0), (1, 0), (2, 0)], FriendsOf(state, Effect("Heal", 2, range: 2, rawYaml: "Filter: [Ally, Self]")));
    }

    [Fact]
    public void A_filter_of_allies_only_leaves_the_healer_out_and_one_of_self_only_leaves_the_allies_out()
    {
        var state = State(Map("...."), Player("Axe", 0), Player("Ally", 1));

        Assert.Equal([1], Targeting.Friends(state, state.ActorHex, Effect("Heal", 2, range: 1, rawYaml: "Filter: Ally")));
        Assert.Equal([0], Targeting.Friends(state, state.ActorHex, Effect("Heal", 2, range: 1, rawYaml: "Filter: Self")));
    }

    /// <summary>Maul's bottom: Shield 1 on allies, with no range, which is the allies next to the one who plays it.</summary>
    [Fact]
    public void A_shield_for_allies_with_no_range_reaches_the_adjacent_allies_and_not_yourself()
    {
        var state = State(Map("......"), Player("BeastTyrantID", 2), Player("BruteID", 1), Summon("BeastTyrantBearID", 3), Player("Far", 5));

        Assert.Equal([(1, 0), (3, 0)], FriendsOf(state, Effect("Shield", 1, rawYaml: "Filter: Ally")));
    }

    /// <summary>Energizing Strike's bottom and Elemental Aid's bottom: <c>Targeting: All</c> reaches every ally on the map.</summary>
    [Fact]
    public void An_ability_that_targets_everyone_reaches_every_ally_on_the_map_however_far()
    {
        var state = State(Map("........"), Player("Axe", 0), Player("Near", 1), Player("Far", 7));

        Assert.Equal([(1, 0), (7, 0)], FriendsOf(state, Effect("Heal", 1, rawYaml: "Targeting: All\nFilter: Ally")));
    }

    /// <summary>Ethereal Vines' bottom: only the summons next to the one who plays it.</summary>
    [Fact]
    public void A_filter_for_summons_reaches_only_the_adjacent_summons()
    {
        var state = State(Map("......"), Player("SummonerID", 2), Player("Ally", 1), Summon("RatSwarmID", 3), Summon("RatSwarmID", 5));

        Assert.Equal([(3, 0)], FriendsOf(state, Effect("Shield", 1, rawYaml: "Filter:\n    ActorType: Summon\n    TargetType: Ally\n")));
    }

    /// <summary>A shield for one character, written with no range (card 410).</summary>
    [Fact]
    public void A_filter_for_characters_reaches_only_the_adjacent_characters()
    {
        var state = State(Map("......"), Player("SawbonesID", 2), Player("Ally", 1), Summon("RatSwarmID", 3), Player("Far", 5));

        Assert.Equal([(1, 0)], FriendsOf(state, Effect("Shield", 2, rawYaml: "Filter:\n    TargetType: Ally\n    ActorType: Player\n")));
    }

    [Fact]
    public void A_command_s_allies_are_the_ones_within_its_range()
    {
        var state = State(Map("......"), Player("Axe", 0), Summon("Wolf", 1), Player("Far", 5));

        Assert.Equal([1], Targeting.Allies(state, state.ActorHex, 2));
    }
}
