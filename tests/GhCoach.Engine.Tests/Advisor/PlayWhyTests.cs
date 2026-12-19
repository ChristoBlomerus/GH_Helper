using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The one sentence under a suggested play (docs/phase-3-plan.md, P3-M6): a template over the play's own figures and the plays next to it,
/// so every number in it is one the tile shows. Nothing in it is guessed.
/// </summary>
public sealed class PlayWhyTests
{
    private static LivePlay Play(double damage, double kills, double healing, double taken, int stamina, double score, double nextRound = 0) =>
        new("Cards", [], damage, kills, healing, taken, stamina, score, "") { NextRound = nextRound };

    // ---- when the lead acts (docs/phase-3-plan.md §3i, item 14) ----

    private static string Timed(double takenBefore, params DeckTiming[] decks)
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 1) with { Timing = new PlayTiming([.. decks], takenBefore) };

        return PlayWhy.Of(1, only, only, null)["Trades the most health: 3 damage, 1 kill, 2 still to take.".Length..];
    }

    [Fact]
    public void A_card_choice_says_how_often_it_acts_after_the_monsters_and_what_comes_before_its_turn()
    {
        Assert.Equal(" Acts after the Hounds 6 times in 8; 4.1 of the damage comes before your turn.", Timed(4.1, new DeckTiming("Hound", 6, 8)));
    }

    [Theory]
    [InlineData(0, 8, " Acts before the Hounds.")]
    [InlineData(8, 8, " Acts after the Hounds.")]
    [InlineData(1, 8, " Acts after the Hounds 1 time in 8.")]
    public void A_deck_that_always_or_never_comes_first_is_named_without_a_count(int below, int left, string said)
    {
        Assert.Equal(said, Timed(0.04, new DeckTiming("Hound", below, left))); // what rounds to nothing is not said to come first
    }

    [Fact]
    public void Each_deck_is_named_in_the_plural()
    {
        var said = Timed(0, new DeckTiming("Hound", 2, 8), new DeckTiming("Living Bones", 0, 8), new DeckTiming("Rat Monstrosity", 8, 8));

        Assert.Equal(" Acts after the Hounds 2 times in 8, before the Living Bones and after the Rat Monstrosities.", said);
    }

    [Fact]
    public void A_play_weighed_without_the_monsters_cards_says_nothing_about_timing()
    {
        Assert.Equal("", Timed(0));
    }

    // ---- more than one board (docs/phase-3-plan.md §3l, L6) ----

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void A_card_choice_weighed_on_more_than_one_board_says_its_figures_average_them(int boards)
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 1) with { Boards = boards };

        Assert.Equal(
            $"Trades the most health: 3 damage, 1 kill, 2 still to take. The figures average {boards} boards; the steps are for the likeliest.",
            PlayWhy.Of(1, only, only, null));
    }

    [Fact]
    public void A_play_weighed_on_one_board_says_nothing_about_boards()
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 1);

        Assert.Equal((1, "Trades the most health: 3 damage, 1 kill, 2 still to take."), (only.Boards, PlayWhy.Of(1, only, only, null)));
    }

    // ---- traps and hazardous terrain (docs/phase-3-plan.md §3j, C7) ----

    [Theory]
    [InlineData(8, true, false, "12 damage (8 of it from traps)")]
    [InlineData(4, false, true, "12 damage (4 of it from hazardous terrain)")]
    [InlineData(10.5, true, true, "12 damage (10.5 of it from traps and hazardous terrain)")]
    [InlineData(0.1, true, false, "12 damage")]
    public void A_play_that_pushes_through_traps_says_how_much_of_its_damage_they_do(double ground, bool traps, bool hazard, string damage)
    {
        var only = Play(damage: 12, kills: 1, healing: 0, taken: 2, stamina: 0, score: 10) with { Ground = new GroundShare(ground, traps, hazard) };

        Assert.Equal($"Trades the most health: {damage}, 1 kill, 2 still to take.", PlayWhy.Of(1, only, only, null));
    }

    // ---- next round (docs/phase-3-plan.md §3g, Step 2) ----

    [Fact]
    public void A_play_worth_something_next_round_says_so_in_its_headline()
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 3.4, nextRound: 2.4);

        Assert.Equal("Trades the most health: 3 damage, 1 kill, 2 still to take, worth 2.4 next round.", PlayWhy.Of(1, only, only, null));
    }

    [Fact]
    public void A_play_that_gives_up_next_round_says_what_it_costs()
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: -0.2, nextRound: -1.2);

        Assert.Equal("Trades the most health: 3 damage, 1 kill, 2 still to take, costs 1.2 next round.", PlayWhy.Of(1, only, only, null));
    }

    [Fact]
    public void Next_round_too_small_to_matter_is_left_out_as_healing_is()
    {
        var only = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 1.1, nextRound: 0.1);

        Assert.Equal("Trades the most health: 3 damage, 1 kill, 2 still to take.", PlayWhy.Of(1, only, only, null));
    }

    [Fact]
    public void The_best_play_says_where_it_is_worth_more_next_round_than_the_next()
    {
        var best = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 5, nextRound: 3);
        var next = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 3, nextRound: 1);

        Assert.Equal(
            "Trades the most health: 3 damage, 1 kill, 2 still to take, worth 3 next round. Over the next play it is worth 2 more next round.",
            PlayWhy.Of(1, best, best, next));
    }

    [Fact]
    public void A_lower_play_says_it_is_worth_less_next_round()
    {
        var best = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 5, nextRound: 3);
        var lower = Play(damage: 3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 3.5, nextRound: 1.5);

        Assert.Equal("1.5 health traded below the best: is worth 1.5 less next round.", PlayWhy.Of(2, lower, best, null));
    }

    [Fact]
    public void The_best_play_says_what_it_trades_and_where_it_beats_the_next()
    {
        var best = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 0, score: 5);
        var next = Play(damage: 3, kills: 1, healing: 0, taken: 1, stamina: 0, score: 2);

        var why = PlayWhy.Of(1, best, best, next);

        Assert.Equal("Trades the most health: 6 damage, 2 kills, 1 still to take. Over the next play it deals 3 more damage, kills 1 more.", why);
    }

    [Fact]
    public void The_best_play_with_no_real_difference_from_the_next_says_so()
    {
        var best = Play(damage: 4, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2);
        var next = Play(damage: 4.1, kills: 1, healing: 0, taken: 2.2, stamina: 0, score: 1.9);

        Assert.Equal("Trades the most health: 4 damage, 1 kill, 2 still to take. The next play is within rounding.", PlayWhy.Of(1, best, best, next));
    }

    [Fact]
    public void A_best_play_with_nothing_to_compare_with_only_says_what_it_trades()
    {
        var only = Play(damage: 2.5, kills: 0, healing: 1, taken: 0, stamina: 0, score: 3.5);

        Assert.Equal("Trades the most health: 2.5 damage, 0 kills, 1 healed, 0 still to take.", PlayWhy.Of(1, only, only, null));
    }

    [Fact]
    public void A_lower_play_says_how_far_below_the_best_it_is_and_why()
    {
        var best = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 0, score: 5);
        var lower = Play(damage: 4, kills: 1, healing: 0, taken: 3, stamina: 1, score: 0);

        Assert.Equal(
            "5 health traded below the best: deals 2 less damage, kills 1 fewer, takes 2 more damage, costs 1 more turn of stamina.",
            PlayWhy.Of(2, lower, best, null));
    }

    [Fact]
    public void A_play_that_saves_stamina_or_damage_says_so_in_its_favour()
    {
        var best = Play(damage: 5, kills: 1, healing: 0, taken: 4, stamina: 2, score: 2);
        var lower = Play(damage: 4, kills: 1, healing: 0, taken: 1, stamina: 0, score: 1);

        Assert.Equal(
            "1 health traded below the best: deals 1 less damage, takes 3 less damage, saves 2 turns of stamina.",
            PlayWhy.Of(3, lower, best, null));
    }

    [Fact]
    public void A_play_that_loses_a_card_says_what_the_turns_it_takes_away_are_worth()
    {
        var best = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 0, score: 5);
        var lower = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 1, score: 2.6) with { StaminaWorth = 2.4 };

        Assert.Equal(
            "2.4 health traded below the best: costs 1 more turn of stamina, worth 2.4.",
            PlayWhy.Of(2, lower, best, null));
    }

    [Fact]
    public void A_play_that_keeps_a_card_the_best_loses_says_what_that_saves()
    {
        var best = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 2, score: 5) with { StaminaWorth = 4.8 };
        var lower = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 0, score: 4.9);

        Assert.Equal(
            "0.1 health traded below the best: saves 2 turns of stamina, worth 4.8.",
            PlayWhy.Of(2, lower, best, null));
    }

    [Fact]
    public void A_price_that_rounds_to_nothing_is_left_out()
    {
        var best = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 0, score: 5);
        var lower = Play(damage: 6, kills: 2, healing: 0, taken: 1, stamina: 1, score: 4.97) with { StaminaWorth = 0.03 };

        var why = PlayWhy.Of(2, lower, best, null);

        Assert.Contains("costs 1 more turn of stamina", why, StringComparison.Ordinal);
        Assert.DoesNotContain("worth", why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lower_play_whose_difference_is_all_small_says_so()
    {
        var best = Play(damage: 4, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2);
        var lower = Play(damage: 3.8, kills: 1, healing: 0, taken: 2.3, stamina: 0, score: 1.6);

        Assert.Equal("0.4 health traded below the best, from small differences.", PlayWhy.Of(2, lower, best, null));
    }

    // ---- one rounding (docs/phase-3-plan.md §3i) ----

    [Fact]
    public void A_difference_is_taken_between_the_figures_as_they_are_shown()
    {
        var best = Play(damage: 3.26, kills: 1, healing: 0, taken: 2, stamina: 0, score: 3.26);
        var next = Play(damage: 2.74, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2.74);

        // 3.3 and 2.7 are shown, which are 0.6 apart, though the figures are only 0.52 apart.
        Assert.EndsWith("Over the next play it deals 0.6 more damage.", PlayWhy.Of(1, best, best, next), StringComparison.Ordinal);
        Assert.Equal("0.6 health traded below the best: deals 0.6 less damage.", PlayWhy.Of(2, next, best, null));
    }

    [Fact]
    public void Figures_that_are_shown_the_same_make_no_difference()
    {
        var best = Play(damage: 2.04, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2.04);
        var next = Play(damage: 1.96, kills: 1, healing: 0, taken: 2, stamina: 0, score: 1.96);

        Assert.EndsWith("The next play is within rounding.", PlayWhy.Of(1, best, best, next), StringComparison.Ordinal);
    }

    [Fact]
    public void A_difference_of_just_a_step_between_the_shown_figures_is_said()
    {
        // 2.8 less 2.3 is a hair under 0.5 in binary: it is still the 0.5 the tiles show.
        var best = Play(damage: 2.8, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2);
        var next = Play(damage: 2.3, kills: 1, healing: 0, taken: 2, stamina: 0, score: 2);

        Assert.EndsWith("Over the next play it deals 0.5 more damage.", PlayWhy.Of(1, best, best, next), StringComparison.Ordinal);
    }

    [Fact]
    public void Numbers_read_the_same_whatever_the_machines_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // The test host runs without ICU, so a comma-decimal culture is made rather than looked up.
            var commaDecimal = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            commaDecimal.NumberFormat.NumberDecimalSeparator = ",";
            CultureInfo.CurrentCulture = commaDecimal;
            var only = Play(damage: 2.5, kills: 0, healing: 0, taken: 0.5, stamina: 0, score: 2);

            Assert.Equal("Trades the most health: 2.5 damage, 0 kills, 0.5 still to take.", PlayWhy.Of(1, only, only, null));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
