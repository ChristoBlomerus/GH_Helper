using System.Collections.Immutable;
using GhCoach.Engine.Evaluators;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>
/// Why the win chance is what it is, and what would raise it (docs/phase-4-review-plan.md §4h, H1 to H3): the figures the race rests on, the
/// three lines of reasons, and the levers, each worked out by running the same race on a changed copy.
/// </summary>
public sealed class WinReasonsTests
{
    private static readonly OutlookSettings Settings = OutlookSettings.Default;

    private static readonly ImmutableDictionary<string, double> NoShare = ImmutableDictionary<string, double>.Empty;

    private static string Name(string classId) => classId;

    /// <summary>A character as the race sees it: its rate, what its cards and its health last, and what it loses a round.</summary>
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

    private static WinNeed Damage(double amount) => new("KillAllEnemies", NeedKind.Damage, amount, false, false, false);

    private static WinNeed Survive(double rounds) => new("ReachRound", NeedKind.Survive, rounds, false, false, false);

    private static ObjectiveAssessment Assess(WinNeed need, params LoseDeadline[] loses) => new([], [need], [.. loses], false, false);

    private static OutlookPoint Point(PartyOutlook party, ObjectiveAssessment assessment, params LeverMonster[] enemies) =>
        new(WinChance.Of(party, assessment, Settings), assessment, true) { Party = party, Enemies = [.. enemies] };

    // ---- H1: what the race rests on ----

    [Fact]
    public void The_outlook_carries_the_figures_the_race_is_made_of()
    {
        var party = Party(Hero("A", 5.5, 5), Hero("B", 5.5, 5));

        var race = Point(party, Assess(Damage(38))).Outlook.Race!;

        Assert.Equal(new[] { "A", "B" }, race.Characters.Select(c => c.ClassId).ToArray());
        Assert.Equal(5.0, race.End, precision: 9);
        Assert.Equal(55.0, race.Expected, precision: 9);
        Assert.Equal(38.0, race.Hardest!.Amount);
        Assert.True(double.IsPositiveInfinity(race.Deadline));
        Assert.True(double.IsPositiveInfinity(race.CharactersHorizon));
    }

    [Fact]
    public void Two_outlooks_worked_out_from_the_same_board_are_equal_race_and_all()
    {
        var party = Party(Hero("A", 5.5, 5), Hero("B", 5, 7));

        Assert.Equal(WinChance.Of(party, Assess(Damage(38)), Settings), WinChance.Of(party, Assess(Damage(38)), Settings));
    }

    [Fact]
    public void A_party_with_its_characters_changed_follows_their_rate_and_longest_horizon()
    {
        var party = Party(Hero("A", 5, 3), Hero("B", 4, 7));

        var changed = party.With([Hero("A", 6, 9)]);

        Assert.Equal(6.0, changed.DamagePerRound);
        Assert.Equal(9.0, changed.PartyHorizon);
        Assert.Equal("A", changed.LongestLasting);
        Assert.Equal(party.Variance, changed.Variance);
    }

    // ---- H2: the reasons ----

    [Fact]
    public void A_damage_need_says_what_the_party_deals_and_how_much_is_to_spare()
    {
        var point = Point(Party(Hero("A", 5.5, 5), Hero("B", 5.5, 5)), Assess(Damage(38)));

        var why = WinReasons.Of(point, null, Settings, Name)!;

        Assert.Equal("Needs 38 enemy health; the party deals 11 a round for about 5 rounds: 55 expected, 17 to spare", why.Need);
        Assert.Null(why.Change);
    }

    [Fact]
    public void A_damage_need_the_party_cannot_meet_says_how_short_it_falls()
    {
        var point = Point(Party(Hero("A", 5.5, 5), Hero("B", 5.5, 5)), Assess(Damage(71)));

        Assert.Equal("Needs 71 enemy health; the party deals 11 a round for about 5 rounds: 55 expected, short by 16", WinReasons.Of(point, null, Settings, Name)!.Need);
    }

    [Fact]
    public void A_survive_need_says_how_long_the_party_lasts()
    {
        var point = Point(Party(Hero("A", 5, 6), Hero("B", 5, 4)), Assess(Survive(4)));

        Assert.Equal("Must last 4 more rounds; the party lasts about 6", WinReasons.Of(point, null, Settings, Name)!.Need);
    }

    [Fact]
    public void Cards_that_run_out_first_name_the_character_and_when()
    {
        var point = Point(Party(Hero("Sawbones", 5, 3.5, health: 40, loss: 0.5)), Assess(Damage(30)));

        Assert.Equal("Cards run out first for the Sawbones (3.5 rounds)", WinReasons.Of(point, null, Settings, Name)!.Ends);
    }

