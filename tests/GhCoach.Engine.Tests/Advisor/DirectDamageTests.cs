using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Direct damage and Kill: no modifier card and no shield (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class DirectDamageTests
{
    private const string Elite = "HoundEliteID";

    private const string Poisoned = "Targeting: All\nFilter:\n  TargetType: Enemy\n  TargetHasNegativeCondition: Poison";

    private const string Weak = "Filter:\n  TargetType: Enemy\n  EnemyType: Normal\n  Health: \"<= 5\"";

    private static readonly BoardMap Row = Map(".......");

    private static BoardFigure Herald(int x = 0) => Player("PlagueheraldID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 5, params string[] conditions) =>
        Monster("OozeID", x, 0, "enemy", conditions) with { Health = health, MaxHealth = 9 };

    private static BoardFigure Hound(int x, int health = 3, params string[] conditions) =>
        Monster(Elite, x, 0, "enemy", conditions) with { Health = health, MaxHealth = 9 };

    private static CardEffect Damage(int amount) => Effect("Damage", amount, targets: -1, rawYaml: Poisoned);

    private static CardEffect Kill() => Effect("Kill", 0, targets: -1, rawYaml: Weak);

    private static Play Aimed(TurnState state, params CardEffect[] half) =>
        LegalPlays.Of(state, [.. half]).First(play => play.Steps.OfType<TargetStep>().All(step => !step.Targets.IsEmpty));

    private static PlayValue ValueOf(TurnState state, params CardEffect[] half) => PlayValues.Of(state, [.. half], Aimed(state, half), []);

    [Fact]
    public void It_reaches_every_poisoned_enemy_across_the_map_and_no_shield_comes_off_it()
    {
        var defences = new MonsterDefences(figure => figure.ClassId == Elite ? new MonsterDefence(2, []) : MonsterDefence.None);
        var state = State(Row, Herald(), Hound(1, 5, "Poison"), Hound(2, 5), Ooze(6, 5, "Poison")).WithDefences(defences);

        var value = ValueOf(state, Damage(2));

        Assert.Equal([(1, 2.0, 0.0), (3, 2.0, 0.0)], value.Hits.Select(hit => (hit.Figure, hit.Damage, hit.KillChance)));
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void Damage_that_reaches_the_health_left_is_a_sure_kill_and_no_more_than_the_health()
    {
        var state = State(Row, Herald(), Ooze(1, 1, "Poison"));

        var value = ValueOf(state, Damage(2));
        var after = HypotheticalBoard.Next(state, value);

        Assert.Equal((1.0, 1.0), (value.Damage, value.Kills));
        Assert.Equal(FigureRole.Player, Assert.Single(after.Live.Figures).Role);
    }

    [Fact]
    public void Nothing_poisoned_leaves_nothing_to_damage()
    {
        var state = State(Row, Herald(), Ooze(1));

        var play = Assert.Single(LegalPlays.Of(state, [Damage(2)]));

        Assert.Empty(Assert.IsType<TargetStep>(Assert.Single(play.Steps)).Targets);
    }

    [Fact]
    public void Damage_after_an_attack_counts_what_the_attack_left()
    {
        var state = State(Row, Herald(), Ooze(1, 3, "Poison"));

        var value = ValueOf(state, Effect("Attack", 1), Damage(2));

        // The attack does 1, and 1 more for the Poison, which leaves 1 for the damage to take.
        Assert.Equal((3.0, 1.0), (value.Damage, value.Kills));
    }

    [Fact]
    public void It_is_said_as_damage_and_the_attack_beside_it_keeps_its_own_hits()
    {
        var state = State(Row, Herald(), Ooze(1, 9, "Poison"));
        var half = new[] { Damage(1), Effect("Attack", 2) };
        var play = Aimed(state, half);

        var steps = GreedyTurn.Describe(state, play, PlayValues.Of(state, [.. half], play, []));

        Assert.StartsWith("deal 1 damage to Ooze", steps[0], StringComparison.Ordinal);
        Assert.StartsWith("attack", steps[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_kill_takes_only_a_normal_enemy_within_its_health_limit()
    {
        var rules = ConditionRules.None with { IsElite = classId => classId == Elite };
        var state = State(Row, Herald(1), Ooze(0, 4), Hound(2)).WithConditionRules(rules);
        var sturdy = State(Row, Herald(1), Ooze(0, 6)).WithConditionRules(rules);

        var value = ValueOf(state, Kill());

        Assert.Equal((1, 4.0, 1.0), Assert.Single(value.Hits.Select(hit => (hit.Figure, hit.Damage, hit.KillChance))));
        Assert.Empty(Assert.IsType<TargetStep>(Assert.Single(Assert.Single(LegalPlays.Of(sturdy, [Kill()])).Steps)).Targets);
    }

    [Fact]
    public void Damage_the_advisor_cannot_aim_is_left_as_not_priced()
    {
        var state = State(Row, Herald(), Ooze(1));
        var half = Effect("Damage", 2, rawYaml: "Filter: Self");

        var play = Assert.Single(LegalPlays.Of(state, [half]));

        Assert.Equal(["Damage"], PlayValues.Of(state, [half], play, []).Unpriced);
    }
}
