using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// The threat forecast (P2-M4): for each character, how much damage the monsters still to act this round are expected to do, from the
/// monster AI's prediction for every card their deck may still draw, weighted by the monster attack modifier deck. The board is a straight
/// corridor of eight hexes, so who can reach whom is plain.
/// </summary>
public sealed class ThreatForecasterTests(ITestOutputHelper output)
{
    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private const string Melee = "        Attack1:\n            Attack: 0\n";
    private const string Stay = "        Move1:\n            Move: 0\n";
    private const string SummonOnly = "        Summon1:\n            Summon: SomethingID\n";

    private static BoardMap Map() => BoardMap.From(JournalReader.Read([Corridor]).Events.Single());

    private static string OozeYaml(string id, string? normal, int attack, params int[] cards) =>
        $"Parser: Enemy\nID: {id}\nLocKey: ${id}$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [{string.Join(", ", cards)}]\n{(normal is null ? "" : $"NonEliteVariant: {normal}\n")}Level1:\n    Health: 6\n    Move: 3\n    Attack: {attack}\n    Range: 0\n    Target: 1\n";

    private static MonsterAbilityCard Card(int id, string abilities, int initiative = 50) =>
        MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: {id}\nInitiative: {initiative}\nShuffle: False\nData:\n    Abilities:\n{abilities}").Root);

    private static AttackModifierCard Mod(string name, ModifierMath math) =>
        new(name, math, Shuffle: false, Rolling: false, IsBless: false, IsCurse: false, AddTarget: false, YMapping.Empty);

    private static RulesDatabase Rules(MonsterAbilityCard[] cards, params (string Id, int Attack, int[] Deck)[] monsters) =>
        RulesWith(cards, [("Plus0", 20)], monsters);