    [Fact]
    public void Health_that_runs_out_first_names_the_character_and_what_it_takes_a_round()
    {
        var point = Point(Party(Hero("Spellweaver", 5, 9, health: 6, loss: 3)), Assess(Damage(30)));

        Assert.Equal("Health runs out first for the Spellweaver (2 rounds at 3 taken a round)", WinReasons.Of(point, null, Settings, Name)!.Ends);
    }

    [Fact]
    public void When_two_characters_run_out_at_different_times_the_first_and_the_last_are_both_named()
    {
        var point = Point(Party(Hero("A", 5, 3, health: 40), Hero("B", 5, 7, health: 40)), Assess(Damage(30)));

        Assert.Equal("Cards run out first for the A (3 rounds); the race ends with the B's cards (7 rounds)", WinReasons.Of(point, null, Settings, Name)!.Ends);
    }

    [Fact]
    public void A_round_limit_that_comes_first_says_so()
    {
        var point = Point(Party(Hero("A", 5, 9, health: 40)), Assess(Damage(30), new LoseDeadline("ReachRound", DeadlineKind.Rounds, 2)));

        Assert.Equal("The round limit comes first (2 rounds)", WinReasons.Of(point, null, Settings, Name)!.Ends);
    }

    [Fact]
    public void Enough_characters_falling_first_says_so()
    {
        var point = Point(Party(Hero("A", 5, 2, health: 40), Hero("B", 5, 9, health: 40)), Assess(Damage(30), new LoseDeadline("XCharactersDie", DeadlineKind.Characters, 1)));

        Assert.Equal("Enough characters fall first (2 rounds)", WinReasons.Of(point, null, Settings, Name)!.Ends);
    }

    [Fact]
    public void A_rise_after_kills_names_the_enemy_health_that_fell()
    {
        var party = Party(Hero("A", 5.5, 5), Hero("B", 5.5, 5));
        var before = new RoundPoint(3, Point(party, Assess(Damage(56))));
        var now = Point(party, Assess(Damage(38)));

        var change = WinReasons.Of(now, before, Settings, Name)!.Change;

        Assert.NotNull(change);
        Assert.StartsWith("+", change);
        Assert.EndsWith("% since round 3: the enemy health to remove fell from 56 to 38", change);
    }

    [Fact]
    public void A_fall_after_a_character_loses_cards_names_the_cards()
    {
        var before = new RoundPoint(2, Point(Party(Hero("A", 6, 8), Hero("B", 6, 8)), Assess(Damage(60))));
        var now = Point(Party(Hero("A", 6, 8), Hero("B", 6, 3)), Assess(Damage(60)));

        var change = WinReasons.Of(now, before, Settings, Name)!.Change;

        Assert.NotNull(change);
        Assert.StartsWith("-", change);
        Assert.EndsWith("% since round 2: the B's cards last fell from 8 to 3 rounds", change);
    }

    [Fact]
    public void The_reason_given_pushed_the_chance_the_way_it_went_even_when_another_input_pulled_harder_the_other_way()
    {
        // Alone, losing six rounds of cards would cost 33 points; the enemy health falling from 100 to 40 adds 3, and together they add 3.
        var before = new RoundPoint(2, Point(Party(Hero("A", 6, 12), Hero("B", 6, 12)), Assess(Damage(100))));
        var now = Point(Party(Hero("A", 6, 6), Hero("B", 6, 12)), Assess(Damage(40)));

        var change = WinReasons.Of(now, before, Settings, Name)!.Change;

        Assert.Equal("+3% since round 2: the enemy health to remove fell from 100 to 40", change);
    }

    [Fact]
    public void A_horizon_that_nothing_bounds_is_said_as_no_limit_and_not_as_the_marker_number()
    {
        var before = new RoundPoint(2, Point(Party(Hero("A", 6, 20, health: 3, loss: 3)), Assess(Damage(60))));
        var now = Point(Party(Hero("A", 6, 20, health: 40, loss: 0)), Assess(Damage(60)));

        var change = WinReasons.Of(now, before, Settings, Name)!.Change;

        Assert.NotNull(change);
        Assert.EndsWith("the A's health lasts rose from 1 round to no limit", change);
    }

    [Fact]
    public void A_chance_that_did_not_move_a_whole_percent_has_no_change_line()
    {
        var party = Party(Hero("A", 6, 8), Hero("B", 6, 8));

        var why = WinReasons.Of(Point(party, Assess(Damage(60))), new RoundPoint(2, Point(party, Assess(Damage(60)))), Settings, Name)!;

        Assert.Null(why.Change);
    }

