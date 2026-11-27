using System.Collections.Immutable;
using GhCoach.Engine.Evaluators;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>The damage race (docs/phase-2-m5-plan.md §3.4) and the properties it has to keep, each on a small built state.</summary>
public sealed class WinChanceTests
{
    private static readonly OutlookSettings Settings = OutlookSettings.Default;

    /// <summary>A party built by hand: each character's damage rate, horizon and what limits it.</summary>
    private static PartyOutlook Party(params (double Rate, double Horizon, LimitKind Limit)[] characters)
    {
        var built = characters.Select((c, i) => new CharacterOutlook($"Hero{i}", c.Rate, c.Horizon, c.Limit)).ToImmutableArray();
        var sum = built.Sum(c => c.DamagePerRound);
        var longest = built.Length == 0 ? null : built.MaxBy(c => c.Horizon);
        return new PartyOutlook(built, sum, Math.Pow(Settings.PriorVariationCoefficient * sum, 2), longest?.Horizon ?? 0, longest?.ClassId);
    }

    private static PartyOutlook Duo(double horizon = 8) => Party((6, horizon, LimitKind.Cards), (6, horizon, LimitKind.Cards));

    private static WinNeed Damage(double amount, bool optional = false, bool alone = false, bool despite = false, string type = "KillAllEnemies") =>
        new(type, NeedKind.Damage, amount, optional, alone, despite);

    private static WinNeed Survive(double rounds, bool optional = false, bool alone = false, bool despite = false) =>
        new("ReachRound", NeedKind.Survive, rounds, optional, alone, despite);

    private static WinNeed Of(NeedKind kind, bool optional = false) => new("Other", kind, 0, optional, false, false);

    private static ObjectiveAssessment Assessment(IEnumerable<WinNeed> wins, IEnumerable<LoseDeadline>? loses = null, bool lost = false) =>
        new([], [.. wins], [.. loses ?? []], lost, false);

    private static double? Chance(PartyOutlook party, params WinNeed[] wins) =>
        WinChance.Of(party, Assessment(wins), Settings).Chance;

    [Fact]
    public void The_chance_falls_as_enemy_health_rises()
    {
        var chances = new[] { 10.0, 30, 60, 90, 150 }.Select(health => Chance(Duo(), Damage(health))!.Value).ToArray();

        Assert.Equal(chances.OrderByDescending(c => c), chances);
        Assert.True(chances[0] > chances[^1] + 0.3);
    }

    [Fact]
    public void The_chance_rises_with_more_cards_or_more_health()
    {
        var chances = new[] { 3.0, 5, 8, 12 }.Select(horizon => Chance(Duo(horizon), Damage(60))!.Value).ToArray();

        Assert.Equal(chances.OrderBy(c => c), chances);
        Assert.True(chances[^1] > chances[0] + 0.3);
    }

    [Fact]
    public void The_chance_falls_as_a_losing_round_limit_comes_closer()
    {
        double? Of(double rounds) => WinChance.Of(Duo(20), Assessment([Damage(60)], [new LoseDeadline("ReachRound", DeadlineKind.Rounds, rounds)]), Settings).Chance;

        var chances = new[] { 12.0, 8, 5, 3 }.Select(rounds => Of(rounds)!.Value).ToArray();

        Assert.Equal(chances.OrderByDescending(c => c), chances);
        Assert.True(chances[0] > chances[^1] + 0.3);
    }

    [Fact]
    public void The_chance_rises_as_a_round_to_survive_comes_closer()
    {
        var chances = new[] { 12.0, 8, 5, 2 }.Select(rounds => Chance(Duo(8), Survive(rounds))!.Value).ToArray();

        Assert.Equal(chances.OrderBy(c => c), chances);
    }

    [Fact]
    public void No_enemies_left_is_a_certain_win()
    {
        Assert.Equal(1.0, Chance(Duo(), Damage(0)));
    }

