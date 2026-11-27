using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>The pieces of the agreement check (P2-M3): turning journal lines and rule cards into solver input, and comparing the answer with what happened.</summary>
public sealed class AgreementTests
{
    // ---- rules ----

    private const string OozeYaml = """
        Parser: Enemy
        ID: OozeID
        LocKey: $Ooze$
        MonsterType: Monster
        StandeeLimit: 6
        AbilityCards: [901]
        Level1:
            Health: 6
            Move: 3
            Attack: 2
            Range: 2
            Target: 1
        """;

    private static MonsterAbilityCard Card(int id, string abilities) =>
        MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: {id}\nInitiative: 50\nShuffle: False\nData:\n    Abilities:\n{abilities}").Root);

    private static RulesDatabase Rules(params MonsterAbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty.Add("OozeID", MonsterParser.Parse(YamlReader.Parse(OozeYaml).Root)),
            MonsterCards: cards.ToImmutableDictionary(card => card.Id),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private const string MoveThenAttack = """
                Move1:
                    Move: 0
                Attack1:
                    Attack: 0
                    Range: -1
                    Filter: Enemy
        """;

    private static BoardFigure Ooze(params string[] conditions) =>
        new(FigureRole.Monster, "OozeID", "enemy", 0, 0, 1, [.. conditions], false, [], "g1");

    // ---- monster actions ----

    [Fact]
    public void Card_deltas_are_added_to_the_monsters_stats()
    {
        var result = MonsterActionBuilder.Build(Rules(Card(901, MoveThenAttack)), Ooze(), 901);

        var action = Assert.IsType<MonsterAction>(result.Action);
        Assert.Equal((3, 1, 1), (action.Move, action.Range, action.Targets)); // move 3 + 0, range 2 - 1, one target
    }

    [Fact]
    public void The_games_own_move_for_the_turn_replaces_the_rules_arithmetic()
    {
        var action = MonsterActionBuilder.Build(Rules(Card(901, MoveThenAttack)), Ooze(), 901, moveOverride: 5).Action;

        Assert.Equal(5, action!.Move);
    }

    [Fact]
    public void Base_flags_replace_the_stat_instead_of_adding_to_it()
    {
        var card = Card(901, """
                    Attack1:
                        Attack: 0
                        Range: 4
                        RangeIsBase: True
                        Target: 3
                        TargetIsBase: True
            """);

        var action = MonsterActionBuilder.Build(Rules(card), Ooze(), 901).Action;

        Assert.Equal((0, 4, 3), (action!.Move, action.Range, action.Targets));
    }

    [Theory]
    [InlineData("Stun", 0, 0)]
    [InlineData("Immobilize", 0, 1)]
    [InlineData("Disarm", 3, 0)]
    public void Conditions_take_away_what_the_monster_could_do(string condition, int move, int targets)
    {
        var action = MonsterActionBuilder.Build(Rules(Card(901, MoveThenAttack)), Ooze(condition), 901).Action;

        Assert.Equal((move, targets), (action!.Move, action.Targets));
    }

    [Fact]
    public void Muddle_is_passed_on_and_a_jump_is_read_from_the_move()
    {
        var card = Card(901, """
                    Move1:
                        Move: 0
                        Jump: True
                    Attack1:
                        Attack: 0
            """);

        var action = MonsterActionBuilder.Build(Rules(card), Ooze("Muddle"), 901).Action;

        Assert.True(action!.Muddled);
        Assert.True(action.Jumping);
    }

    [Theory]
    [InlineData("                Summon1:\n                    Summon: Rat", "card has a Summon ability")]
    [InlineData("                Attack1:\n                    Attack: 0\n                Move1:\n                    Move: 0", "card attacks before it moves")]
    [InlineData("                Attack1:\n                    Attack: 0\n                Attack2:\n                    Attack: 0", "card has two Attack abilities")]
    public void Cards_that_do_more_than_move_then_attack_are_reported_not_guessed(string abilities, string reason)
    {
        var result = MonsterActionBuilder.Build(Rules(Card(901, abilities)), Ooze(), 901);

        Assert.Null(result.Action);
        Assert.Equal(reason, result.Unsupported);
    }

    [Fact]
    public void Harmless_extras_such_as_a_push_do_not_stop_the_card_being_read()
    {
        var card = Card(901, MoveThenAttack + "\n        Push1:\n            Push: 2\n");

        Assert.NotNull(MonsterActionBuilder.Build(Rules(card), Ooze(), 901).Action);
    }

    [Fact]
    public void An_unknown_card_or_monster_is_reported()
    {
        Assert.Contains("not in the rules export", MonsterActionBuilder.Build(Rules(), Ooze(), 999).Unsupported);
        Assert.Contains("not in the rules export", MonsterActionBuilder.Build(Rules(Card(901, MoveThenAttack)), Ooze() with { ClassId = "NobodyID" }, 901).Unsupported);
    }

    [Fact]
    public void A_melee_area_pattern_keeps_the_attackers_hex_and_a_ranged_one_needs_none()
    {
        var melee = Card(901, "                Attack1:\n                    Attack: 0\n                    Range: -2\n                    AreaEffect: \"0,0,G|2,0,R|1,1,R\"\n");
        var ranged = Card(902, "                Attack1:\n                    Attack: 0\n                    AreaEffect: \"0,0,R|2,0,R|1,1,R\"\n");

        var meleeAction = MonsterActionBuilder.Build(Rules(melee, ranged), Ooze(), 901).Action;
        var rangedResult = MonsterActionBuilder.Build(Rules(melee, ranged), Ooze(), 902);

        Assert.Equal(0, meleeAction!.Range);
        Assert.Equal(0, meleeAction.AoeSelfIndex);
        Assert.Equal(3, meleeAction.AoeOffsets!.Count);
        Assert.Equal((2, -1), (rangedResult.Action!.Range, rangedResult.Action.AoeSelfIndex)); // ranged (2 + 0): no attacker hex needed
    }

    [Fact]
    public void An_area_attack_hits_what_is_in_its_area_and_not_a_further_target()
    {
        // The Ancient Artillery's stats say Target 2, but its area attack hits whoever stands in the area, as the game's own turns show.
        var card = Card(901, "                Attack1:\n                    Attack: 0\n                    Target: 2\n                    AreaEffect: \"0,0,R|2,0,R|1,1,R\"\n");

        var action = MonsterActionBuilder.Build(Rules(card), Ooze(), 901).Action;

        Assert.Equal(1, action!.Targets);
    }

    [Fact]
    public void A_melee_area_pattern_without_the_attackers_hex_is_refused()
    {
        var card = Card(901, "                Attack1:\n                    Attack: 0\n                    Range: -2\n                    AreaEffect: \"0,0,R|2,0,R\"\n");

        Assert.Equal("melee area pattern without the attacker's hex", MonsterActionBuilder.Build(Rules(card), Ooze(), 901).Unsupported);
    }

    [Theory]
    [InlineData("0,0,R|1,0,R")]
    [InlineData("")]
    [InlineData("nonsense")]
    public void Area_text_that_is_not_a_valid_pattern_is_refused(string text)
    {
        Assert.False(AreaPattern.TryParse(text, out _, out _));
    }

    [Fact]
    public void An_area_pattern_keeps_the_hexes_pairwise_adjacent_after_it_is_placed_on_the_grid()
    {
        Assert.True(AreaPattern.TryParse("0,0,G|2,0,R|1,1,R", out var offsets, out var self));
        var grid = new HexGrid(21, 21, Enumerable.Range(0, 441).Select(_ => new bool[6]).ToArray(), Enumerable.Repeat(' ', 441).ToArray());

        var hexes = offsets.Select(offset => grid.ApplyOffset(220, offset)).ToArray();

        Assert.Equal(0, self);
        Assert.DoesNotContain(-1, hexes);
        Assert.True(grid.IsAdjacent(hexes[0], hexes[1]) && grid.IsAdjacent(hexes[0], hexes[2]) && grid.IsAdjacent(hexes[1], hexes[2]));
    }

    // ---- situations ----

    private static BoardMap Map(string json) =>
        BoardMap.From(JournalReader.Read([json]).Events.Single());

    private static LiveBoard Live(string json) =>
        LiveBoard.From(JournalReader.Read([json]).Events.Single());

    [Fact]
    public void A_board_is_drawn_with_the_games_rows_as_solver_columns()
    {
        var map = Map("""
            {"v":1,"kind":"map","round":1,"width":4,"height":2,"houseRules":"FrosthavenLOS",
             "hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,2,0,-1],[3,0,1,0,-1],[0,1,33,0,-1],[1,1,1,0,-1]],
             "props":[[1,0,"Trap"],[2,0,"Obstacle"]]}
            """);
        var live = Live("""
            {"v":1,"kind":"live","phase":"StartTurn","round":1,
             "players":[{"class":"AxeID","tile":[3,0],"conditions":[],"longResting":false,"round":[]}],
             "monsters":[{"faction":"enemy","class":"OozeID","level":1,"tile":[0,0],"conditions":[]},
                         {"faction":"enemy","class":"OozeID","level":1,"tile":[1,1],"conditions":[]}],
             "heroSummons":[]}
            """);

        // Figures are listed players first, then summons, then monsters: index 2 is the monster on tile (1, 1).
        var built = SituationBuilder.Build(map, live, actor: 2, new MonsterAction(1, 0, 1, false, false, false, false, new bool[49]), MonsterRules.Frosthaven, _ => 7);

        var situation = built.Situation;
        Assert.True(map.UsesFrosthavenSight);
        Assert.Equal((2, 4), (situation.Width, situation.Height)); // the game's 2 rows are the solver's 2 columns of 4
        Assert.Equal('M', situation.Figures[built.HexOf(0, 0)]);
        Assert.Equal('A', situation.Figures[built.HexOf(1, 1)]);
        Assert.Equal('C', situation.Figures[built.HexOf(3, 0)]);
        Assert.Equal(7, situation.Initiatives[built.HexOf(3, 0)]);
        Assert.Equal(built.HexOf(1, 1), built.ActorHex);
        Assert.Equal((1, 1), built.TileOf(built.ActorHex));
        Assert.Equal('T', situation.Contents[built.HexOf(1, 0)]);
        Assert.Equal('O', situation.Contents[built.HexOf(2, 0)]);
        Assert.Equal('D', situation.Contents[built.HexOf(0, 1)]);
        Assert.Equal('X', situation.Contents[built.HexOf(2, 1)]); // not revealed
        Assert.Contains("A", SituationPrinter.Print(built, live));
    }

    [Fact]
    public void Doors_block_until_open_and_rooms_without_a_door_between_them_are_walled_off()
    {
        var map = Map("""
            {"v":1,"kind":"map","round":1,"width":4,"height":1,"houseRules":"",
             "hexes":[[0,0,1,0,-1],[1,0,5,0,1],[2,0,13,1,-1],[3,0,1,2,-1]],
             "props":[]}
            """);
        var live = Live("""{"v":1,"kind":"live","phase":"StartTurn","round":1,"players":[],"monsters":[{"faction":"enemy","class":"OozeID","level":1,"tile":[0,0],"conditions":[]}]}""");

        var built = SituationBuilder.Build(map, live, 0, new MonsterAction(1, 0, 1, false, false, false, false, new bool[49]), MonsterRules.Gloomhaven, _ => 0);

        var contents = built.Situation.Contents;
        Assert.Equal('X', contents[built.HexOf(1, 0)]); // closed door (flag 4 without 8)
        Assert.Equal(' ', contents[built.HexOf(2, 0)]); // open door
        var rowOne = built.HexOf(2, 0);
        var rowTwo = built.HexOf(3, 0);
        Assert.Contains(true, built.Situation.Walls[rowOne]); // room 1 next to room 2 and no shared room: a wall
        Assert.Contains(true, built.Situation.Walls[rowTwo]);
    }

    // ---- turns and agreement ----

    private static string Line(string kind, string body) => $"{{\"v\":1,\"kind\":\"{kind}\",{body}}}";

    private static string Start(string guid, string classId = "OozeID", int round = 1) =>
        Line("event", $"\"data\":{{\"$type\":\"SEventAbilityMove\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"Enemy\",\"CardType\":\"MonsterAbility\",\"ActorClassID\":\"{classId}\",\"CardID\":901,\"Strength\":3,\"CurrentPhaseActorGuid\":\"{guid}\",\"Round\":{round}}}");

    private static string Hit(string guid, string target) =>
        Line("event", $"\"data\":{{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"{target}\",\"ActedOnByGUID\":\"{guid}\",\"AbilityType\":\"Attack\",\"Round\":1}}");

    private static string LiveLine(string phase, string monsters, string player = "[5,0]") =>
        Line("live", $"\"phase\":\"{phase}\",\"round\":1,\"players\":[{{\"class\":\"AxeID\",\"tile\":{player},\"conditions\":[],\"longResting\":false,\"round\":[]}}],\"monsters\":[{monsters}],\"heroSummons\":[]");

    private static string OozeAt(int x, string guid) =>
        $"{{\"faction\":\"enemy\",\"class\":\"OozeID\",\"level\":1,\"tile\":[{x},0],\"conditions\":[],\"guid\":\"{guid}\"}}";

    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    [Fact]
    public void A_cards_attack_adds_to_the_monsters_attack_stat()
    {
        var rules = Rules(Card(901, "        Attack1:\n            Attack: 1\n            Range: 0\n"));

        Assert.Equal(3, MonsterActionBuilder.AttackStrength(rules, Ooze(), 901)); // the Ooze's attack 2, plus 1
    }

    [Fact]
    public void A_cards_attack_that_is_a_base_value_replaces_the_stat()
    {
        var rules = Rules(Card(901, "        Attack1:\n            Attack: 5\n            StrengthIsBase: True\n"));

        Assert.Equal(5, MonsterActionBuilder.AttackStrength(rules, Ooze(), 901));
    }

    [Fact]
    public void A_card_without_an_attack_has_no_attack_value()
    {
        var rules = Rules(Card(901, "        Move1:\n            Move: 0\n"));

        Assert.Null(MonsterActionBuilder.AttackStrength(rules, Ooze(), 901));
    }

    [Fact]
    public void A_figures_current_health_is_read_from_the_live_line()
    {
        var line = Line("live", "\"phase\":\"StartTurn\",\"round\":1,\"players\":[{\"class\":\"AxeID\",\"health\":7,\"maxHealth\":10,\"tile\":[5,0],\"conditions\":[],\"longResting\":false,\"round\":[]}],\"monsters\":[{\"faction\":\"enemy\",\"class\":\"OozeID\",\"health\":4,\"tile\":[0,0],\"conditions\":[]}],\"heroSummons\":[{\"class\":\"BearID\",\"health\":9,\"tile\":[6,0],\"conditions\":[]}]");

        var board = LiveBoard.From(Journal(line).Single());

        Assert.Equal([7, 9, 4], board.Figures.Select(f => f.Health));
    }

    [Fact]
    public void A_turn_runs_from_the_first_ability_to_the_end_of_turn_and_remembers_whom_it_hit()
    {
        var events = Journal(
            Corridor,
            LiveLine("StartTurn", OozeAt(0, "g1")),
            Start("g1"),
            Hit("g1", "AxeID"),
            Hit("other", "ZzID"),
            LiveLine("EndTurn", OozeAt(3, "g1")));

        var turn = Assert.Single(MonsterTurnExtractor.Extract(events));

        Assert.Equal(("g1", "OozeID", 901, 3), (turn.Guid, turn.ClassId, turn.CardId, turn.MoveStrength));
        Assert.Equal(["AxeID"], turn.TargetsHit);
        Assert.Equal(0, turn.Before.Figures.Single(f => f.Role == FigureRole.Monster).X);
        Assert.Equal(3, turn.After!.Figures.Single(f => f.Role == FigureRole.Monster).X);
        Assert.NotNull(turn.Map);
    }

    private static string LiveWithCards(string phase, string monsters, string cards, int round = 1) =>
        Line("live", $"\"phase\":\"{phase}\",\"round\":{round},\"players\":[{{\"class\":\"AxeID\",\"tile\":[5,0],\"conditions\":[],\"longResting\":false,\"round\":{cards}}}],\"monsters\":[{monsters}],\"heroSummons\":[]");

    [Fact]
    public void A_player_who_has_already_acted_keeps_the_cards_they_chose_for_the_round()
    {
        // The live line lists only the cards still to be played, so once the hero has acted it is empty: the initiative must come from the selection.
        var events = Journal(
            Corridor,
            LiveWithCards("MonsterClassesSelectAbilityCards", OozeAt(0, "g1"), "[10,11]"),
            LiveWithCards("StartTurn", OozeAt(0, "g1"), "[]"),
            Start("g1"),
            LiveWithCards("EndTurn", OozeAt(3, "g1"), "[]"));

        var turn = Assert.Single(MonsterTurnExtractor.Extract(events));

        Assert.Equal([10, 11], turn.Before.Figures.Single(f => f.Role == FigureRole.Player).CardsPlayed);
    }

    [Fact]
    public void Cards_chosen_in_an_earlier_round_are_not_carried_into_the_next()
    {
        var events = Journal(
            Corridor,
            LiveWithCards("MonsterClassesSelectAbilityCards", OozeAt(0, "g1"), "[10,11]"),
            LiveWithCards("StartTurn", OozeAt(0, "g1"), "[]", round: 2),
            Start("g1", round: 2),
            LiveWithCards("EndTurn", OozeAt(3, "g1"), "[]", round: 2));

        var turn = Assert.Single(MonsterTurnExtractor.Extract(events));

        Assert.Empty(turn.Before.Figures.Single(f => f.Role == FigureRole.Player).CardsPlayed);
    }

    [Fact]
    public void Two_monsters_acting_one_after_the_other_make_two_turns()
    {
        var events = Journal(
            Corridor,
            LiveLine("StartTurn", OozeAt(0, "g1") + "," + OozeAt(1, "g2")),
            Start("g1"),
            LiveLine("EndTurn", OozeAt(2, "g1") + "," + OozeAt(1, "g2")),
            LiveLine("StartTurn", OozeAt(2, "g1") + "," + OozeAt(1, "g2")),
            Start("g2"),
            LiveLine("EndTurn", OozeAt(2, "g1") + "," + OozeAt(3, "g2")));

        var turns = MonsterTurnExtractor.Extract(events);

        Assert.Equal(["g1", "g2"], turns.Select(t => t.Guid));
    }

    [Fact]
    public void Plays_that_contain_what_the_monster_did_agree()
    {
        // Range 2 - 1 = 1, so the monster has to be next to the hero (x = 4), which is 4 away: with 3 moves it ends on x = 3 and hits nobody.
        var events = Journal(
            Corridor,
            LiveLine("StartTurn", OozeAt(0, "g1")),
            Start("g1"),
            LiveLine("EndTurn", OozeAt(3, "g1")));
        var rules = Rules(Card(901, MoveThenAttack));

        var report = AgreementHarness.Run(MonsterTurnExtractor.Extract(events), rules, MonsterRules.Gloomhaven);

        var result = Assert.Single(report.Turns);
        Assert.Equal(TurnOutcome.Agree, result.Outcome);
        Assert.Equal(1.0, report.Agreement);
    }

    [Fact]
    public void A_monster_that_ended_somewhere_no_play_allows_is_a_move_disagreement_with_the_board_attached()
    {
        var events = Journal(
            Corridor,
            LiveLine("StartTurn", OozeAt(0, "g1")),
            Start("g1"),
            LiveLine("EndTurn", OozeAt(1, "g1")));
        var rules = Rules(Card(901, MoveThenAttack));

        var result = Assert.Single(AgreementHarness.Run(MonsterTurnExtractor.Extract(events), rules, MonsterRules.Gloomhaven).Turns);

        Assert.Equal(TurnOutcome.MoveDiffers, result.Outcome);
        Assert.Contains("solver:", result.Detail);
        Assert.False(string.IsNullOrEmpty(result.Board));
    }

    [Fact]
    public void Turns_the_harness_cannot_model_are_skipped_with_the_reason_and_left_out_of_the_share()
    {
        var events = Journal(
            Corridor,
            LiveLine("StartTurn", OozeAt(0, "g1")),
            Start("g1"),
            LiveLine("EndTurn", OozeAt(4, "g1")));
        var rules = Rules(Card(901, "                Summon1:\n                    Summon: Rat\n"));

        var report = AgreementHarness.Run(MonsterTurnExtractor.Extract(events), rules, MonsterRules.Gloomhaven);

        Assert.Equal(TurnOutcome.Skipped, Assert.Single(report.Turns).Outcome);
        Assert.Equal(0, report.Compared);
        Assert.Equal(0, report.Agreement);
    }

    [Fact]
    public void A_turn_with_no_map_line_before_it_is_skipped()
    {
        var events = Journal(LiveLine("StartTurn", OozeAt(0, "g1")), Start("g1"), LiveLine("EndTurn", OozeAt(4, "g1")));

        var result = Assert.Single(AgreementHarness.Run(MonsterTurnExtractor.Extract(events), Rules(Card(901, MoveThenAttack)), MonsterRules.Gloomhaven).Turns);

        Assert.Equal("no map line before the turn", result.Detail);
    }

    [Fact]
    public void Identical_monsters_standing_still_are_told_apart_by_their_guid_when_the_journal_has_one()
    {
        // Two oozes: only g2 acts; it stands next to the hero and attacks without moving. Without ids the actor would be a guess.
        var both = OozeAt(0, "g1") + "," + OozeAt(5, "g2");
        var unnamed = both.Replace(",\"guid\":\"g1\"", "").Replace(",\"guid\":\"g2\"", "");
        var withIds = Journal(
            Corridor,
            LiveLine("StartTurn", both, player: "[6,0]"),
            Start("g2"),
            Hit("g2", "AxeID"),
            LiveLine("EndTurn", both, player: "[6,0]"));
        var withoutIds = Journal(
            Corridor,
            LiveLine("StartTurn", unnamed, player: "[6,0]"),
            Start("g2"),
            Hit("g2", "AxeID"),
            LiveLine("EndTurn", unnamed, player: "[6,0]"));
        var rules = Rules(Card(901, MoveThenAttack));

        var named = Assert.Single(AgreementHarness.Run(MonsterTurnExtractor.Extract(withIds), rules, MonsterRules.Gloomhaven).Turns);
        var guessed = Assert.Single(AgreementHarness.Run(MonsterTurnExtractor.Extract(withoutIds), rules, MonsterRules.Gloomhaven).Turns);

        Assert.Equal((TurnOutcome.Agree, false), (named.Outcome, named.Ambiguous));
        Assert.Equal((TurnOutcome.Agree, true), (guessed.Outcome, guessed.Ambiguous));
    }

    [Fact]
    public void The_report_counts_certain_agreement_separately_from_guesses()
    {
        var report = new AgreementReport(
            MonsterRules.Gloomhaven,
            [
                new TurnResult(1, "A", 1, TurnOutcome.Agree, "", false),
                new TurnResult(1, "A", 1, TurnOutcome.Agree, "", true),
                new TurnResult(1, "A", 1, TurnOutcome.MoveDiffers, "x", false),
                new TurnResult(1, "A", 1, TurnOutcome.Skipped, "y", false),
            ]);

        Assert.Equal((3, 2, 1), (report.Compared, report.Agreed, report.AgreedAmbiguously));
        Assert.Equal(2.0 / 3, report.Agreement, 6);
        Assert.Equal(1.0 / 3, report.StrictAgreement, 6);
    }
}
