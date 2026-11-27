using GhCoach.Engine.Evaluators;

namespace GhCoach.Engine.Tests.Evaluators;

/// <summary>
/// What each character can still add (docs/phase-2-m5-plan.md §3.4): a damage rate shrunk toward the prior, and a horizon set by whichever runs
/// out first, cards or health.
/// </summary>
public sealed class PartyOutlookTests
{
    private static readonly OutlookSettings Settings = OutlookSettings.Default;

    private static CharacterForm Form(int health = 20, int turns = 10, int rounds = 0, double damage = 0, double taken = 0, double healing = 0, double? forecast = null, string id = "AxeID") =>
        new(id, health, turns, rounds, damage, taken, healing, forecast);

    private static PartyOutlook Of(params CharacterForm[] characters) =>
        PartyOutlook.From(characters, 0, characters.Max(c => c.RoundsPlayed), Settings);

    [Fact]
    public void The_prior_rate_stands_before_a_character_has_played_a_round()
    {
        var outlook = Of(Form(rounds: 0));

        Assert.Equal(Settings.PriorDamagePerRound, outlook.Characters[0].DamagePerRound, 9);
    }

    [Fact]
    public void The_observed_rate_takes_over_after_a_few_rounds()
    {
        var outlook = Of(Form(rounds: 4, damage: 40));

        Assert.Equal((40 + 2 * Settings.PriorDamagePerRound) / 6, outlook.Characters[0].DamagePerRound, 9);
    }

    [Fact]
    public void Cards_limit_a_character_whose_cards_run_out_first()
    {
        var character = Of(Form(health: 20, turns: 3, rounds: 2)).Characters[0];

        Assert.Equal((3.0, LimitKind.Cards), (character.Horizon, character.Limit));
    }

    [Fact]
    public void Health_limits_a_character_who_is_hit_harder_than_the_cards_last()
    {
        var character = Of(Form(health: 4, turns: 10, rounds: 0)).Characters[0];

        Assert.Equal(LimitKind.Health, character.Limit);
        Assert.Equal(4 / Settings.PriorDamageTaken, character.Horizon, 9);
    }

    [Fact]
    public void Healing_that_outweighs_the_damage_taken_leaves_only_the_cards()
    {
        var character = Of(Form(health: 5, turns: 10, rounds: 2, taken: 4, healing: 20)).Characters[0];

        Assert.Equal((10.0, LimitKind.Cards), (character.Horizon, character.Limit));
    }

    [Fact]
    public void The_forecast_stands_in_for_the_prior_when_the_threat_tile_has_one()
    {
        var character = Of(Form(health: 12, turns: 50, rounds: 0, forecast: 6)).Characters[0];

        Assert.Equal(2.0, character.Horizon, 9); // 12 health at about 6 a round
    }

    [Fact]
    public void A_character_who_is_down_has_no_horizon()
    {
        var character = Of(Form(health: 0)).Characters[0];

        Assert.Equal((0.0, LimitKind.Health), (character.Horizon, character.Limit));
    }

    [Fact]
    public void The_party_lasts_as_long_as_its_longest_lasting_character()
    {
        var outlook = Of(Form(health: 100, turns: 3, id: "A"), Form(health: 100, turns: 8, id: "B"), Form(health: 100, turns: 5, id: "C"));

        Assert.Equal((8.0, "B"), (outlook.PartyHorizon, outlook.LongestLasting));
    }

    [Fact]
    public void An_empty_party_has_no_horizon_and_no_damage()
    {
        var outlook = PartyOutlook.From([], 0, 0, Settings);

        Assert.Equal((0.0, 0.0, null), (outlook.PartyHorizon, outlook.DamagePerRound, outlook.LongestLasting));
    }

    [Fact]
    public void The_party_rate_is_the_sum_of_its_characters()
    {
        var outlook = Of(Form(rounds: 4, damage: 40), Form(rounds: 4, damage: 8));

        Assert.Equal(outlook.Characters.Sum(c => c.DamagePerRound), outlook.DamagePerRound, 9);
    }

    [Fact]
    public void The_spread_mixes_the_observed_variance_with_the_prior()
    {
        var outlook = PartyOutlook.From([Form(rounds: 4, damage: 40)], 9, 4, Settings);

        var sum = outlook.DamagePerRound;
        var expected = (4 * 9 + 2 * Math.Pow(Settings.PriorVariationCoefficient * sum, 2)) / 6;
        Assert.Equal(expected, outlook.Variance, 9);
    }

    [Fact]
    public void One_round_says_nothing_about_the_spread_so_only_the_prior_counts()
    {
        var outlook = PartyOutlook.From([Form(rounds: 1, damage: 6)], 100, 1, Settings);

        Assert.Equal(Math.Pow(Settings.PriorVariationCoefficient * outlook.DamagePerRound, 2), outlook.Variance, 9);
    }
}
