using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// The monsters still to act, played in the game's order, each on the board the ones before it leave (docs/phase-3-completion-plan.md §3n,
/// decisions 2 to 4). The board is a straight corridor of eight hexes, so nobody can get past an enemy and who can reach whom is plain.
/// Every monster has Move 3 and a melee attack, and its card is face up.
/// </summary>
public sealed class OrderedForecastTests
{
    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private const string MoveAndStrike = "        Move1:\n            Move: 0\n        Attack1:\n            Attack: 0\n";
    private const string Wolf = "WolfID";

    private static BoardMap Map() => BoardMap.From(JournalReader.Read([Corridor]).Events.Single());

    private static string MonsterYaml(string id, string? normal, int attack, int card) =>
        $"Parser: Enemy\nID: {id}\nLocKey: ${id}$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [{card}, 990]\n{(normal is null ? "" : $"NonEliteVariant: {normal}\n")}Level1:\n    Health: 6\n    Move: 3\n    Attack: {attack}\n    Range: 0\n    Target: 1\n";

    private static MonsterAbilityCard Card(int id, int initiative) =>
        MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: {id}\nInitiative: {initiative}\nShuffle: False\nData:\n    Abilities:\n{MoveAndStrike}").Root);

    private static AttackModifierCard Mod(string name, ModifierMath math) =>
        new(name, math, Shuffle: false, Rolling: false, IsBless: false, IsCurse: false, AddTarget: false, YMapping.Empty);

