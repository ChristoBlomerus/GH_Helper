using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>Each objective becomes a need (docs/phase-2-m5-plan.md §3.3): damage to deal, rounds to survive, or a deadline that ends the race.</summary>
public sealed class ObjectiveModelTests
{
    private static LiveObjective Obj(
        string type,
        bool win = true,
        bool complete = false,
        bool unable = false,
        bool optional = false,
        bool alone = false,
        bool despite = false,
        double? fraction = null,
        int? reach = null,
        bool fromActivation = false,
        int? activated = null,
        int? current = null,
        int? target = null) =>
        new(type, win, complete, unable, optional, alone, despite, fraction, reach, fromActivation, activated, current, target);

    private static ObjectiveContext Ctx(
        int round = 1,
        double enemyHealth = 0,
        int visible = 0,
        double? meanMax = null,
        int kills = 0,
        double bossHealth = 0,
        int bosses = 0,
        double? objectHealth = null) =>
        new(round, enemyHealth, visible, meanMax, kills, bossHealth, bosses, objectHealth);

    private static ObjectiveAssessment Assess(ObjectiveContext context, params LiveObjective[] objectives) =>
        ObjectiveModel.Assess(objectives, context);

    [Fact]
    public void Objectives_not_known_assume_the_usual_kill_everything_win()
    {
        var assessment = ObjectiveModel.Assess(null, Ctx(enemyHealth: 17));

        var need = Assert.Single(assessment.Wins);
        Assert.Equal((true, "KillAllEnemies", NeedKind.Damage, 17.0), (assessment.Assumed, need.Type, need.Kind, need.Amount));
        Assert.Equal("KillAllEnemies", Assert.Single(assessment.Statuses).Type);
    }

    [Fact]
    public void Kill_everything_needs_the_health_of_the_enemies_in_view()
    {
        var assessment = Assess(Ctx(enemyHealth: 17), Obj("KillAllEnemies"));

        Assert.Equal((false, 17.0), (assessment.Assumed, assessment.Wins.Single().Amount));
    }

    [Fact]
    public void Kill_everything_scales_up_for_enemies_the_bar_says_are_still_out_of_view()
    {
        // 4 kills made half the bar, so 8 enemies in all and 4 to go. Two are in view; two more are not, at about 6 health each.
        var assessment = Assess(Ctx(enemyHealth: 10, visible: 2, meanMax: 6, kills: 4), Obj("KillAllEnemies", fraction: 0.5));

        Assert.Equal(10 + 2 * 6.0, assessment.Wins.Single().Amount, 9);
    }

