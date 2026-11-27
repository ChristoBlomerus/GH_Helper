using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Every way one card half can be played on the board (docs/phase-3-plan.md, P3-M3).</summary>
public sealed class LegalPlaysTests
{
    private static (int X, int Y) EndOf(TurnState state, Play play) => state.Board.TileOf(play.EndHex);

    private static ImmutableArray<int> Attacked(Play play) =>
        [.. play.Steps.OfType<TargetStep>().Where(step => step.Type == "Attack").SelectMany(step => step.Targets).Order()];

    [Fact]
    public void A_move_then_attack_attacks_from_where_the_move_ended()
    {
        var state = State(Map("......"), Player("Axe", 0), Monster("Ooze", 4));

        var plays = LegalPlays.Of(state, [Effect("Move", 3), Effect("Attack", 2)]);

        var hits = plays.Where(play => Attacked(play).Length > 0).ToList();
        Assert.NotEmpty(hits);
        Assert.All(hits, play => Assert.Equal((3, 0), EndOf(state, play)));
    }

    [Fact]
    public void An_attack_then_move_attacks_from_where_the_attacker_started()
    {
        var state = State(Map("......"), Player("Axe", 1), Monster("Ooze", 0));

        var attackFirst = LegalPlays.Of(state, [Effect("Attack", 2), Effect("Move", 2)]);
        var moveFirst = LegalPlays.Of(state, [Effect("Move", 2), Effect("Attack", 2)]);

        Assert.Equal([(1, 0), (2, 0), (3, 0)], attackFirst.Where(p => Attacked(p).Length > 0).Select(p => EndOf(state, p)).Order());
        Assert.Equal([(1, 0)], moveFirst.Where(p => Attacked(p).Length > 0).Select(p => EndOf(state, p)));
    }

    [Fact]
    public void Every_ability_may_be_left_out()
    {
        var state = State(Map("......"), Player("Axe", 0), Monster("Ooze", 1));

        var plays = LegalPlays.Of(state, [Effect("Move", 3), Effect("Attack", 2)]);

        Assert.Contains(plays, play => play.EndHex == state.ActorHex && Attacked(play).IsEmpty);
    }

