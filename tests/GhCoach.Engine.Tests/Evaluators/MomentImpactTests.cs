using System.Collections.Immutable;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal.Moments;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>How big each key moment was, in win chance where there is one and in health where there is not (docs/phase-4-review-plan.md §4k, K4).</summary>
public sealed class MomentImpactTests
{
    private static readonly OutlookSettings Settings = OutlookSettings.Default;

    private static CharacterOutlook Hero(string id, double rate, double cardRounds, int health = 10, double loss = 0.5)
    {
        var healthRounds = health <= 0 ? 0 : loss <= 1e-9 ? Settings.NoLimit : Math.Min(Settings.NoLimit, health / loss);
        return new CharacterOutlook(id, rate, Math.Min(cardRounds, healthRounds), cardRounds <= healthRounds ? LimitKind.Cards : LimitKind.Health)
        {
            Health = health,
            CardRounds = cardRounds,
            HealthRounds = healthRounds,
            Loss = loss,
            Taken = loss,
        };
    }

    private static PartyOutlook Party(params CharacterOutlook[] characters)
    {
        var rate = characters.Sum(c => c.DamagePerRound);
        var longest = characters.MaxBy(c => c.Horizon);
        return new PartyOutlook([.. characters], rate, Math.Pow(Settings.PriorVariationCoefficient * rate, 2), longest?.Horizon ?? 0, longest?.ClassId);
    }

    private static ObjectiveAssessment Damage(double amount) =>
        new([], [new WinNeed("KillAllEnemies", NeedKind.Damage, amount, false, false, false)], [], false, false);

    private static RoundPoint At(int round, double need, params LeverMonster[] enemies)
    {
        var party = Party(Hero("A", 5.5, 5), Hero("B", 5.5, 5));
        var assessment = Damage(need);
        return new RoundPoint(round, new OutlookPoint(WinChance.Of(party, assessment, Settings), assessment, true) { Party = party, Enemies = [.. enemies] });
    }

    private static readonly ImmutableDictionary<string, double> Share = ImmutableDictionary<string, double>.Empty.Add("A", 2.5).Add("B", 2.0);

    private static KeyMoment Heal(string subject, double amount, int round = 2) =>
        new(MomentKind.KeptIn, round, 10, "HealerID", subject, amount);

    private static ImmutableArray<KeyMoment> Size(KeyMoment moment, params RoundPoint[] points) => MomentImpact.Size([moment], [.. points]);

    // ---- a character kept in or exhausted ----

    [Fact]
    public void A_character_kept_in_is_worth_what_the_chance_would_lose_without_them()
    {
        var point = At(2, 38);

        var sized = Assert.Single(Size(Heal("A", 4), point));

        Assert.Equal(MomentUnit.Points, sized.Unit);
        // Both characters deal 55 over the five rounds, the need is 38; one deals 27.5.
        Assert.True(sized.Size > 20, $"{sized.Size} points");
        Assert.Equal(Math.Round(sized.Size, 1), sized.Size);
    }

    [Fact]
    public void A_character_the_race_has_no_place_for_falls_back_to_health_and_must_have_been_worth_five()
    {
        // A summon is not one of the party's characters, so there is no chance to change.
        Assert.Empty(Size(Heal("WolfID", 4), At(2, 38)));
        var five = Assert.Single(Size(Heal("WolfID", 6), At(2, 38)));

        Assert.Equal((MomentUnit.Health, 6.0), (five.Unit, five.Size));
    }

    [Fact]
    public void Without_an_outlook_the_size_is_in_health_and_a_small_heal_is_dropped()
    {
        Assert.Empty(MomentImpact.Size([Heal("A", 4)], []));

        var sized = Assert.Single(MomentImpact.Size([Heal("A", 7)], []));

        Assert.Equal((MomentUnit.Health, 7.0), (sized.Unit, sized.Size));
    }

    [Fact]
    public void The_outlook_used_is_the_latest_round_start_at_or_before_the_moment()
    {
        var early = At(1, 38);
        var late = At(5, 200);

        // The two fixture points are a swing of their own, so the heal is picked out of what comes back.
        var sized = Size(Heal("A", 4, round: 3), early, late).Single(moment => moment.Kind == MomentKind.KeptIn);

        Assert.True(sized.Size > 20, "the round 1 outlook, not the round 5 one where the win is out of reach anyway");
    }

    [Fact]
    public void An_exhaustion_always_shows_even_when_it_made_no_difference_to_the_chance()
    {
        var exhaustion = new KeyMoment(MomentKind.Exhaustion, 4, 3, null, "A", 0, Detail: "NoMoreCards");

        var sized = Assert.Single(MomentImpact.Size([exhaustion], []));

        Assert.Equal(("NoMoreCards", 0.0), (sized.Detail, sized.Size));
    }

    // ---- a kill before a monster acted ----