    [Fact]
    public void Kill_everything_adds_nothing_when_the_bar_says_everything_is_in_view()
    {
        var assessment = Assess(Ctx(enemyHealth: 10, visible: 4, meanMax: 6, kills: 4), Obj("KillAllEnemies", fraction: 0.5));

        Assert.Equal(10.0, assessment.Wins.Single().Amount);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void Kill_everything_adds_nothing_before_the_bar_has_moved_or_once_it_is_full(double? fraction)
    {
        var assessment = Assess(Ctx(enemyHealth: 10, visible: 2, meanMax: 6, kills: 4), Obj("KillAllEnemies", fraction: fraction));

        Assert.Equal(10.0, assessment.Wins.Single().Amount);
    }

    [Fact]
    public void The_bar_is_the_kill_objectives_progress()
    {
        var status = Assess(Ctx(), Obj("KillAllEnemies", fraction: 0.375)).Statuses.Single();

        Assert.Equal((0.375, true), (status.Progress, status.Modelled));
    }

    [Fact]
    public void Killing_every_boss_needs_the_health_of_the_bosses_in_view()
    {
        var assessment = Assess(Ctx(bossHealth: 30, bosses: 1), Obj("KillAllBosses"));

        Assert.Equal((NeedKind.Damage, 30.0), (assessment.Wins.Single().Kind, assessment.Wins.Single().Amount));
    }

    [Fact]
    public void Destroying_objects_needs_the_health_of_those_still_standing()
    {
        var assessment = Assess(Ctx(objectHealth: 4), Obj("DestroyXObjects", current: 2, target: 5));

        var status = assessment.Statuses.Single();
        Assert.Equal((NeedKind.Damage, 12.0), (assessment.Wins.Single().Kind, assessment.Wins.Single().Amount));
        Assert.Equal((0.4, "2 of 5"), (status.Progress, status.Detail));
    }

    [Fact]
    public void Destroying_objects_is_unmodelled_when_none_is_in_view()
    {
        var assessment = Assess(Ctx(objectHealth: null), Obj("DestroyXObjects", current: 2, target: 5));

        Assert.Equal(NeedKind.Unmodelled, assessment.Wins.Single().Kind);
    }

    [Fact]
    public void Reaching_a_round_is_a_need_to_survive_that_many_rounds()
    {
        var assessment = Assess(Ctx(round: 6), Obj("ReachRound", reach: 10));

        var status = assessment.Statuses.Single();
        Assert.Equal((NeedKind.Survive, 5.0), (assessment.Wins.Single().Kind, assessment.Wins.Single().Amount));
        Assert.Equal(("round 6 of 10", 0.5, true), (status.Detail, status.Progress, status.Modelled));
    }

    [Fact]
    public void Reaching_the_goal_says_how_many_are_there_and_how_far_the_furthest_has_to_walk()
    {
        var assessment = Assess(Ctx(round: 3) with { ReachRounds = 3 }, Obj("ActorReachPosition", current: 2, target: 4));

        var status = assessment.Statuses.Single();
        Assert.Equal((0.5, "2 of 4 at the goal, about 3 rounds' walk"), (status.Progress, status.Detail));
        Assert.Equal((NeedKind.Survive, 3.0), (assessment.Wins.Single().Kind, assessment.Wins.Single().Amount));
    }

    [Fact]
    public void A_walk_of_one_round_is_said_in_the_singular()
    {
        var status = Assess(Ctx() with { ReachRounds = 1 }, Obj("AnyActorReachPosition", current: 1, target: 2)).Statuses.Single();

        Assert.Equal("1 of 2 at the goal, about 1 round's walk", status.Detail);
    }

    [Fact]
    public void A_goal_without_a_count_still_says_the_walk()
    {
        var status = Assess(Ctx() with { ReachRounds = 2 }, Obj("AnyActorReachPosition")).Statuses.Single();

        Assert.Equal((null, "about 2 rounds' walk"), (status.Progress, status.Detail));
    }

    [Fact]
    public void Everyone_at_the_goal_leaves_out_the_walk()
    {
        var status = Assess(Ctx() with { ReachRounds = 0 }, Obj("ActorReachPosition", current: 4, target: 4)).Statuses.Single();

        Assert.Equal((1.0, "4 of 4 at the goal"), (status.Progress, status.Detail));
    }

    [Fact]
    public void Reaching_a_round_counted_from_activation_ends_later()
    {
        var assessment = Assess(Ctx(round: 6), Obj("ReachRound", reach: 10, fromActivation: true, activated: 4));

        Assert.Equal(9.0, assessment.Wins.Single().Amount);
        Assert.Equal("round 6 of 14", assessment.Statuses.Single().Detail);
    }

    [Fact]
    public void A_round_that_has_been_reached_is_done()
    {
        var assessment = Assess(Ctx(round: 11), Obj("ReachRound", reach: 10));

        Assert.Equal(NeedKind.Done, assessment.Wins.Single().Kind);
    }

    [Fact]
    public void A_round_limit_that_loses_is_a_deadline()
    {
        var assessment = Assess(Ctx(round: 6), Obj("ReachRound", win: false, reach: 10));

        var deadline = Assert.Single(assessment.Loses);
        Assert.Equal((DeadlineKind.Rounds, 5.0), (deadline.Kind, deadline.Amount));
        Assert.Empty(assessment.Wins);
    }

    [Fact]
    public void Characters_dying_is_a_deadline_counted_in_characters_still_to_fall()
    {
        var assessment = Assess(Ctx(), Obj("XCharactersDie", win: false, current: 1, target: 3));

        var deadline = Assert.Single(assessment.Loses);
        Assert.Equal((DeadlineKind.Characters, 2.0), (deadline.Kind, deadline.Amount));
        Assert.Equal("1 of 3", assessment.Statuses.Single().Detail);
    }

    [Fact]
    public void Characters_dying_without_a_target_is_unmodelled()
    {
        var assessment = Assess(Ctx(), Obj("XCharactersDie", win: false));

        Assert.Empty(assessment.Loses);
        Assert.False(assessment.Statuses.Single().Modelled);
    }

    [Fact]
    public void Looting_shows_its_progress_but_has_no_chance()
    {
        var assessment = Assess(Ctx(), Obj("LootX", current: 2, target: 6));

        var status = assessment.Statuses.Single();
        Assert.Equal(NeedKind.Unmodelled, assessment.Wins.Single().Kind);
        Assert.Equal((2.0 / 6, "2 of 6", false), (status.Progress, status.Detail, status.Modelled));
    }

    [Fact]
    public void An_objective_of_a_kind_the_model_does_not_know_is_unmodelled_with_no_progress()
    {
        var assessment = Assess(Ctx(), Obj("CustomTrigger"));

        var status = assessment.Statuses.Single();
        Assert.Equal(NeedKind.Unmodelled, assessment.Wins.Single().Kind);
        Assert.Equal((null, null, false), (status.Progress, status.Detail, status.Modelled));
    }

    [Fact]
    public void A_win_objective_that_is_complete_is_done_whatever_its_type()
    {
        var assessment = Assess(Ctx(enemyHealth: 50), Obj("KillAllEnemies", complete: true), Obj("LootX", complete: true));

        Assert.All(assessment.Wins, need => Assert.Equal(NeedKind.Done, need.Kind));
        Assert.All(assessment.Statuses, status => Assert.True(status.Complete));
    }

    [Fact]
    public void A_required_win_objective_that_cannot_be_completed_is_a_failure()
    {
        var assessment = Assess(Ctx(), Obj("LootX", unable: true));

        Assert.Equal(NeedKind.Failed, assessment.Wins.Single().Kind);
    }

    [Fact]
    public void An_optional_win_objective_that_cannot_be_completed_is_not_a_failure()
    {
        var assessment = Assess(Ctx(), Obj("LootX", unable: true, optional: true));

        Assert.Equal(NeedKind.Unmodelled, assessment.Wins.Single().Kind);
    }

    [Fact]
    public void A_lose_objective_that_is_complete_means_the_scenario_is_lost()
    {
        var assessment = Assess(Ctx(), Obj("KillAllEnemies"), Obj("XCharactersDie", win: false, complete: true, current: 3, target: 3));

        Assert.True(assessment.Lost);
    }

    [Fact]
    public void The_flags_ride_along_on_each_need()
    {
        var need = Assess(Ctx(round: 1), Obj("ReachRound", reach: 5, optional: true, alone: true, despite: true)).Wins.Single();

        Assert.Equal((true, true, true), (need.Optional, need.EnoughToWinAlone, need.WinsDespiteExhaustion));
    }

    [Fact]
    public void Known_objectives_with_none_active_leave_nothing_to_estimate()
    {
        var assessment = Assess(Ctx());

        Assert.Equal((false, false), (assessment.Assumed, assessment.Lost));
        Assert.Empty(assessment.Wins);
        Assert.Empty(assessment.Statuses);
    }
}