    [Fact]
    public void A_stronger_party_than_the_job_needs_is_close_to_certain_but_never_quite()
    {
        var chance = Chance(Duo(10), Damage(5))!.Value;

        Assert.InRange(chance, 0.95, 1.0);
    }

    [Fact]
    public void A_party_with_nobody_standing_has_no_chance()
    {
        Assert.Equal(0.0, Chance(Party(), Damage(10)));
        Assert.Equal(0.0, Chance(Party(), Survive(3)));
    }

    [Fact]
    public void A_win_that_is_already_done_needs_nobody_standing()
    {
        Assert.Equal(1.0, Chance(Party(), Of(NeedKind.Done)));
    }

    [Fact]
    public void A_failed_need_or_a_lost_scenario_is_no_chance()
    {
        Assert.Equal(0.0, Chance(Duo(), Damage(5), Of(NeedKind.Failed)));
        Assert.Equal(0.0, WinChance.Of(Duo(), Assessment([Damage(5)], lost: true), Settings).Chance);
    }

    [Fact]
    public void Two_required_objectives_give_the_lower_chance()
    {
        var kill = Chance(Duo(), Damage(60))!.Value;
        var survive = Chance(Duo(), Survive(9))!.Value;

        var both = Chance(Duo(), Damage(60), Survive(9))!.Value;

        Assert.Equal(Math.Min(kill, survive), both, 9);
        Assert.NotEqual(kill, survive, 3);
    }

    [Fact]
    public void An_objective_that_wins_alone_can_lift_the_chance_above_the_rest()
    {
        var hard = Chance(Duo(), Damage(150))!.Value;

        var lifted = Chance(Duo(), Damage(150), Survive(2, alone: true))!.Value;

        Assert.True(lifted > hard + 0.3);
        Assert.Equal(Chance(Duo(), Survive(2))!.Value, lifted, 9);
    }

    [Fact]
    public void An_unmodelled_required_objective_leaves_no_chance_to_show()
    {
        Assert.Null(Chance(Duo(), Damage(10), Of(NeedKind.Unmodelled)));
    }

    [Fact]
    public void An_unmodelled_optional_objective_changes_nothing()
    {
        Assert.Equal(Chance(Duo(), Damage(60)), Chance(Duo(), Damage(60), Of(NeedKind.Unmodelled, optional: true)));
    }

    [Fact]
    public void An_optional_objective_that_is_modelled_does_not_count_either()
    {
        Assert.Equal(Chance(Duo(), Damage(60)), Chance(Duo(), Damage(60), Damage(500, optional: true)));
    }

    [Fact]
    public void Nothing_required_leaves_no_chance_to_show()
    {
        Assert.Null(Chance(Duo()));
        Assert.Null(Chance(Duo(), Damage(10, optional: true)));
    }

    [Fact]
    public void Surviving_counts_for_nothing_when_the_win_holds_despite_exhaustion()
    {
        var normal = Chance(Duo(3), Survive(10))!.Value;

        var despite = Chance(Duo(3), Survive(10, despite: true))!.Value;

        Assert.True(normal < 0.05);
        Assert.True(despite > 0.99);
    }

    [Fact]
    public void A_lose_deadline_still_ends_a_survival_that_holds_despite_exhaustion()
    {
        var loses = new[] { new LoseDeadline("ReachRound", DeadlineKind.Rounds, 4) };

        var chance = WinChance.Of(Duo(3), Assessment([Survive(10, despite: true)], loses), Settings).Chance!.Value;

        Assert.True(chance < 0.05);
    }

    [Fact]
    public void Characters_falling_ends_the_race_at_the_horizon_of_the_character_who_makes_it_enough()
    {
        var party = Party((6, 4, LimitKind.Health), (6, 6, LimitKind.Cards), (6, 9, LimitKind.Cards));
        var deadline = new LoseDeadline("XCharactersDie", DeadlineKind.Characters, 2);

        var outlook = WinChance.Of(party, Assessment([Damage(60)], [deadline]), Settings);

        Assert.Equal((6.0, "characters"), (outlook.RoundsLeft, outlook.LimitKind));
    }