    [Fact]
    public void An_attack_on_two_targets_offers_each_one_and_both()
    {
        var state = State(Map("......"), Player("Axe", 1), Monster("Ooze", 0), Monster("Ooze", 2));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, targets: 2)]);

        Assert.Equal(["", "1", "1,2", "2"], plays.Select(play => string.Join(",", Attacked(play))).Order());
    }

    [Fact]
    public void An_attack_on_every_target_in_range_hits_them_all_together()
    {
        var state = State(Map("......"), Player("Axe", 1), Monster("Ooze", 0), Monster("Ooze", 2));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, targets: -1)]);

        Assert.Equal(["", "1,2"], plays.Select(play => string.Join(",", Attacked(play))).Order());
    }

    [Fact]
    public void A_heal_offers_each_friend_it_can_reach()
    {
        var state = State(Map("......"), Player("Axe", 0), Player("Ally", 1));

        var plays = LegalPlays.Of(state, [Effect("Heal", 2, range: 2, filter: ["Ally", "Self"])]);

        var healed = plays.Select(play => play.Steps.OfType<TargetStep>().Single().Targets).Select(t => string.Join(",", t)).Order();
        Assert.Equal(["", "0", "1"], healed);
    }

    private static string[] Sets(ImmutableArray<Play> plays) =>
        [.. plays.Select(play => string.Join(",", play.Steps.OfType<TargetStep>().Single().Targets))];

    /// <summary>Energizing Strike's bottom: Heal 1 on every ally, at any distance, all at once.</summary>
    [Fact]
    public void A_heal_on_every_ally_on_the_map_takes_them_all_together()
    {
        var state = State(Map("........"), Player("Axe", 0), Player("Near", 1, 0), Player("Far", 7, 0, "Wound"));
        var heal = Effect("Heal", 1, targets: -1, rawYaml: "Targeting: All\nFilter: Ally");

        var plays = LegalPlays.Of(state, [heal]);

        Assert.Equal(["1,2", ""], Sets(plays));
    }

    /// <summary>Elemental Aid's bottom: any one ally on the map, however far.</summary>
    [Fact]
    public void A_heal_that_targets_anyone_but_has_no_count_takes_one_of_them()
    {
        var state = State(Map("........"), Player("Axe", 0), Player("Near", 1), Player("Far", 7));

        var plays = LegalPlays.Of(state, [Effect("Heal", 2, rawYaml: "Targeting: All\nFilter: Ally")]);

        Assert.Equal(["1", "2", ""], Sets(plays).Order(StringComparer.Ordinal).OrderBy(set => set.Length == 0));
    }

    /// <summary>Patch Fur's top: an aura of Shield 1 on every summon on your side, wherever it stands, with no target count of its own.</summary>
    [Fact]
    public void An_aura_over_the_whole_map_shields_every_figure_its_own_filter_passes_at_once()
    {
        var state = State(Map("........"), Player("BeastTyrantID", 0), Summon("BeastTyrantBearID", 3), Summon("RatSwarmID", 7), Player("BruteID", 1));
        var patchFur = Effect(
            "Shield",
            1,
            filter: ["Self"],
            rawYaml: "Filter: Self\nActiveBonus:\n    Duration: Round\n    IsAura: True\n    AuraTargeting: All\n    AuraFilter:\n        ActorType: Summon\n        TargetType: Ally\n");

        var plays = LegalPlays.Of(state, [patchFur]);

        Assert.Equal(["1,2", ""], Sets(plays));
    }

    [Fact]
    public void An_aura_with_a_range_reaches_only_those_within_it()
    {
        var state = State(Map("........"), Player("SoothsingerID", 0), Player("Near", 3), Player("Far", 5));
        var aura = Effect("Shield", 2, range: 3, rawYaml: "Filter: Self\nActiveBonus:\n    Duration: Round\n    IsAura: True\n    AuraFilter: [Ally]\n");

        Assert.Equal(["1", ""], Sets(LegalPlays.Of(state, [aura])));
    }

    [Fact]
    public void A_filter_the_advisor_does_not_read_leaves_the_ability_as_printed_and_says_which()
    {
        var state = State(Map("...."), Player("SawbonesID", 0), Player("Axe", 1));
        var heal = Effect("Heal", 2, range: 1, rawYaml: "Filter:\n    TargetType: [Self, Ally]\n    CasterAdjacentAllies: \"> 0\"\n");

        var play = Assert.Single(LegalPlays.Of(state, [heal]));

        var step = Assert.IsType<UnchosenStep>(Assert.Single(play.Steps));
        Assert.Equal("a filter the advisor does not read: CasterAdjacentAllies", step.Reason);
    }

    [Fact]
    public void A_shield_with_no_range_protects_the_one_who_plays_it()
    {
        var state = State(Map("...."), Player("Axe", 0), Player("Ally", 1));

        var plays = LegalPlays.Of(state, [Effect("Shield", 1)]);

        Assert.Contains(plays, play => play.Steps.OfType<TargetStep>().Single().Targets.SequenceEqual([0]));
        Assert.DoesNotContain(plays, play => play.Steps.OfType<TargetStep>().Single().Targets.Contains(1));
    }

    [Theory]
    [InlineData("Shield")]
    [InlineData("Retaliate")]
    public void A_shield_or_retaliate_is_offered_played_before_it_is_left_out(string type)
    {
        // Ties between plays go to the one offered first. Playing either costs nothing and what it is worth rests on a forecast, so a tie
        // must not be settled by leaving it out.
        var state = State(Map("...."), Player("Axe", 0), Player("Ally", 1));

        var plays = LegalPlays.Of(state, [Effect(type, 1)]);

        var targets = plays.Select(play => string.Join(",", play.Steps.OfType<TargetStep>().Single().Targets));
        Assert.Equal(["0", ""], targets);
    }

    [Fact]
    public void A_heal_and_an_attack_are_offered_left_out_first_because_an_empty_one_is_worth_nothing()
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Ooze", 1));

        var heals = LegalPlays.Of(state, [Effect("Heal", 2)]);
        var attacks = LegalPlays.Of(state, [Effect("Attack", 2)]);

        Assert.Empty(Assert.IsType<TargetStep>(heals[0].Steps[0]).Targets);
        Assert.Empty(Assert.IsType<TargetStep>(attacks[0].Steps[0]).Targets);
    }

    [Fact]
    public void A_disarmed_figure_cannot_attack_and_a_stunned_one_does_nothing()
    {
        var disarmed = State(Map("...."), Player("Axe", 0, 0, "Disarm"), Monster("Ooze", 1));
        var stunned = State(Map("...."), Player("Axe", 0, 0, "Stun"), Monster("Ooze", 1));

        Assert.All(LegalPlays.Of(disarmed, [Effect("Move", 2), Effect("Attack", 2)]), play => Assert.Empty(Attacked(play)));
        var only = Assert.Single(LegalPlays.Of(stunned, [Effect("Move", 2), Effect("Attack", 2)]));
        Assert.Equal(stunned.ActorHex, only.EndHex);
        Assert.Empty(Attacked(only));
    }

    [Fact]
    public void Attacks_along_a_line_or_a_path_and_effects_without_a_choice_are_listed_as_played_as_printed()
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Ooze", 1));

        var line = Assert.Single(LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: "MultiPassAttack: True\nAttack: 2\n")]));
        var path = Assert.Single(LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: "AllTargetsOnMovePath: True\nAttack: 2\n")]));
        var loot = Assert.Single(LegalPlays.Of(state, [Effect("Loot", 1)]));

        var lineStep = Assert.IsType<UnchosenStep>(Assert.Single(line.Steps));
        Assert.Equal("Attack", lineStep.Type);
        Assert.Contains("line", lineStep.Reason, StringComparison.Ordinal);
        Assert.Contains("path", Assert.IsType<UnchosenStep>(Assert.Single(path.Steps)).Reason, StringComparison.Ordinal);
        Assert.Equal("Loot", Assert.IsType<UnchosenStep>(Assert.Single(loot.Steps)).Type);
    }

    [Theory]
    [InlineData("MultiPassAttack: False\nAttack: 2\n")]
    [InlineData("AllTargetsOnMovePath: False\nAttack: 2\n")]
    public void An_attack_that_says_it_is_not_along_a_line_or_a_path_is_aimed_like_any_other(string yaml)
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Ooze", 1));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: yaml)]);

        Assert.Equal(["", "1"], plays.Select(play => string.Join(",", Attacked(play))).Order());
    }

    private const string Triangle = "AreaEffect: \"0,0,G|2,0,R|1,1,R\"\nAttack: 2\n";

    private static string[] Victims(IEnumerable<Play> plays) => [.. plays.Select(play => string.Join(",", Attacked(play))).Distinct().Order()];

    [Fact]
    public void An_area_attack_around_the_attacker_hits_the_enemies_in_its_pattern_turned_every_way()
    {
        // The pattern is the attacker and its east and south-east neighbours (odd rows sit half a hex to the right). Turned, it takes in
        // each pair of neighbours next to each other: with an enemy on each of those two sides, the pattern as drawn hits both.
        var state = State(Map("....", "...."), Player("Axe", 0, 0), Monster("Ooze", 1, 0), Monster("Ooze", 0, 1), Monster("Ooze", 3, 1));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: Triangle)]);

        Assert.Equal(["", "1", "1,2", "2"], Victims(plays));
    }

    /// <summary>
    /// Cards write the hex an enhancement could add as <c>E</c>; the game leaves it out of the area until a card is enhanced
    /// (<c>CardProcessingShared.CreateArea</c>). On three neighbours in a row, a pattern of two beside each other never takes all three.
    /// </summary>
    [Fact]
    public void A_hex_kept_for_an_enhancement_is_not_part_of_the_area()
    {
        // The actor on an odd row; the enemies east, south-east and south-west of it.
        var state = State(Map("....", "....", "...."), Player("Axe", 1, 1), Monster("Ooze", 2, 1), Monster("Ooze", 2, 2), Monster("Ooze", 1, 2));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: "AreaEffect: \"0,0,G|2,0,R|1,1,R|-1,1,E\"\nAttack: 2\n")]);

        Assert.Equal(["", "1", "1,2", "2,3", "3"], Victims(plays));
    }

    [Fact]
    public void A_ranged_triangle_with_an_enhancement_hex_hits_at_most_three()
    {
        // Four enemies in a diamond: the triangle takes three of them at most.
        var state = State(
            Map("......", "......"),
            Player("Axe", 0, 0), Monster("Ooze", 2, 0), Monster("Ooze", 3, 0), Monster("Ooze", 2, 1), Monster("Ooze", 1, 1));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, range: 4, rawYaml: "AreaEffect: \"0,0,R|2,0,R|1,1,R|-1,1,E\"\nAttack: 2\n")]);

        Assert.Equal(3, plays.Max(play => Attacked(play).Length));
    }

    [Fact]
    public void An_area_attack_hits_only_enemies_never_the_friends_in_its_pattern()
    {
        var state = State(Map("....", "...."), Player("Axe", 0, 0), Player("Ally", 1, 0), Monster("Ooze", 0, 1));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: Triangle)]);

        Assert.Equal(["", "2"], Victims(plays));
    }

    [Fact]
    public void An_invisible_enemy_is_not_hit_by_an_area_attack_either()
    {
        var state = State(Map("....", "...."), Player("Axe", 0, 0), Monster("Ooze", 1, 0, "enemy", "Invisible"), Monster("Ooze", 0, 1));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: Triangle)]);

        Assert.Equal(["", "2"], Victims(plays));
    }

    [Fact]
    public void A_ranged_area_attack_is_placed_with_a_hex_in_range_and_takes_in_those_beside_it_that_are_out_of_range()
    {
        // Two hexes side by side, placed anywhere with one of them in range: the enemy at distance 3 can be hit alone or with the one
        // beside it (distance 4, out of range on its own), but the farther one can't be picked by itself.
        var state = State(Map("........"), Player("Axe", 0, 0), Monster("Ooze", 3, 0), Monster("Ooze", 4, 0));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, range: 3, rawYaml: "AreaEffect: \"0,0,R|2,0,R\"\nAttack: 2\n")]);

        Assert.Equal(["", "1", "1,2"], Victims(plays));
    }

    [Fact]
    public void A_ranged_area_pattern_can_have_only_an_empty_hex_in_range_and_still_hit_the_enemy_beside_it()
    {
        // Seen on a real half (Plagueherald, Vile Pestilence: range 2, a flower of seven hexes): the enemies hit stood at 3 and 4, with
        // nobody in range. Placed with one hex on the empty hex at distance 2, the pair takes in the enemy at 3; the one at 4 is too far.
        var state = State(Map("........"), Player("Axe", 0, 0), Monster("Ooze", 3, 0), Monster("Ooze", 4, 0));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, range: 2, rawYaml: "AreaEffect: \"0,0,R|2,0,R\"\nAttack: 2\n")]);

        Assert.Equal(["", "1"], Victims(plays));
    }

    [Fact]
    public void A_hex_behind_a_wall_is_not_in_range_to_place_a_pattern_on()
    {
        var state = State(Map("..#...."), Player("Axe", 0, 0), Monster("Ooze", 3, 0), Monster("Ooze", 4, 0));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, range: 5, rawYaml: "AreaEffect: \"0,0,R|2,0,R\"\nAttack: 2\n")]);

        Assert.Equal([""], Victims(plays));
    }

    [Fact]
    public void A_free_area_pattern_with_nothing_of_it_in_range_has_no_attack()
    {
        var state = State(Map("........"), Player("Axe", 0, 0), Monster("Ooze", 6, 0));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, range: 3, rawYaml: "AreaEffect: \"0,0,R|2,0,R\"\nAttack: 2\n")]);

        Assert.Equal([""], Victims(plays));
    }

    [Fact]
    public void A_disarmed_figure_places_no_area_attack()
    {
        var state = State(Map("....", "...."), Player("Axe", 0, 0, "Disarm"), Monster("Ooze", 1, 0));

        var plays = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: Triangle)]);

        Assert.Equal([""], Victims(plays));
    }

    [Fact]
    public void An_area_attack_is_one_ability_aimed_so_it_is_priced_by_who_it_hits()
    {
        var state = State(Map("....", "...."), Player("Axe", 0, 0), Monster("Ooze", 1, 0), Monster("Ooze", 0, 1));

        var both = LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: Triangle)]).First(play => Attacked(play).Length == 2);

        var step = Assert.IsType<TargetStep>(Assert.Single(both.Steps));
        Assert.Equal(("Attack", 2), (step.Type, step.Amount));
    }

    [Fact]
    public void An_area_pattern_that_is_not_a_list_of_hexes_is_played_as_printed_with_the_reason()
    {
        var state = State(Map("...."), Player("Axe", 0), Monster("Ooze", 1));

        var play = Assert.Single(LegalPlays.Of(state, [Effect("Attack", 2, rawYaml: "AreaEffect: Line\nAttack: 2\n")]));

        var step = Assert.IsType<UnchosenStep>(Assert.Single(play.Steps));
        Assert.Contains("pattern", step.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_merged_ability_is_played_part_by_part()
    {
        var state = State(Map("......"), Player("Axe", 0), Monster("Ooze", 4));
        var merged = new CardEffect("BMoveAttack", "MergedMoveAttack", 0, null, null, 0, false, false, [], null, [Effect("Move", 3), Effect("Attack", 2)], YMapping.Empty);

        var hits = LegalPlays.Of(state, [merged]).Where(play => Attacked(play).Length > 0).ToList();

        Assert.Equal([(3, 0)], hits.Select(play => EndOf(state, play)));
    }

    [Fact]
    public void The_default_actions_are_an_attack_two_and_a_move_two()
    {
        var top = Assert.Single(LegalPlays.DefaultTop);
        var bottom = Assert.Single(LegalPlays.DefaultBottom);

        Assert.Equal(("Attack", 2, null), (top.Type, top.Amount, top.Range));
        Assert.Equal(("Move", 2), (bottom.Type, bottom.Amount));
    }
}
