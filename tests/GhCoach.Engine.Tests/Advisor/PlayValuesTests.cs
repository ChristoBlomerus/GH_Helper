using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What one play of a card half is worth on a board, before the monsters answer (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class PlayValuesTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight(int x = 0, params string[] conditions) => BoardSketch.Player("KnightID", x, 0, conditions) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 5) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    /// <summary>Half the cards add nothing, half are ×0: a coin flip between the attack and a miss.</summary>
    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static PlayValue Best(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck, Func<Play, bool> pick)
    {
        var play = LegalPlays.Of(state, half).Single(pick);
        return PlayValues.Of(state, half, play, deck);
    }

    private static bool Aims(Play play) => play.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty);

    // ---- attacks ----

    [Fact]
    public void An_attack_with_no_deck_known_does_its_printed_damage_to_each_target()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        var value = Best(state, [BoardSketch.Effect("Attack", 2)], [], Aims);

        var hit = Assert.Single(value.Hits);
        Assert.Equal((1, 2.0, 0.0), (hit.Figure, hit.Damage, hit.KillChance));
        Assert.Equal(2.0, value.Damage);
    }

    [Fact]
    public void Damage_beyond_what_the_target_has_left_is_not_damage_and_a_sure_kill_is_one()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, health: 1));

        var value = Best(state, [BoardSketch.Effect("Attack", 3)], [], Aims);

        Assert.Equal((1.0, 1.0), (value.Damage, value.Kills));
    }

    [Fact]
    public void The_modifier_deck_makes_damage_an_expectation_and_a_kill_a_chance()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1, health: 3));

        var value = Best(state, [BoardSketch.Effect("Attack", 4)], CoinFlip, Aims);

        Assert.Equal(1.5, value.Damage, precision: 9);
        Assert.Equal(0.5, value.Kills, precision: 9);
    }

    [Fact]
    public void A_strengthened_attacker_draws_two_and_keeps_the_better()
    {
        var state = BoardSketch.State(Row, Knight(conditions: "Strengthen"), Ooze(1, health: 10));

        var value = Best(state, [BoardSketch.Effect("Attack", 4)], CoinFlip, Aims);

        Assert.Equal(4.0, value.Damage, precision: 9);
    }

    [Fact]
    public void An_attack_on_two_targets_adds_up_both()
    {
        var state = BoardSketch.State(Row, Knight(1), Ooze(0), Ooze(2));

        var value = Best(state, [BoardSketch.Effect("Attack", 2, targets: 2)], [], play => play.Steps.OfType<TargetStep>().Any(step => step.Targets.Length == 2));

        Assert.Equal(4.0, value.Damage);
        Assert.Equal(2, value.Hits.Length);
    }

    [Fact]
    public void An_attack_left_out_is_worth_nothing()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));

        var value = Best(state, [BoardSketch.Effect("Attack", 2)], [], play => !Aims(play));

        Assert.Equal((0.0, 0.0), (value.Damage, value.Kills));
        Assert.Empty(value.Hits);
    }

    // ---- helping ----

    [Fact]
    public void A_heal_is_worth_the_health_that_was_missing_not_more()
    {
        var hurt = BoardSketch.Player("TankID", 1) with { Health = 6, MaxHealth = 8 };
        var state = BoardSketch.State(Row, Knight(), hurt);

        var value = Best(state, [BoardSketch.Effect("Heal", 5, range: 2, filter: ["Ally"])], [], Aims);

        var heal = Assert.Single(value.Heals);
        Assert.Equal((1, 2), (heal.Figure, heal.Amount));
        Assert.Equal(2.0, value.Healing);
    }

    [Fact]
    public void A_heal_on_a_figure_whose_most_health_is_unknown_is_worth_what_is_printed()
    {
        var unknown = BoardSketch.Player("TankID", 1) with { Health = 6 };
        var state = BoardSketch.State(Row, Knight(), unknown);

        var value = Best(state, [BoardSketch.Effect("Heal", 3, range: 2, filter: ["Ally"])], [], Aims);

        Assert.Equal(3.0, value.Healing);
    }

    [Fact]
    public void A_shield_is_kept_with_whom_it_covers_for_the_turn_to_set_against_the_damage_coming()
    {
        var state = BoardSketch.State(Row, Knight(), BoardSketch.Player("TankID", 1) with { Health = 8, MaxHealth = 8 });

        var value = Best(state, [BoardSketch.Effect("Shield", 2, range: 2, filter: ["Ally"])], [], play => play.Steps.OfType<TargetStep>().Any(step => step.Targets.SequenceEqual([1])));

        var shield = Assert.Single(value.Shields);
        Assert.Equal((1, 2), (shield.Figure, shield.Amount));
    }

    // ---- moving and what is not priced ----

    [Fact]
    public void A_move_is_worth_nothing_by_itself_and_says_where_it_ends()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(5));

        var play = LegalPlays.Of(state, [BoardSketch.Effect("Move", 2)]).Single(p => p.Steps.OfType<MoveStep>().Single().To == 2);
        var value = PlayValues.Of(state, [BoardSketch.Effect("Move", 2)], play, []);

        Assert.Equal(2, value.EndHex);
        Assert.Equal((0.0, 0.0, 0.0), (value.Damage, value.Healing, value.Kills));
    }

    [Fact]
    public void A_move_then_an_attack_hits_from_where_the_move_ended()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(3));
        var half = ImmutableArray.Create(BoardSketch.Effect("Move", 2), BoardSketch.Effect("Attack", 2));

        var value = Best(state, half, [], play => play.Steps.OfType<MoveStep>().Single().To == 2 && Aims(play));

        Assert.Equal(2.0, value.Damage);
        Assert.Equal(2, value.EndHex);
    }

    [Fact]
    public void An_effect_with_no_price_is_listed_once_so_the_advisor_can_say_what_it_left_out()
    {
        var state = BoardSketch.State(Row, Knight(), Ooze(1));
        var half = ImmutableArray.Create(BoardSketch.Effect("Poison", 0), BoardSketch.Effect("Poison", 0), BoardSketch.Effect("Attack", 2));

        var value = Best(state, half, [], Aims);

        Assert.Equal(["Poison"], value.Unpriced);
    }
}