    [Fact]
    public void A_deadline_for_more_characters_than_there_are_never_arrives()
    {
        var deadline = new LoseDeadline("XCharactersDie", DeadlineKind.Characters, 5);

        var outlook = WinChance.Of(Duo(8), Assessment([Damage(60)], [deadline]), Settings);

        Assert.Equal("cards", outlook.LimitKind);
    }

    [Fact]
    public void The_drivers_name_what_ends_the_race()
    {
        var cards = WinChance.Of(Party((6, 5, LimitKind.Cards), (6, 3, LimitKind.Health)), Assessment([Damage(60)]), Settings);
        var health = WinChance.Of(Party((6, 3, LimitKind.Cards), (6, 5, LimitKind.Health)), Assessment([Damage(60)]), Settings);
        var deadline = WinChance.Of(Duo(20), Assessment([Damage(60)], [new LoseDeadline("ReachRound", DeadlineKind.Rounds, 4)]), Settings);

        Assert.Equal(("cards", "Hero0", 5.0), (cards.LimitKind, cards.LimitedBy, cards.RoundsLeft));
        Assert.Equal(("health", "Hero1", 5.0), (health.LimitKind, health.LimitedBy, health.RoundsLeft));
        Assert.Equal(("deadline", null, 4.0), (deadline.LimitKind, deadline.LimitedBy, deadline.RoundsLeft));
    }

    [Fact]
    public void The_drivers_count_the_rounds_the_damage_needs()
    {
        var outlook = WinChance.Of(Party((5, 20, LimitKind.Cards), (5, 20, LimitKind.Cards)), Assessment([Damage(30)]), Settings);

        Assert.Equal((30.0, 10.0, 3.0), (outlook.DamageNeeded, outlook.DamagePerRound, outlook.RoundsNeeded));
    }

    [Fact]
    public void The_rounds_needed_stay_empty_when_the_party_runs_out_first()
    {
        var outlook = WinChance.Of(Party((5, 2, LimitKind.Cards)), Assessment([Damage(30)]), Settings);

        Assert.Null(outlook.RoundsNeeded);
    }

    [Fact]
    public void The_rounds_needed_are_zero_when_nothing_is_left_to_deal()
    {
        var outlook = WinChance.Of(Duo(), Assessment([Damage(0)]), Settings);

        Assert.Equal(0.0, outlook.RoundsNeeded);
    }

    [Fact]
    public void The_drivers_follow_the_hardest_objective()
    {
        var outlook = WinChance.Of(Duo(), Assessment([Damage(20), Damage(200, type: "KillAllBosses")]), Settings);

        Assert.Equal(200.0, outlook.DamageNeeded);
    }

    [Fact]
    public void A_survival_need_has_rounds_to_survive_and_no_damage_to_deal()
    {
        var outlook = WinChance.Of(Duo(), Assessment([Survive(5)]), Settings);

        Assert.Equal((null, 5.0), (outlook.DamageNeeded, outlook.RoundsToSurvive));
    }

    [Fact]
    public void The_chance_is_always_a_number_between_zero_and_one()
    {
        foreach (var horizon in new[] { 0.0, 0.5, 3, 99 })
        foreach (var health in new[] { 0.0, 1, 40, 5000 })
        foreach (var rate in new[] { 0.0, 2, 30 })
        {
            var party = Party((rate, horizon, LimitKind.Cards), (rate, horizon, LimitKind.Health));

            var chance = Chance(party, Damage(health));

            Assert.NotNull(chance);
            Assert.InRange(chance!.Value, 0, 1);
            Assert.False(double.IsNaN(chance.Value));
        }
    }
}