    private static RulesDatabase RulesWith(MonsterAbilityCard[] cards, (string Name, int Count)[] modifierDeck, params (string Id, int Attack, int[] Deck)[] monsters)
    {
        var classes = monsters.ToImmutableDictionary(m => m.Id, m => MonsterParser.Parse(YamlReader.Parse(OozeYaml(m.Id, null, m.Attack, m.Deck)).Root));
        var catalogue = new[]
        {
            Mod("Plus0", new ModifierMath(ModifierOperation.Add, 0)),
            Mod("Double", new ModifierMath(ModifierOperation.Multiply, 2)),
            Mod("Null", new ModifierMath(ModifierOperation.Multiply, 0)),
        };
        return new RulesDatabase(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: catalogue.ToImmutableDictionary(card => card.Name),
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty.Add("Monster", new AttackModifierDeck("Monster", true, false, [.. modifierDeck.Select(e => new DeckEntry(e.Name, e.Count))])),
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: classes,
            MonsterCards: cards.ToImmutableDictionary(card => card.Id),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));
    }

    private static BoardFigure Ooze(int x, string guid = "g1", string classId = "OozeID") =>
        new(FigureRole.Monster, classId, "enemy", x, 0, 1, [], false, [], guid, 6);

    private static BoardFigure Hero(int x, int health, string classId = "AxeID") =>
        new(FigureRole.Player, classId, "", x, 0, 1, [], false, [], "", health);

    private static ThreatForecast Forecast(RulesDatabase rules, params BoardFigure[] figures) =>
        ThreatForecaster.Forecast(rules, Map(), new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]), MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven);

    private static TargetThreat Of(ThreatForecast forecast, string classId) => forecast.Targets.Single(t => t.ClassId == classId);

    [Fact]
    public void A_card_the_board_shows_is_the_only_one_forecast()
    {
        // Either card may come, and one attacks: without the card face up the Axe expects half of 2.
        var rules = Rules([Card(901, Melee), Card(902, Stay)], ("OozeID", 2, [901, 902]));

        Assert.Equal(1.0, Of(Forecast(rules, Ooze(0), Hero(1, health: 5)), "AxeID").Expected, precision: 6);
        Assert.Equal(0.0, Of(Forecast(rules, Ooze(0) with { Card = 902 }, Hero(1, health: 5)), "AxeID").Expected, precision: 6);
        Assert.Equal(2.0, Of(Forecast(rules, Ooze(0) with { Card = 901 }, Hero(1, health: 5)), "AxeID").Expected, precision: 6);
    }

    [Fact]
    public void A_melee_monster_beside_a_character_is_sure_to_hit_for_its_attack()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 5)), "AxeID");

        Assert.Equal(2.0, axe.Expected, precision: 6);
        Assert.Equal(1.0, axe.ChanceHit, precision: 6);
        Assert.Equal(0.0, axe.ChanceDown, precision: 6); // 2 damage does not take 5 health
    }

    [Fact]
    public void A_character_whose_health_is_no_more_than_the_damage_is_sure_to_go_down()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 2)), "AxeID");

        Assert.Equal(1.0, axe.ChanceDown, precision: 6);
    }

    [Theory]
    [InlineData("Plus0", 3.0)]
    [InlineData("Double", 6.0)]
    public void An_attack_on_a_poisoned_character_is_one_stronger_before_the_modifier_is_drawn(string modifier, double expected)
    {
        var rules = RulesWith([Card(901, Melee)], [(modifier, 1)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 9) with { Conditions = ["Poison"] }), "AxeID");

        Assert.Equal(expected, axe.Expected, precision: 6);
    }

    [Fact]
    public void A_monster_that_cannot_reach_anyone_threatens_nothing()
    {
        var rules = Rules([Card(901, Stay + Melee)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(7, health: 5)), "AxeID");

        Assert.Equal(0.0, axe.Expected, precision: 6);
        Assert.Equal(0.0, axe.ChanceHit, precision: 6);
    }

    [Fact]
    public void Two_monsters_in_reach_add_their_damage()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0, "g1"), Ooze(2, "g2"), Hero(1, health: 9)), "AxeID");

        Assert.Equal(4.0, axe.Expected, precision: 6);
    }

    [Fact]
    public void The_advisors_replies_name_each_boards_own_monster_though_the_boards_look_alike()
    {
        // The second board's Ooze is the one read on (2,0), pushed onto (0,0) where the first board's stands.
        var reply = TurnAdvisor.MonstersReply(Rules([Card(901, Melee)], ("OozeID", 2, [901])), Map(), [], 1);
        var first = Ooze(0, "g1");
        var second = Ooze(2, "g2") with { X = 0 };

        var one = reply(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [first, Hero(1, health: 9)]));
        var other = reply(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [second, Hero(1, health: 9)]));

        Assert.Equal([MonsterReply.KeyOf(first)], one.ByMonster!.Keys);
        Assert.Equal([MonsterReply.KeyOf(second)], other.ByMonster!.Keys);
    }

    [Fact]
    public void The_attack_modifier_deck_sets_the_expected_damage()
    {
        // One double and one plus-zero: an attack of 2 averages (4 + 2) / 2 = 3.
        var rules = RulesWith([Card(901, Melee)], [("Plus0", 1), ("Double", 1)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 9)), "AxeID");

        Assert.Equal(3.0, axe.Expected, precision: 6);
    }

    [Fact]
    public void A_null_card_can_make_a_hit_do_nothing()
    {
        var rules = RulesWith([Card(901, Melee)], [("Plus0", 3), ("Null", 1)], ("OozeID", 2, [901]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 9)), "AxeID");

        Assert.Equal(0.75, axe.ChanceHit, precision: 6);
        Assert.Equal(1.5, axe.Expected, precision: 6);
    }

    [Fact]
    public void Each_card_still_in_the_deck_is_equally_likely()
    {
        // Half the deck attacks and half only stays put out of reach.
        var rules = Rules([Card(901, Melee), Card(902, Stay)], ("OozeID", 2, [901, 902]));

        var axe = Of(Forecast(rules, Ooze(0), Hero(1, health: 9)), "AxeID");

        Assert.Equal(0.5, axe.ChanceHit, precision: 6);
        Assert.Equal(1.0, axe.Expected, precision: 6);
    }

    [Fact]
    public void A_monster_that_has_already_played_its_card_this_round_adds_nothing()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));
        var acted = JournalReader.Read(["{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAbilityAttack\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"Enemy\",\"CardType\":\"MonsterAbility\",\"ActorClassID\":\"OozeID\",\"CardID\":901,\"Round\":1}}"]).Events;
        var board = new LiveBoard(1, "Action", [Ooze(0), Hero(1, health: 5)]);

        var forecast = ThreatForecaster.Forecast(rules, Map(), board, MonsterDeckTracker.From(rules, acted, 1), MonsterRules.Gloomhaven);

        Assert.Equal(0.0, Of(forecast, "AxeID").Expected, precision: 6);
        Assert.Equal(0, forecast.Acting);
    }

    [Fact]
    public void Each_monster_class_that_will_act_is_named_with_its_share_of_the_damage()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]), ("GhoulID", 3, [901]));

        var axe = Of(Forecast(rules, Ooze(0, "g1"), Ooze(2, "g2", "GhoulID"), Hero(1, health: 9)), "AxeID");

        Assert.Equal([("GhoulID", 3.0), ("OozeID", 2.0)], axe.Sources.Select(s => (s.MonsterClassId, s.Expected)));
    }

    [Fact]
    public void Each_monster_that_will_act_is_named_with_the_damage_it_alone_is_expected_to_do()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]), ("GhoulID", 3, [901]));

        var forecast = Forecast(rules, Ooze(0, "g1"), Ooze(2, "g2", "GhoulID"), Hero(1, health: 9));

        Assert.Equal(
            [("OozeID", 0, 2.0), ("GhoulID", 2, 3.0)],
            forecast.Monsters.OrderBy(monster => monster.X).Select(monster => (monster.ClassId, monster.X, monster.Expected["AxeID"])));
    }

    [Fact]
    public void The_monsters_shares_add_up_to_what_the_character_is_expected_to_take()
    {
        var rules = Rules([Card(901, Melee), Card(902, Stay)], ("OozeID", 2, [901, 902]), ("GhoulID", 3, [901]));

        var forecast = Forecast(rules, Ooze(0, "g1"), Ooze(2, "g2", "GhoulID"), Hero(1, health: 9));

        Assert.Equal(Of(forecast, "AxeID").Expected, forecast.Monsters.Sum(monster => monster.Expected.GetValueOrDefault("AxeID")), precision: 9);
        Assert.Equal(1.0, forecast.Monsters.Single(monster => monster.ClassId == "OozeID").Expected["AxeID"], precision: 9); // it attacks on one card of two
    }

    [Fact]
    public void A_monster_that_reaches_no_one_has_no_share()
    {
        var rules = Rules([Card(901, Stay + Melee)], ("OozeID", 2, [901]));

        var forecast = Forecast(rules, Ooze(0), Hero(7, health: 5));

        Assert.Empty(forecast.Monsters);
    }

    private const string RangedAttack = "        Attack1:\n            Attack: 0\n            Range: 3\n";

    private static ImmutableDictionary<int, double> AttacksOn(MonsterShare share, string classId) => share.Attacks[classId];

    [Fact]
    public void A_melee_monster_beside_a_character_makes_one_attack_from_one_hex_away()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var share = Assert.Single(Forecast(rules, Ooze(0), Hero(1, health: 9)).Monsters);

        Assert.Equal([(1, 1.0)], AttacksOn(share, "AxeID").Select(pair => (pair.Key, pair.Value)));
    }

    [Fact]
    public void A_ranged_attack_is_counted_at_the_distance_it_is_made_from()
    {
        var rules = Rules([Card(901, RangedAttack)], ("OozeID", 2, [901]));

        var share = Assert.Single(Forecast(rules, Ooze(0), Hero(3, health: 9)).Monsters);

        Assert.Equal([(3, 1.0)], AttacksOn(share, "AxeID").Select(pair => (pair.Key, pair.Value)));
    }

    [Fact]
    public void An_attack_the_monster_may_make_on_either_of_two_characters_is_split_between_them()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var share = Assert.Single(Forecast(rules, Hero(0, 9, "AxeID"), Ooze(1), Hero(2, 9, "BowID")).Monsters);

        Assert.Equal(0.5, AttacksOn(share, "AxeID")[1], precision: 9);
        Assert.Equal(0.5, AttacksOn(share, "BowID")[1], precision: 9);
    }

    [Fact]
    public void Each_card_of_the_deck_counts_equally_in_the_attacks_a_monster_is_expected_to_make()
    {
        var rules = Rules([Card(901, Melee), Card(902, Stay)], ("OozeID", 2, [901, 902]));

        var share = Assert.Single(Forecast(rules, Ooze(0), Hero(1, health: 9)).Monsters);

        Assert.Equal(0.5, AttacksOn(share, "AxeID")[1], precision: 9); // it attacks on one card of two
    }

    [Fact]
    public void A_monster_that_reaches_no_one_makes_no_attacks()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        Assert.Empty(Forecast(rules, Ooze(0), Hero(7, health: 5)).Monsters);
    }

    [Fact]
    public void The_reply_the_advisor_asks_for_says_how_many_attacks_each_monster_makes_on_each_class_and_from_how_far()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));
        var board = new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(0), Hero(1, health: 9)]);

        var reply = GhCoach.Engine.Advisor.TurnAdvisor.MonstersReply(rules, Map(), [], 1)(board);

        var key = GhCoach.Engine.Advisor.MonsterReply.KeyOf(board.Figures[0]);
        Assert.Equal(1.0, reply.Attacks![key]["AxeID"][1], precision: 9);
    }

    [Fact]
    public void A_card_the_solver_does_not_model_is_counted_and_adds_no_damage()
    {
        var rules = Rules([Card(901, Melee), Card(902, SummonOnly)], ("OozeID", 2, [901, 902]));

        var forecast = Forecast(rules, Ooze(0), Hero(1, health: 9));

        Assert.Equal(0.5, forecast.ModelledShare, precision: 6);
        Assert.Equal(1.0, Of(forecast, "AxeID").Expected, precision: 6); // the modelled half hits for 2
    }

    private static ThreatForecast ForecastOnly(RulesDatabase rules, int monster, params BoardFigure[] figures) =>
        ThreatForecaster.Forecast(rules, Map(), new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]), MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven, only: new HashSet<int> { monster });

    private static void AssertSameShare(MonsterShare expected, MonsterShare actual)
    {
        Assert.Equal((expected.Figure, expected.ClassId), (actual.Figure, actual.ClassId));
        Assert.Equal(expected.Expected.OrderBy(pair => pair.Key), actual.Expected.OrderBy(pair => pair.Key));
        Assert.Equal(
            expected.Attacks.OrderBy(pair => pair.Key).SelectMany(byClass => byClass.Value.OrderBy(pair => pair.Key).Select(pair => (byClass.Key, pair.Key, pair.Value))),
            actual.Attacks.OrderBy(pair => pair.Key).SelectMany(byClass => byClass.Value.OrderBy(pair => pair.Key).Select(pair => (byClass.Key, pair.Key, pair.Value))));
    }

    [Fact]
    public void Forecasting_one_monster_alone_gives_its_row_of_the_whole_forecast()
    {
        var rules = Rules([Card(901, Melee), Card(902, Stay)], ("OozeID", 2, [901, 902]), ("GhoulID", 3, [901]));
        BoardFigure[] figures = [Ooze(0, "g1"), Ooze(2, "g2", "GhoulID"), Hero(1, health: 9)];

        var whole = Forecast(rules, figures);

        foreach (var row in whole.Monsters)
        {
            var alone = ForecastOnly(rules, row.Figure, figures);
            AssertSameShare(row, Assert.Single(alone.Monsters));
            Assert.Equal(row.Expected["AxeID"], Of(alone, "AxeID").Expected, precision: 12);
            Assert.Equal(1, alone.Acting);
        }
    }

    [Fact]
    public void A_monster_forecast_alone_still_has_the_others_standing_in_its_way()
    {
        // In a corridor one hex wide the ghoul at 1 keeps the ooze from a hex to attack the hero at 2 from.
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]), ("GhoulID", 3, [901]));

        var alone = ForecastOnly(rules, 0, Ooze(0, "g1"), Ooze(1, "g2", "GhoulID"), Hero(2, health: 9));

        Assert.Empty(alone.Monsters);
        Assert.Equal(0.0, Of(alone, "AxeID").Expected, precision: 12);
    }

    [Theory]
    [InlineData("Immobilize")]
    [InlineData("Muddle")]
    [InlineData("Stun")]
    [InlineData("Disarm")]
    public void A_condition_on_one_monster_changes_only_its_row(string condition)
    {
        var rules = RulesWith([Card(901, Melee)], [("Plus0", 2), ("Double", 1), ("Null", 1)], ("OozeID", 2, [901]), ("GhoulID", 3, [901]));
        BoardFigure[] plain = [Ooze(0, "g1"), Ooze(3, "g2", "GhoulID"), Hero(1, health: 9)];
        BoardFigure[] conditioned = [plain[0] with { Conditions = [condition] }, plain[1], plain[2]];

        var before = Forecast(rules, plain);
        var after = Forecast(rules, conditioned);
        var alone = ForecastOnly(rules, 0, conditioned);

        foreach (var row in before.Monsters.Where(row => row.Figure != 0))
            AssertSameShare(row, after.Monsters.Single(other => other.Figure == row.Figure));
        var changed = after.Monsters.Where(row => row.Figure == 0).ToList();
        Assert.Equal(changed.Count, alone.Monsters.Length);
        foreach (var (row, only) in changed.Zip(alone.Monsters))
            AssertSameShare(row, only);
    }

    [Fact]
    public void Health_changes_nothing_the_advisor_reads_from_the_forecast()
    {
        var rules = RulesWith([Card(901, Melee), Card(902, Stay + Melee)], [("Plus0", 2), ("Double", 1), ("Null", 1)], ("OozeID", 2, [901, 902]), ("GhoulID", 3, [901]));
        BoardFigure[] healthy = [Ooze(0, "g1"), Ooze(3, "g2", "GhoulID"), Hero(1, health: 9), Hero(5, health: 7, "BowID")];
        BoardFigure[] hurt = [.. healthy.Select(figure => figure with { Health = 1 })];

        var before = Forecast(rules, healthy);
        var after = Forecast(rules, hurt);

        Assert.Equal(before.Targets.Select(target => (target.ClassId, target.Expected)), after.Targets.Select(target => (target.ClassId, target.Expected)));
        Assert.Equal(before.Monsters.Length, after.Monsters.Length);
        foreach (var (row, same) in before.Monsters.Zip(after.Monsters))
            AssertSameShare(row, same);
    }

    [Fact]
    public void The_advisors_reply_is_worked_out_once_for_boards_that_differ_only_in_health()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);
        MonsterReply Of(params BoardFigure[] figures) => reply(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]));

        var first = Of(Ooze(0), Hero(1, health: 9));

        Assert.Same(first, Of(Ooze(0) with { Health = 2 }, Hero(1, health: 3)));
        Assert.NotSame(first, Of(Ooze(0), Hero(3, health: 9)));
        Assert.NotSame(first, Of(Ooze(0) with { Conditions = ["Muddle"] }, Hero(1, health: 9)));
        Assert.NotSame(first, Of(Ooze(0) with { Level = 2 }, Hero(1, health: 9)));
        Assert.NotSame(first, Of(Ooze(0), Hero(1, health: 9) with { LongResting = true }));
        Assert.NotSame(first, Of(Ooze(0), Hero(1, health: 9) with { CardsPlayed = [1, 2] }));
        var poisoned = Of(Ooze(0), Hero(1, health: 9) with { Conditions = ["Poison"] });
        Assert.True(poisoned.ToParty["AxeID"] > first.ToParty["AxeID"], "a poisoned hero takes more, so it must be forecast on its own");
    }

    [Fact]
    public void A_condition_on_the_party_other_than_Poison_changes_nothing_the_advisor_reads_from_the_forecast()
    {
        var rules = RulesWith([Card(901, Melee), Card(902, Stay + Melee)], [("Plus0", 2), ("Double", 1), ("Null", 1)], ("OozeID", 2, [901, 902]));
        BoardFigure[] plain = [Ooze(0, "g1"), Hero(1, health: 9), Hero(3, health: 7, "BowID")];
        BoardFigure[] conditioned = [plain[0], .. plain.Skip(1).Select(hero => hero with { Conditions = [.. NotReadOnTheParty] })];

        var before = Forecast(rules, plain);
        var after = Forecast(rules, conditioned);

        Assert.Equal(before.Targets.Select(target => (target.ClassId, target.Expected)), after.Targets.Select(target => (target.ClassId, target.Expected)));
        Assert.Equal(before.Monsters.Length, after.Monsters.Length);
        foreach (var (row, same) in before.Monsters.Zip(after.Monsters))
            AssertSameShare(row, same);
    }

    [Fact]
    public void The_advisors_reply_is_worked_out_once_for_boards_that_differ_only_in_a_party_condition_it_does_not_read()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));
        var reply = TurnAdvisor.MonstersReply(rules, Map(), [], 1);
        MonsterReply Of(params BoardFigure[] figures) => reply(new LiveBoard(1, "ActionSelection", [.. figures]));

        var first = Of(Ooze(0), Hero(1, health: 9));

        Assert.Same(first, Of(Ooze(0), Hero(1, health: 9) with { Conditions = ["Strengthen"] }));
        Assert.Same(first, Of(Ooze(0), Hero(1, health: 9) with { Conditions = [.. NotReadOnTheParty] }));
        // An allied monster is attacked like the party, but its own conditions still count.
        var ally = Ooze(3, "a1") with { Faction = "ally" };
        Assert.NotSame(Of(Ooze(0), ally), Of(Ooze(0), ally with { Conditions = ["Strengthen"] }));
    }

    private static readonly string[] NotReadOnTheParty = ["Strengthen", "Muddle", "Stun", "Disarm", "Immobilize", "Wound", "Invisible"];

    [Fact]
    public void A_forecast_on_a_board_prepared_for_another_layout_is_the_forecast_without_it()
    {
        var rules = Rules([Card(901, Melee), Card(902, Stay + Melee)], ("OozeID", 2, [901, 902]));
        var map = Map();
        var decks = MonsterDeckTracker.From(rules, [], 1);
        var prepared = SituationBuilder.Prepare(map, new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(0), Hero(1, 9)]));

        // The hero moves along the corridor between forecasts on the one prepared board: out of reach, in reach, beside the ooze, out of reach again.
        var expected = new List<double>();
        foreach (var heroAt in new[] { 7, 3, 1, 7 })
        {
            var board = new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(0), Hero(heroAt, 9)]);

            var alone = ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Gloomhaven);
            var shared = ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Gloomhaven, prepared);

            Assert.Equal(Of(alone, "AxeID").Expected, Of(shared, "AxeID").Expected, precision: 9);
            Assert.Equal(alone.ModelledShare, shared.ModelledShare, precision: 9);
            expected.Add(Of(shared, "AxeID").Expected);
        }

        Assert.Equal(expected[0], expected[3], precision: 9);
        Assert.True(expected[1] > expected[0], "a hero in reach should be hit more than one out of it"); // else this proves nothing about a stale answer
    }

    [Fact]
    public void A_prepared_board_says_whether_a_live_line_fits_it()
    {
        var prepared = SituationBuilder.Prepare(Map(), new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(0), Hero(1, 9)]));

        Assert.True(prepared.Fits(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(2), Hero(5, 9)])));
        Assert.False(prepared.Fits(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Ooze(2), Hero(12, 9)]))); // off the end of the grid
    }

    private const string BenchmarkVariable = "GHCOACH_BENCHMARKS";

    private static readonly int[] BusyDeck = [901, 902, 903, 904, 905];

    /// <summary>
    /// How long a forecast of a busy board takes, which is what limits the advisor (docs/phase-3-plan.md §3c, §3d): reported, not asserted.
    /// Skipped unless <c>GHCOACH_BENCHMARKS</c> is set, since a timing test would be flaky on a busy machine.
    /// </summary>
    [Fact]
    public void A_busy_boards_forecast_time_is_reported()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(BenchmarkVariable)), $"Set {BenchmarkVariable} to time a forecast.");
        const int Repeats = 12;
        var (rules, map, boards) = BusyBoard();
        var board = boards[0];
        var decks = MonsterDeckTracker.From(rules, [], 1);

        ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Gloomhaven); // the first run pays for the JIT
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ThreatForecast forecast = null!;
        for (var run = 0; run < Repeats; run++)
            forecast = ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Gloomhaven);
        clock.Stop();

        output.WriteLine($"forecast of {board.Figures.Length} figures: {clock.Elapsed.TotalMilliseconds / Repeats:0.0} ms each over {Repeats} runs; expected damage {forecast.Targets.Sum(t => t.Expected):0.000}");
        output.WriteLine(StageSplit(rules, map, board));
        output.WriteLine(AdvisorShape(rules, map, boards, decks));
    }

    /// <summary>
    /// Ten monsters in two columns a few hexes either side of three heroes, so every one has somewhere to go and someone to attack, on a
    /// 26 x 18 board with scattered walls (unrevealed hexes) that block sight, so ranged attacks have lines to work out. Five cards each:
    /// melee, ranged, and one ranged area attack. Six boards of it, the heroes in six places, as one advisor query asks about.
    /// </summary>
    private static (RulesDatabase Rules, BoardMap Map, LiveBoard[] Boards) BusyBoard()
    {
        const string MoveAndMelee = "        Move1:\n            Move: 0\n        Attack1:\n            Attack: 0\n";
        const string Ranged = "        Attack1:\n            Attack: 0\n            Range: 3\n";
        const string RangedArea = "        Attack1:\n            Attack: 0\n            Range: 3\n            AreaEffect: 0,0,R|2,0,R|1,1,R\n";
        var rules = Rules(
            [Card(901, Stay + Melee), Card(902, MoveAndMelee), Card(903, Melee), Card(904, Ranged), Card(905, RangedArea)],
            ("OozeID", 2, BusyDeck),
            ("GhoulID", 3, BusyDeck));
        BoardFigure[] monsters =
        [
            .. Enumerable.Range(0, 5).Select(i => Advisor.BoardSketch.Monster("OozeID", 8, 5 + i, "enemy") with { Health = 6, MaxHealth = 6 }),
            .. Enumerable.Range(0, 5).Select(i => Advisor.BoardSketch.Monster("GhoulID", 17, 5 + i, "enemy") with { Health = 6, MaxHealth = 6 }),
        ];
        BoardFigure[] HeroesAt(int shift) =>
        [
            Advisor.BoardSketch.Player("AxeID", 12 + shift % 3, 8 + shift / 3) with { Health = 9, MaxHealth = 9 },
            Advisor.BoardSketch.Player("BowID", 14 + shift % 3, 9 + shift / 3) with { Health = 9, MaxHealth = 9 },
            Advisor.BoardSketch.Player("SunID", 12 + shift % 3, 6 + shift / 3) with { Health = 9, MaxHealth = 9 },
        ];
        var layouts = Enumerable.Range(0, 6).Select(shift => (BoardFigure[])[.. monsters, .. HeroesAt(shift)]).ToArray();
        var occupied = layouts.SelectMany(figures => figures).Select(f => (f.X, f.Y)).ToHashSet();
        var map = Advisor.BoardSketch.Map(
            [.. Enumerable.Range(0, 18).Select(y => new string([.. Enumerable.Range(0, 26).Select(x => (x * 5 + y * 3) % 13 == 0 && !occupied.Contains((x, y)) ? '#' : '.')]))]);
        return (rules, map, [.. layouts.Select(figures => new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]))]);
    }

    /// <summary>The boards forecast one after another, as the advisor asks about the ways a turn may end: each alone, then all on one prepared board.</summary>
    private static string AdvisorShape(RulesDatabase rules, BoardMap map, LiveBoard[] boards, MonsterDeckTracker decks)
    {
        const int Repeats = 3;
        double TimeIt(Func<int> forecasts)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (var run = 0; run < Repeats; run++)
                forecasts();
            return clock.Elapsed.TotalMilliseconds / (Repeats * boards.Length);
        }

        var alone = TimeIt(() => boards.Select(board => ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Observed)).ToList().Count);
        var shared = TimeIt(() =>
        {
            var prepared = SituationBuilder.Prepare(map, boards[0]);
            return boards.Select(board => ThreatForecaster.Forecast(rules, map, board, decks, MonsterRules.Observed, prepared)).ToList().Count;
        });
        return $"  {boards.Length} boards of the map, one after another: {alone:0.0} ms each alone, {shared:0.0} ms each on one prepared board";
    }

    /// <summary>
    /// Where a forecast's time goes, as the forecaster does it: each (monster, card) case is acted out, built into a situation on one prepared
    /// board, then solved. What is left of the forecast's time is the damage odds and sums.
    /// </summary>
    private static string StageSplit(RulesDatabase rules, BoardMap map, LiveBoard board)
    {
        const int Repeats = 5;
        var cases = board.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(pair => pair.Figure.Role == FigureRole.Monster)
            .SelectMany(pair => BusyDeck.Select(card => (pair.Index, Card: card)))
            .ToList();

        TimeSpan acting = default, building = default, solving = default;
        for (var run = 0; run < Repeats; run++)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var actions = cases
                .Select(c => (c.Index, MonsterActionBuilder.Build(rules, board.Figures[c.Index], c.Card).Action))
                .Where(c => c.Action is not null)
                .ToList();
            acting += clock.Elapsed;

            // One case at a time, as the forecaster does, so no situation is kept while the next is solved.
            clock.Restart();
            var prepared = SituationBuilder.Prepare(map, board);
            building += clock.Elapsed;
            foreach (var (index, action) in actions)
            {
                clock.Restart();
                var built = SituationBuilder.Build(prepared, board, index, action!, MonsterRules.Gloomhaven, other => FigureInitiative.Of(rules, board.Figures, other));
                building += clock.Elapsed;

                clock.Restart();
                MonsterSolver.Solve(built.Situation);
                solving += clock.Elapsed;
            }
        }

        return $"  {cases.Count} cases per forecast: act {acting.TotalMilliseconds / Repeats:0.0} ms, build {building.TotalMilliseconds / Repeats:0.0} ms, solve {solving.TotalMilliseconds / Repeats:0.0} ms";
    }

    // ---- what each card would do, which splits the round by who acts first (docs/phase-3-plan.md §3i, item 8) ----

    private const string Walk = "        Move1:\n            Move: 0\n";

    [Fact]
    public void Each_monsters_card_parts_average_to_what_it_is_expected_to_do()
    {
        var rules = Rules([Card(901, Melee, initiative: 20), Card(902, Walk, initiative: 70)], ("OozeID", 2, [901, 902]));

        var forecast = Forecast(rules, Ooze(0), Hero(1, health: 9));

        var monster = Assert.Single(forecast.ByCard);
        Assert.Equal(0, monster.Figure);
        Assert.Equal("OozeID", monster.Deck);
        Assert.Equal([(901, 20), (902, 70)], monster.Parts.Select(part => (part.Card, part.Initiative)).Order());
        Assert.Equal(forecast.Monsters.Single().Expected["AxeID"], monster.Parts.Average(part => part.Expected.GetValueOrDefault("AxeID")), precision: 9);
        var melee = monster.Parts.Single(part => part.Card == 901);
        Assert.Equal(2.0, melee.Expected["AxeID"], precision: 9);
        Assert.Equal(1.0, melee.Attacks["AxeID"][1], precision: 9);
    }

    [Fact]
    public void A_monster_that_reaches_no_one_still_has_its_cards()
    {
        var rules = Rules([Card(901, Walk + Melee)], ("OozeID", 2, [901]));

        var monster = Assert.Single(Forecast(rules, Ooze(0), Hero(7, health: 5)).ByCard);

        Assert.Empty(Assert.Single(monster.Parts).Expected);
    }

    private static ThreatForecast WithEnds(RulesDatabase rules, params BoardFigure[] figures) =>
        ThreatForecaster.Forecast(rules, Map(), new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]), MonsterDeckTracker.From(rules, [], 1), MonsterRules.Gloomhaven, ends: true);

    [Theory]
    [InlineData(Walk, 3)] // a card with no attack still moves toward whom it would attack
    [InlineData(Walk + Melee, 3)]
    [InlineData(Melee, 0)] // no move on the card: it stays
    public void Asked_for_the_ends_each_card_says_where_the_monster_ends(string abilities, int expected)
    {
        var rules = Rules([Card(901, abilities)], ("OozeID", 2, [901]));

        var part = Assert.Single(Assert.Single(WithEnds(rules, Ooze(0), Hero(7, health: 9)).ByCard).Parts);

        Assert.Equal([(expected, 0, 1.0)], part.Ends.Select(end => (end.X, end.Y, end.Share)));
    }

    [Theory]
    [InlineData("Stun")]
    [InlineData("Immobilize")]
    public void A_monster_that_cannot_move_ends_where_it_stands(string condition)
    {
        var rules = Rules([Card(901, Walk + Melee)], ("OozeID", 2, [901]));

        var part = Assert.Single(Assert.Single(WithEnds(rules, Ooze(0) with { Conditions = [condition] }, Hero(7, health: 9)).ByCard).Parts);

        Assert.Equal([(0, 0, 1.0)], part.Ends.Select(end => (end.X, end.Y, end.Share)));
    }

    [Fact]
    public void A_card_the_solver_does_not_model_leaves_the_monster_where_it_stands()
    {
        var rules = Rules([Card(902, SummonOnly)], ("OozeID", 2, [902]));

        var part = Assert.Single(Assert.Single(WithEnds(rules, Ooze(2), Hero(7, health: 9)).ByCard).Parts);

        Assert.Equal([(2, 0, 1.0)], part.Ends.Select(end => (end.X, end.Y, end.Share)));
    }

    [Fact]
    public void Without_asking_for_the_ends_none_are_worked_out()
    {
        var rules = Rules([Card(901, Walk)], ("OozeID", 2, [901]));

        var part = Assert.Single(Assert.Single(Forecast(rules, Ooze(0), Hero(7, health: 9)).ByCard).Parts);

        Assert.Empty(part.Ends);
    }

    [Fact]
    public void With_no_monsters_to_act_everyone_is_safe()
    {
        var rules = Rules([Card(901, Melee)], ("OozeID", 2, [901]));

        var forecast = Forecast(rules, Hero(1, health: 5));

        Assert.Equal(0.0, Of(forecast, "AxeID").Expected, precision: 6);
        Assert.Equal(1.0, forecast.ModelledShare, precision: 6);
    }
}