    [Fact]
    public void Nothing_is_said_when_the_chance_has_no_race_behind_it()
    {
        var party = Party(Hero("A", 6, 8));
        var unmodelled = new ObjectiveAssessment([], [new WinNeed("Other", NeedKind.Unmodelled, 0, false, false, false)], [], false, false);

        Assert.Null(WinReasons.Of(Point(party, unmodelled), null, Settings, Name));
    }

    // ---- H3: the levers ----

    [Fact]
    public void Killing_the_only_enemy_gives_a_certain_win()
    {
        var party = Party(Hero("A", 5, 6), Hero("B", 5, 6));
        var point = Point(party, Assess(Damage(50)), new LeverMonster("Ooze", 50, NoShare));

        var kill = Assert.Single(WinLevers.Of(point, Settings, Name, id => id), lever => lever.Kind == LeverKind.Kill);

        Assert.Equal("Kill the Ooze (50 health)", kill.Text);
        Assert.Equal("Ooze", kill.Subject);
        Assert.Equal(Math.Round(1 - point.Outlook.Chance!.Value, 2), kill.Gain, precision: 9);
    }

    [Fact]
    public void The_levers_are_sorted_by_gain_and_at_most_three()
    {
        var party = Party(Hero("A", 5, 6, health: 5, loss: 2), Hero("B", 5, 4, health: 30, loss: 0.5));
        var point = Point(party, Assess(Damage(50)), new LeverMonster("Ooze", 12, NoShare.Add("A", 2)), new LeverMonster("Rat", 3, NoShare));

        var levers = WinLevers.Of(point, Settings, Name, id => id);
        var gains = levers.Select(lever => lever.Gain).ToArray();

        Assert.InRange(gains.Length, 1, WinLevers.Most);
        Assert.Equal(gains.OrderByDescending(gain => gain).ToArray(), gains);
        Assert.All(gains, gain => Assert.True(gain >= WinLevers.LeastGain));
    }

    [Fact]
    public void The_best_kill_is_the_one_named()
    {
        var party = Party(Hero("A", 4, 6), Hero("B", 4, 6));
        var point = Point(party, Assess(Damage(48)), new LeverMonster("Rat", 3, NoShare), new LeverMonster("Brute", 20, NoShare));

        var kill = Assert.Single(WinLevers.Of(point, Settings, Name, id => id), lever => lever.Kind == LeverKind.Kill);

        Assert.Equal("Kill the Brute (20 health)", kill.Text);
    }

    [Fact]
    public void A_party_that_is_sure_to_win_has_no_lever_worth_showing()
    {
        var party = Party(Hero("A", 9, 20, health: 40, loss: 0.1), Hero("B", 9, 20, health: 40, loss: 0.1));
        var point = Point(party, Assess(Damage(5)), new LeverMonster("Rat", 5, NoShare));

        Assert.Empty(WinLevers.Of(point, Settings, Name, id => id));
    }

    [Fact]
    public void More_cards_for_the_character_who_runs_out_first_is_a_lever_when_cards_end_the_race()
    {
        var party = Party(Hero("A", 6, 3, health: 60, loss: 0.2), Hero("B", 6, 12, health: 60, loss: 0.2));
        var point = Point(party, Assess(Damage(80)));

        var cards = Assert.Single(WinLevers.Of(point, Settings, Name, id => id), lever => lever.Kind == LeverKind.Cards);

        Assert.Equal("One more round of cards for the A: a rest in time, or a card fewer lost", cards.Text);
        Assert.Equal("A", cards.Subject);
    }

    [Fact]
    public void A_heal_and_a_shield_are_levers_for_the_character_whose_health_ends_the_race()
    {
        var point = Point(Party(Hero("Spellweaver", 6, 20, health: 6, loss: 3)), Assess(Damage(12)));

        var levers = WinLevers.Of(point, Settings, Name, id => id);

        Assert.Contains(levers, lever => lever.Text == "Heal the Spellweaver by 3");
        Assert.Contains(levers, lever => lever.Text == "One less damage a round for the Spellweaver: a shield");
        Assert.All(levers.Where(lever => lever.Kind is LeverKind.Heal or LeverKind.Shield), lever => Assert.Equal("Spellweaver", lever.Subject));
    }

    [Fact]
    public void A_lost_scenario_has_no_levers()
    {
        var party = Party(Hero("A", 5, 6));
        var lost = new ObjectiveAssessment([], [Damage(40)], [], true, false);

        Assert.Empty(WinLevers.Of(Point(party, lost), Settings, Name, id => id));
    }

    [Fact]
    public void A_point_without_a_party_has_no_levers()
    {
        var assessment = Assess(Damage(40));
        var bare = new OutlookPoint(WinChance.Of(Party(Hero("A", 5, 6)), assessment, Settings), assessment, true);

        Assert.Empty(WinLevers.Of(bare, Settings, Name, id => id));
    }
}
