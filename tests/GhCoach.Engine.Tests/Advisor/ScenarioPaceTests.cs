using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// What a lost card is priced with: the cards left once the turn is played, what a round of the character is worth, and the rounds the
/// scenario still needs (docs/phase-3-plan.md §3i, item 16, "Where v and R come from").
/// </summary>
public sealed class ScenarioPaceTests
{
    private const string Knight = "KnightID";

    private static readonly RulesDatabase NoRules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty,
        AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
        MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
        Summons: ImmutableDictionary<string, HeroSummon>.Empty,
        Items: ImmutableDictionary<string, ItemCard>.Empty,
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty,
        Diagnostics: new ImportDiagnostics(0, []));

    private static LivePlayer Player(int hand = 8, int discard = 0, int round = 0, bool longResting = false) =>
        new(Knight, Health: 8, MaxHealth: 8, longResting, hand, round, discard, LostCount: 0, ModifierDeck: null, ModifierDeckCount: 0);

    private static string Start(int round) =>
        ("{'v':1,'kind':'live','phase':'SelectAbilityCardsOrLongRest','round':" + round + ",'players':[{'class':'" + Knight
            + "','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],'longResting':false,'hand':[],'round':[]}],'heroSummons':[],'monsters':[]}")
        .Replace('\'', '"');

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    // ---- the cards left once the turn is played ----

    [Fact]
    public void Choosing_takes_the_two_cards_out_of_the_hand_and_puts_them_in_the_discard_pile()
    {
        var (hand, discard) = ScenarioPace.AfterThePlay(Player(hand: 8, discard: 1), choosing: true);

        Assert.Equal(6, hand);
        Assert.Equal(3, discard);
    }

    [Fact]
    public void Once_the_cards_are_chosen_the_hand_is_what_it_is_and_the_round_pile_counts_as_discarded()
    {
        var (hand, discard) = ScenarioPace.AfterThePlay(Player(hand: 6, discard: 1, round: 2), choosing: false);

        Assert.Equal(6, hand);
        Assert.Equal(3, discard);
    }

    [Fact]
    public void A_hand_of_one_card_does_not_go_below_nothing_while_choosing()
    {
        var (hand, discard) = ScenarioPace.AfterThePlay(Player(hand: 1, discard: 4), choosing: true);

        Assert.Equal(0, hand);
        Assert.Equal(6, discard);
    }

    [Fact]
    public void Counts_a_line_does_not_have_are_read_as_nothing()
    {
        var (hand, discard) = ScenarioPace.AfterThePlay(Player(hand: -1, discard: -3, round: -2), choosing: false);

        Assert.Equal(0, hand);
        Assert.Equal(0, discard);
    }

    // ---- the price ----

    [Fact]
    public void A_character_that_long_rests_is_charged_nothing()
    {
        var price = ScenarioPace.For(NoRules, Journal(Start(3)), Player(longResting: true), round: 3, choosing: true);

        Assert.Same(StaminaPrice.Free, price);
        Assert.Equal(0, price.Of(2));
    }

    [Fact]
    public void A_journal_with_no_round_start_is_priced_at_the_usual_round_and_the_usual_scenario_less_the_rounds_played()
    {
        var price = ScenarioPace.For(NoRules, Journal(), Player(), round: 5, choosing: true);

        Assert.Equal(ScenarioPace.UsualRoundValue, price.TurnValue);
        Assert.Equal(ScenarioPace.UsualScenarioRounds - 5, price.RoundsNeeded);
    }

    [Fact]
    public void A_scenario_that_has_run_past_the_usual_length_still_needs_a_round()
    {
        var price = ScenarioPace.For(NoRules, Journal(), Player(), round: ScenarioPace.UsualScenarioRounds + 6, choosing: true);

        Assert.Equal(1, price.RoundsNeeded);
    }

    [Fact]
    public void The_price_is_made_from_the_cards_left_once_the_turn_is_played()
    {
        var player = Player(hand: 8, discard: 1);

        var choosing = ScenarioPace.For(NoRules, Journal(), player, round: 2, choosing: true);
        var chosen = ScenarioPace.For(NoRules, Journal(), player, round: 2, choosing: false);

        Assert.Equal((6, 3), (choosing.Hand, choosing.Discard));
        Assert.Equal((8, 1), (chosen.Hand, chosen.Discard));
    }

    [Fact]
    public void With_fewer_than_two_rounds_behind_it_a_character_is_worth_the_usual_round()
    {
        var price = ScenarioPace.For(NoRules, Journal(Start(1), Start(2)), Player(), round: 2, choosing: true);

        Assert.Equal(ScenarioPace.UsualRoundValue, price.TurnValue);
    }

    [Fact]
    public void A_character_the_journal_has_not_shown_is_worth_the_usual_round_however_late_it_is()
    {
        var journal = Journal(Start(1), Start(2), Start(3), Start(4));

        var price = ScenarioPace.For(NoRules, journal, Player(), round: 4, choosing: true);

        Assert.Equal(ScenarioPace.UsualRoundValue, price.TurnValue);
    }

    [Fact]
    public void The_same_round_start_gives_the_same_price_each_time_it_is_asked()
    {
        var journal = Journal(Start(1), Start(2), Start(3));
        var player = Player(hand: 7, discard: 1);

        var first = ScenarioPace.For(NoRules, journal, player, round: 3, choosing: true);
        var second = ScenarioPace.For(NoRules, journal, player, round: 3, choosing: true);

        Assert.Equal(first, second);
    }

    [Fact]
    public void A_lost_card_is_free_while_the_cards_last_longer_than_the_scenario_needs()
    {
        var price = ScenarioPace.For(NoRules, Journal(), Player(hand: 8, discard: 0), round: 14, choosing: true);

        Assert.Equal(0, price.Of(1));
    }
}