    /// <summary>Monsters by id, attack, the card face up and the normal kind an elite shares its deck with. Every card's initiative is its id less 850.</summary>
    private static RulesDatabase Rules((string Name, int Count)[] modifierDeck, params (string Id, int Attack, int Card, string? Normal)[] monsters)
    {
        var classes = monsters.ToImmutableDictionary(m => m.Id, m => MonsterParser.Parse(YamlReader.Parse(MonsterYaml(m.Id, m.Normal, m.Attack, m.Card)).Root));
        var catalogue = new[]
        {
            Mod("Plus0", new ModifierMath(ModifierOperation.Add, 0)),
            Mod("Double", new ModifierMath(ModifierOperation.Multiply, 2)),
        };
        return new RulesDatabase(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: catalogue.ToImmutableDictionary(card => card.Name),
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty.Add("Monster", new AttackModifierDeck("Monster", true, false, [.. modifierDeck.Select(e => new DeckEntry(e.Name, e.Count))])),
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: classes,
            MonsterCards: monsters.Select(m => m.Card).Append(990).Distinct().ToImmutableDictionary(card => card, card => Card(card, card - 850)),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));
    }

    private static readonly (string, int)[] Exact = [("Plus0", 20)];

    private static BoardFigure Monster(int x, string classId = "OozeID", int? card = 901, string guid = "") =>
        new(FigureRole.Monster, classId, "enemy", x, 0, 1, [], false, [], guid.Length > 0 ? guid : $"{classId}{x}", 6) { Card = card };

    private static BoardFigure Hero(int x, string classId = "AxeID", params string[] conditions) =>
        new(FigureRole.Player, classId, "", x, 0, 1, [.. conditions], false, [], "", 20);

    private static BoardFigure Summon(int x, int health) =>
        new(FigureRole.HeroSummon, Wolf, "", x, 0, 1, [], false, [], "", health);

    private static LiveBoard Board(params BoardFigure[] figures) => new(1, "ActionSelection", [.. figures]);

    private static ThreatForecast Ordered(RulesDatabase rules, params BoardFigure[] figures) =>
        OrderedForecast.Forecast(rules, Map(), Board(figures), MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven);

    private static ThreatForecast Alone(RulesDatabase rules, params BoardFigure[] figures) =>
        ThreatForecaster.Forecast(rules, Map(), Board(figures), MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven);

    private static double Taken(ThreatForecast forecast, string classId) => forecast.Targets.Single(target => target.ClassId == classId).Expected;

    // ---- elements (docs/phase-3-completion-plan.md §3o, E4) ----

    /// <summary>The card as one that attacks 1 harder for the element.</summary>
    private static RulesDatabase Consuming(RulesDatabase rules, int card, string element) =>
        rules with
        {
            MonsterCards = rules.MonsterCards.SetItem(card, rules.MonsterCards[card] with
            {
                Consumes = [new ElementConsume("C", [element], [new AbilityOverride("B", "Attack1", YamlReader.Parse("Strength: 1").Root)], [], [])],
            }),
        };

    private static RulesDatabase Infusing(RulesDatabase rules, int card, string element) =>
        rules with { MonsterCards = rules.MonsterCards.SetItem(card, rules.MonsterCards[card] with { Infusions = [element] }) };

    private static LiveBoard With(string strong, params BoardFigure[] figures) =>
        Board(figures) with { Elements = ElementBoard.None.With(strong, ElementStrength.Strong) };

    private static double AloneOn(RulesDatabase rules, LiveBoard board) =>
        Taken(ThreatForecaster.Forecast(rules, Map(), board, MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven), "AxeID");

    private static double OrderedOn(RulesDatabase rules, LiveBoard board) =>
        Taken(OrderedForecast.Forecast(rules, Map(), board, MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven), "AxeID");

    [Fact]
    public void Every_monster_of_a_kind_gets_what_its_card_does_with_an_element_that_is_there()
    {
        var rules = Consuming(Rules(Exact, ("OozeID", 2, 901, null)), 901, "Ice");
        BoardFigure[] figures = [Monster(2), Hero(3), Monster(4)];

        Assert.Equal(6.0, AloneOn(rules, With("Ice", figures)), precision: 6);
        Assert.Equal(4.0, AloneOn(rules, With("Fire", figures)), precision: 6);
        Assert.Equal(6.0, OrderedOn(rules, With("Ice", figures)), precision: 6);
    }

    [Fact]
    public void An_element_the_partys_turn_infused_has_landed_when_the_monsters_act()
    {
        var rules = Consuming(Rules(Exact, ("OozeID", 2, 901, null)), 901, "Ice");
        var board = Board(Monster(2), Hero(3)) with { Elements = ElementBoard.None.Infuse("Ice") };

        Assert.Equal(3.0, AloneOn(rules, board), precision: 6);
        Assert.Equal(3.0, OrderedOn(rules, board), precision: 6);
    }

    [Fact]
    public void The_advisors_forecast_is_not_the_same_with_an_element_a_monsters_card_takes()
    {
        var rules = Consuming(Rules(Exact, ("OozeID", 2, 901, null)), 901, "Ice");
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);
        BoardFigure[] figures = [Monster(2), Hero(3)];

        Assert.Equal(2.0, reply(Board(figures)).ToParty["AxeID"], precision: 6);
        Assert.Equal(3.0, reply(With("Ice", figures)).ToParty["AxeID"], precision: 6);
        Assert.Equal(2.0, reply(With("Fire", figures)).ToParty["AxeID"], precision: 6);
    }

    [Fact]
    public void In_order_an_element_one_kind_used_is_gone_for_the_next()
    {
        var rules = Consuming(Consuming(Rules(Exact, ("OozeID", 2, 901, null), ("ZombieID", 2, 902, null)), 901, "Fire"), 902, "Fire");

        var taken = OrderedOn(rules, With("Fire", Monster(2), Hero(3), Monster(4, "ZombieID", card: 902)));

        Assert.Equal(5.0, taken, precision: 6); // 3 from the first, which used the Fire, and 2 from the second
    }

    [Fact]
    public void In_order_what_one_kind_infuses_is_there_for_the_next()
    {
        var rules = Consuming(Infusing(Rules(Exact, ("OozeID", 2, 901, null), ("ZombieID", 2, 902, null)), 901, "Earth"), 902, "Earth");

        var taken = OrderedOn(rules, Board(Monster(2), Hero(3), Monster(4, "ZombieID", card: 902)));

        Assert.Equal(5.0, taken, precision: 6);
    }

    [Fact]
    public void A_monster_ends_elsewhere_when_one_before_it_takes_the_only_hex_next_to_its_focus()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        BoardFigure[] figures = [Hero(0), Monster(3), Monster(4)];

        var ordered = Ordered(rules, figures);

        Assert.Equal(4.0, Taken(Alone(rules, figures), "AxeID"), precision: 6); // each on its own gets next to the Axe
        Assert.Equal(2.0, Taken(ordered, "AxeID"), precision: 6);
        var second = ordered.ByCard.Single(monster => monster.Figure == 2).Parts.Single();
        Assert.Equal(new EndTile(4, 0, 1.0), Assert.Single(second.Ends)); // with no hex left to attack from it has no focus, and stays
    }

    [Fact]
    public void A_monster_goes_for_the_character_once_one_before_it_has_surely_killed_the_summon()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));
        BoardFigure[] figures = [Monster(2), Summon(3, health: 2), Monster(4), Hero(6)];

        var ordered = Ordered(rules, figures);

        Assert.Equal(0.0, Taken(Alone(rules, figures), "AxeID"), precision: 6);
        Assert.Equal(3.0, Taken(ordered, "AxeID"), precision: 6);
        Assert.Equal(3.0, Taken(ordered, Wolf), precision: 6);
    }

    [Fact]
    public void An_elite_attacks_before_a_normal_monster_of_its_kind()
    {
        // Only the elite's 4 kills the summon; were the normal one first, its 2 would not, and the Axe behind it would be safe.
        var rules = Rules(Exact, ("OozeID", 2, 901, null), ("OozeEliteID", 4, 901, "OozeID"));
        BoardFigure[] figures = [Monster(4), Summon(3, health: 3), Monster(2, "OozeEliteID"), Hero(6)];

        var ordered = Ordered(rules, figures);

        Assert.Equal(2.0, Taken(ordered, "AxeID"), precision: 6);
        Assert.Equal(4.0, Taken(ordered, Wolf), precision: 6);
    }

    [Fact]
    public void The_kind_with_the_lower_card_attacks_first()
    {
        // "ZombieID" sorts after "OozeID", but its card is the earlier one.
        var rules = Rules(Exact, ("OozeID", 2, 940, null), ("ZombieID", 4, 901, null));
        BoardFigure[] figures = [Monster(4, card: 940), Summon(3, health: 3), Monster(2, "ZombieID"), Hero(6)];

        Assert.Equal(2.0, Taken(Ordered(rules, figures), "AxeID"), precision: 6);
    }

    [Fact]
    public void The_chance_the_summon_is_dead_comes_from_the_draws_and_a_later_attack_is_split_by_it()
    {
        // Attack 2 against 4 health, from a deck of one +0 and one x2: dead half the time. Dead half the time, the second monster goes for
        // the Axe; alive, it attacks the summon again. Each attack does 3 on average.
        var rules = Rules([("Plus0", 1), ("Double", 1)], ("OozeID", 2, 901, null));
        BoardFigure[] figures = [Monster(2), Summon(3, health: 4), Monster(4), Hero(6)];

        var ordered = Ordered(rules, figures);

        Assert.Equal(4.5, Taken(ordered, Wolf), precision: 6);
        Assert.Equal(1.5, Taken(ordered, "AxeID"), precision: 6);
        var second = ordered.ByCard.Single(monster => monster.Figure == 2).Parts.Single();
        Assert.Equal(1.5, second.Expected["AxeID"], precision: 6);
        Assert.Equal(1.5, second.Expected[Wolf], precision: 6);
    }

    [Fact]
    public void A_monster_that_changes_whom_it_goes_for_when_a_summon_dies_is_said()
    {
        var rules = Rules([("Plus0", 1), ("Double", 1)], ("OozeID", 2, 901, null));

        var redirect = Assert.Single(Ordered(rules, Monster(2), Summon(3, health: 4), Monster(4), Hero(6)).Redirects);

        Assert.Equal((2, 1, 3), (redirect.Monster, redirect.Dead, redirect.Target));
        Assert.Equal(0.5, redirect.Chance, precision: 6);
    }

    [Fact]
    public void It_is_said_too_when_the_summon_is_surely_dead_by_then()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));

        var redirect = Assert.Single(Ordered(rules, Monster(2), Summon(3, health: 2), Monster(4), Hero(6)).Redirects);

        Assert.Equal((2, 1, 3, 1.0), (redirect.Monster, redirect.Dead, redirect.Target, redirect.Chance));
    }

    [Fact]
    public void Nothing_is_said_when_the_summon_lives_or_nobody_goes_for_it_afterwards()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));

        Assert.Empty(Ordered(rules, Monster(2), Summon(3, health: 10), Monster(4), Hero(6)).Redirects);
        Assert.Empty(Ordered(rules, Monster(2), Summon(3, health: 2), Hero(6)).Redirects);
    }

    [Fact]
    public void The_advice_line_names_who_goes_for_whom_and_how_likely()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));
        var redirect = new MonsterRedirect("OozeID@4,0", "OozeID", "WolfID", FigureRole.HeroSummon, "AxeID", FigureRole.Player, 0.35);

        Assert.Equal("The OozeID then goes for the AxeID if the WolfID is dead (35%).", PlayText.RedirectLine(rules, redirect));
        Assert.Equal("The OozeID then goes for the AxeID once the WolfID is dead.", PlayText.RedirectLine(rules, redirect with { Chance = 1 }));
    }

    [Fact]
    public void A_sleeping_monster_does_not_act()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        BoardFigure[] figures = [Monster(2) with { Conditions = ["Sleep"] }, Hero(3)];

        Assert.Equal(0.0, Taken(Ordered(rules, figures), "AxeID"), precision: 6);
        Assert.Equal(0.0, Taken(Alone(rules, figures), "AxeID"), precision: 6);
    }

    [Fact]
    public void A_sleeping_character_is_not_what_a_monster_goes_for()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        BoardFigure[] figures = [Hero(0, "BowID"), Monster(2), Hero(3, "AxeID", "Sleep")];

        var ordered = Ordered(rules, figures);

        Assert.Equal(0.0, Taken(ordered, "AxeID"), precision: 6);
        Assert.Equal(2.0, Taken(ordered, "BowID"), precision: 6);
    }

    [Fact]
    public void Only_the_monsters_asked_for_are_reported_though_the_ones_before_them_still_move()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        var board = Board(Hero(0), Monster(3), Monster(4)); // on its own the second would get next to the Axe

        var second = OrderedForecast.Forecast(rules, Map(), board, MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven, only: ImmutableHashSet.Create(2));

        Assert.Equal(0.0, Taken(second, "AxeID"), precision: 6); // the first monster is in its way
        Assert.Equal(2, Assert.Single(second.ByCard).Figure);
    }

    [Fact]
    public void The_advisors_reply_plays_the_monsters_in_order_when_their_cards_show()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);

        var shown = reply(Board(Hero(0), Monster(3), Monster(4)));
        var hidden = reply(Board(Hero(0), Monster(3, card: null), Monster(4, card: null)));

        Assert.True(shown.Ordered);
        Assert.Equal(2.0, shown.ToParty["AxeID"], precision: 6);
        Assert.False(hidden.Ordered);
        Assert.Equal(4.0, hidden.ToParty["AxeID"], precision: 6);
    }

    [Fact]
    public void A_monster_asked_about_again_with_a_condition_is_still_behind_those_before_it()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null));
        var board = Board(Hero(0), Monster(3), Monster(4));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1)(board);

        var second = reply.Alone!(MonsterReply.KeyOf(board.Figures[2]), ["Muddle"]);

        Assert.Equal(0.0, second.ToParty.GetValueOrDefault("AxeID"), precision: 6);
    }

    [Fact]
    public void A_summon_given_more_health_is_forecast_again()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);

        var frail = reply(Board(Monster(2), Summon(3, health: 2), Monster(4), Hero(6)));
        var hale = reply(Board(Monster(2), Summon(3, health: 10), Monster(4), Hero(6)));

        Assert.Equal(3.0, frail.ToParty["AxeID"], precision: 6);
        Assert.Equal(0.0, hale.ToParty["AxeID"], precision: 6);
    }

    [Fact]
    public void A_shield_a_play_gave_the_summon_comes_off_the_blows_that_could_kill_it()
    {
        var rules = Rules(Exact, ("OozeID", 3, 901, null));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);

        var bare = reply(Board(Monster(2), Summon(3, health: 3), Monster(4), Hero(6)));
        var shielded = reply(Board(Monster(2), Summon(3, health: 3) with { Shield = 2 }, Monster(4), Hero(6)));

        Assert.Equal(3.0, bare.ToParty["AxeID"], precision: 6);
        Assert.Equal(0.0, shielded.ToParty["AxeID"], precision: 6); // 1 from each blow leaves it standing
        Assert.Equal(6.0, shielded.ToParty[Wolf], precision: 6); // what the shield takes off is counted where shields are priced
    }

    [Fact]
    public void An_ordered_reply_is_not_made_again_without_a_summon()
    {
        // The order has already said what the later monsters do once it dies, so §3k's pass-on has nothing to add.
        var rules = Rules(Exact, ("OozeID", 3, 901, null));
        var board = Board(Monster(2), Summon(3, health: 2), Monster(4), Hero(6));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1)(board);

        var coming = Coming.Of(reply, board).RemadeBy(_ => throw new InvalidOperationException("made again"));

        Assert.Null(coming.Without([1]));
    }

    [Fact]
    public void The_order_applies_only_when_every_monster_still_to_act_shows_its_card()
    {
        var rules = Rules(Exact, ("OozeID", 2, 901, null), ("ZombieID", 2, 940, null));
        var decks = MonsterDeckTracker.From(rules, [], 1);

        Assert.True(OrderedForecast.Applies(rules, Board(Monster(2), Monster(4, "ZombieID", card: 940), Hero(6)), decks));
        Assert.False(OrderedForecast.Applies(rules, Board(Monster(2), Monster(4, "ZombieID", card: null), Hero(6)), decks));
        Assert.False(OrderedForecast.Applies(rules, Board(Monster(2, card: null), Hero(6)), decks));
        Assert.False(OrderedForecast.Applies(rules, Board(Hero(6)), decks)); // nobody to order
        Assert.False(OrderedForecast.Applies(rules, Board(Monster(2), Hero(6)), MonsterDeckTracker.From(rules, [], 2))); // next round's cards are not drawn
    }
}