    [Fact]
    public void A_kill_is_worth_what_killing_a_monster_like_it_added_at_the_round_start_when_it_was_to_do_damage()
    {
        var kill = new KeyMoment(MomentKind.KillBeforeAct, 2, 7, "A", "OozeID", 0, Health: 4);

        var sized = Assert.Single(Size(kill, At(2, 50, new LeverMonster("OozeID", 10, Share))));

        Assert.Equal((MomentUnit.Points, 4.5), (sized.Unit, sized.Amount));
        Assert.True(sized.Size >= MomentImpact.LeastPoints, $"{sized.Size} points");
    }

    [Fact]
    public void A_kill_of_a_monster_the_forecast_expected_little_from_or_that_was_not_in_view_is_not_a_moment()
    {
        var kill = new KeyMoment(MomentKind.KillBeforeAct, 2, 7, "A", "OozeID", 0, Health: 4);
        var gentle = ImmutableDictionary<string, double>.Empty.Add("A", 1.0).Add("B", 1.0);

        Assert.Empty(Size(kill, At(2, 50, new LeverMonster("OozeID", 10, gentle))));
        Assert.Empty(Size(kill, At(2, 50, new LeverMonster("OtherID", 10, Share))));
        Assert.Empty(MomentImpact.Size([kill], []));
    }

    [Fact]
    public void Of_two_monsters_of_a_class_the_one_the_hit_could_have_finished_is_priced()
    {
        var kill = new KeyMoment(MomentKind.KillBeforeAct, 2, 7, "A", "OozeID", 0, Health: 6);
        var weak = new LeverMonster("OozeID", 3, ImmutableDictionary<string, double>.Empty.Add("A", 0.5));
        var healthy = new LeverMonster("OozeID", 9, Share);

        var sized = Assert.Single(Size(kill, At(2, 50, weak, healthy)));

        Assert.Equal(4.5, sized.Amount);
    }

    // ---- a round that moved the chance ----

    [Fact]
    public void A_round_that_moved_the_chance_by_ten_points_is_a_moment_credited_to_nobody()
    {
        var first = At(2, 55);
        var before = At(3, 55);
        var after = At(4, 40);
        var moved = Math.Round((after.Point.Outlook.Chance!.Value - before.Point.Outlook.Chance!.Value) * 100, 1);
        Assert.True(Math.Abs(moved) >= MomentImpact.SwingPoints, "the fixture has to swing");

        var swing = Assert.Single(MomentImpact.Size([], [first, before, after]));

        Assert.Equal((MomentKind.RoundSwing, 3, null, Math.Abs(moved)), (swing.Kind, swing.Round, swing.Subject, swing.Size));
        Assert.Equal((before.Point.Outlook.Chance, after.Point.Outlook.Chance), (swing.ChanceBefore, swing.ChanceAfter));
    }

    [Fact]
    public void A_round_that_barely_moved_the_chance_is_not_a_moment()
    {
        Assert.Empty(MomentImpact.Size([], [At(2, 55), At(3, 55), At(4, 55)]));
    }

    [Fact]
    public void The_first_round_start_has_no_history_and_a_chance_made_without_the_objectives_is_no_chance_to_swing_from()
    {
        // 55 to 40 is a swing, but from the first round start there is nothing behind the chance.
        Assert.Empty(MomentImpact.Size([], [At(3, 55), At(4, 40)]));

        var unknown = At(4, 40) with { Point = At(4, 40).Point with { ObjectivesKnown = false } };
        Assert.Empty(MomentImpact.Size([], [At(2, 55), At(3, 55), unknown]));
    }

    // ---- order ----

    [Fact]
    public void Moments_sized_in_win_chance_rank_above_those_sized_in_health_and_bigger_above_smaller()
    {
        KeyMoment Moment(MomentUnit unit, double size, int round) => new(MomentKind.KeptIn, round, 1, "H", "A", 0, Size: size, Unit: unit);

        var ranked = MomentImpact.Ranked([Moment(MomentUnit.Health, 30, 1), Moment(MomentUnit.Points, 8, 2), Moment(MomentUnit.Points, 21, 3), Moment(MomentUnit.Points, 8, 4)]);

        Assert.Equal([(21.0, 3), (8.0, 4), (8.0, 2), (30.0, 1)], ranked.Select(moment => (moment.Size, moment.Round)));
    }

    [Fact]
    public void Sized_moments_come_back_in_the_order_of_their_rounds_with_a_round_swing_after_the_moments_of_its_round()
    {
        var points = new[] { At(2, 55), At(3, 55), At(4, 40) };
        var late = Heal("A", 7, round: 4);
        var early = new KeyMoment(MomentKind.Exhaustion, 3, 99, null, "A", 0);

        var sized = MomentImpact.Size([late, early], [.. points]);

        Assert.Equal([MomentKind.Exhaustion, MomentKind.RoundSwing, MomentKind.KeptIn], sized.Select(moment => moment.Kind));
    }
}
