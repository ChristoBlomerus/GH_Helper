using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// Which cards of a monster's ability deck are still to come. The game never shows the next card, but each round's card is in the events
/// once its monsters act, so the cards drawn since the last reshuffle can be taken off the deck. A deck reshuffles when a card with the
/// shuffle mark was drawn, or when the last card was.
/// </summary>
public sealed class MonsterDeckTrackerTests
{
    private static string DeckYaml(string id, string? normal) =>
        $"Parser: Enemy\nID: {id}\nLocKey: ${id}$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [901, 902, 903, 904]\n{(normal is null ? "" : $"NonEliteVariant: {normal}\n")}Level1:\n    Health: 6\n    Move: 3\n    Attack: 2\n    Range: 1\n    Target: 1\n";

    private static MonsterAbilityCard Card(int id, bool shuffle = false) =>
        MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: {id}\nInitiative: {id - 850}\nShuffle: {(shuffle ? "True" : "False")}\nData:\n    Abilities:\n").Root);

    private static RulesDatabase Rules(IEnumerable<MonsterAbilityCard> cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty
                .Add("OozeID", MonsterParser.Parse(YamlReader.Parse(DeckYaml("OozeID", null)).Root))
                .Add("OozeEliteID", MonsterParser.Parse(YamlReader.Parse(DeckYaml("OozeEliteID", "OozeID")).Root))
                .Add("RatID", MonsterParser.Parse(YamlReader.Parse(DeckYaml("RatID", null)).Root)),
            MonsterCards: cards.ToImmutableDictionary(card => card.Id),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static readonly RulesDatabase Plain = Rules([Card(901), Card(902), Card(903), Card(904)]);

    private static string Draw(string classId, int card, int round) =>
        $"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventAbilityMove\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"Enemy\",\"CardType\":\"MonsterAbility\",\"ActorClassID\":\"{classId}\",\"CardID\":{card},\"Round\":{round}}}}}";

    /// <summary>A hit made with a monster card: in a damage event the actor is the victim, and "acted on by" is the monster that played the card.</summary>
    private static string Hit(string victimClass, string attackerClass, int card, int round) =>
        $"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventActorDamaged\",\"ActorType\":\"Enemy\",\"CardType\":\"MonsterAbility\",\"ActorClassID\":\"{victimClass}\",\"ActedOnByClassID\":\"{attackerClass}\",\"ActedOnType\":\"Enemy\",\"DamageTaken\":3,\"CardID\":{card},\"Round\":{round}}}}}";

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    private static BoardFigure Showing(int? card) =>
        new(FigureRole.Monster, "OozeID", "enemy", 0, 0, 1, [], false, [], "g1", 6) { Card = card };

    [Fact]
    public void A_card_the_live_line_shows_is_this_rounds_before_any_of_its_monsters_acts()
    {
        var decks = MonsterDeckTracker.From(Plain, Journal(), round: 3);

        Assert.Equal(903, decks.CardOf(Showing(903), boardRound: 3));
        Assert.Null(decks.StateOf("OozeID")!.DrawnThisRound); // it has not had its turn for that
    }

    [Fact]
    public void A_card_shown_on_a_board_of_another_round_says_nothing_of_this_one()
    {
        var decks = MonsterDeckTracker.From(Plain, Journal(), round: 4);

        Assert.Null(decks.CardOf(Showing(903), boardRound: 3));
    }

    [Fact]
    public void Without_a_card_on_the_line_it_is_known_only_once_the_class_has_acted()
    {
        Assert.Null(MonsterDeckTracker.From(Plain, Journal(), round: 1).CardOf(Showing(null), boardRound: 1));
        Assert.Equal(902, MonsterDeckTracker.From(Plain, Journal(Draw("OozeID", 902, 1)), round: 1).CardOf(Showing(null), boardRound: 1));
    }

    [Fact]
    public void The_initiative_a_monster_is_ranked_by_is_that_of_the_card_it_shows()
    {
        var initiativeOf = SummonAi.MonsterInitiative(Plain, MonsterDeckTracker.From(Plain, Journal(), round: 1));

        Assert.Equal(54, initiativeOf(Showing(904))); // each test card's initiative is its id less 850
        Assert.Equal(52, initiativeOf(Showing(null))); // else the lower middle of the deck
    }

    [Fact]
    public void Boards_that_differ_only_in_a_monsters_card_are_forecast_apart()
    {
        var board = new LiveBoard(1, "StartTurn", [Showing(901)]);
        var other = new LiveBoard(1, "StartTurn", [Showing(902)]);

        Assert.NotEqual(TurnAdvisor.ForecastKey(board), TurnAdvisor.ForecastKey(other));
    }

    [Fact]
    public void A_deck_nobody_has_drawn_from_is_whole()
    {
        var state = MonsterDeckTracker.From(Plain, Journal(), round: 1).StateOf("OozeID");

        Assert.Equal([901, 902, 903, 904], state!.Remaining);
        Assert.Null(state.DrawnThisRound);
    }

    [Fact]
    public void Cards_drawn_in_earlier_rounds_are_off_the_deck()
    {
        var events = Journal(Draw("OozeID", 902, 1), Draw("OozeID", 904, 2));

        var state = MonsterDeckTracker.From(Plain, events, round: 3).StateOf("OozeID")!;

        Assert.Equal([901, 903], state.Remaining);
    }

    [Fact]
    public void The_card_of_the_current_round_is_known_once_a_monster_has_acted()
    {
        var events = Journal(Draw("OozeID", 902, 1), Draw("OozeID", 903, 2));

        var state = MonsterDeckTracker.From(Plain, events, round: 2).StateOf("OozeID")!;

        Assert.Equal(903, state.DrawnThisRound);
        Assert.Equal([901, 903, 904], state.Remaining); // this round's card is not counted as drawn yet: it is the one known card
    }

    [Fact]
    public void Several_monsters_of_a_class_showing_the_same_card_count_once()
    {
        var events = Journal(Draw("OozeID", 902, 1), Draw("OozeID", 902, 1), Draw("OozeID", 902, 1));

        var state = MonsterDeckTracker.From(Plain, events, round: 2).StateOf("OozeID")!;

        Assert.Equal([901, 903, 904], state.Remaining);
    }

    [Fact]
    public void Normal_and_elite_monsters_draw_from_one_deck()
    {
        var events = Journal(Draw("OozeEliteID", 902, 1), Draw("OozeID", 902, 1));

        var tracker = MonsterDeckTracker.From(Plain, events, round: 2);

        Assert.Equal([901, 903, 904], tracker.StateOf("OozeID")!.Remaining);
        Assert.Equal([901, 903, 904], tracker.StateOf("OozeEliteID")!.Remaining);
    }

    [Fact]
    public void A_shuffle_card_returns_every_card_to_the_deck_after_its_round()
    {
        var rules = Rules([Card(901), Card(902, shuffle: true), Card(903), Card(904)]);
        var events = Journal(Draw("OozeID", 901, 1), Draw("OozeID", 902, 2), Draw("OozeID", 903, 3));

        var state = MonsterDeckTracker.From(rules, events, round: 4).StateOf("OozeID")!;

        Assert.Equal([901, 902, 904], state.Remaining); // only round 3's card was drawn since the reshuffle
    }

    [Fact]
    public void Drawing_the_last_card_reshuffles_the_deck()
    {
        var events = Journal(Draw("OozeID", 901, 1), Draw("OozeID", 902, 2), Draw("OozeID", 903, 3), Draw("OozeID", 904, 4));

        var state = MonsterDeckTracker.From(Plain, events, round: 5).StateOf("OozeID")!;

        Assert.Equal([901, 902, 903, 904], state.Remaining);
    }

    [Fact]
    public void A_monster_hurt_by_another_classs_card_has_not_drawn_it()
    {
        // The Cultist's death attack, as the game logs it, hurt a Living Bones: the damage event names the victim as its actor, and carries the card.
        var events = Journal(Draw("OozeID", 902, 1), Hit(victimClass: "RatID", attackerClass: "OozeID", card: 902, round: 1));

        var tracker = MonsterDeckTracker.From(Plain, events, round: 1);

        Assert.Equal(902, tracker.StateOf("OozeID")!.DrawnThisRound);
        Assert.Null(tracker.StateOf("RatID")!.DrawnThisRound);
        Assert.Equal([901, 902, 903, 904], tracker.StateOf("RatID")!.Remaining);
    }

    [Fact]
    public void A_hit_with_a_card_is_not_a_draw_by_the_class_that_played_it_either()
    {
        // The ability events show who played a card; a hit by it adds nothing the draw does not already say, and none of it before the draw.
        var events = Journal(Hit(victimClass: "RatID", attackerClass: "OozeID", card: 902, round: 1));

        Assert.Null(MonsterDeckTracker.From(Plain, events, round: 1).StateOf("OozeID")!.DrawnThisRound);
    }

    [Fact]
    public void A_monster_with_no_deck_in_the_rules_has_no_state()
    {
        Assert.Null(MonsterDeckTracker.From(Plain, Journal(), round: 1).StateOf("GhostID"));
    }
}
