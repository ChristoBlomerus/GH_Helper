using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using GhCoach.Engine.Metrics;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.Tests.Protocol;

/// <summary>
/// Pins the exact wire format in <c>tests/fixtures/protocol/*.json</c>, one message per file. The overlay's tests parse the same files with
/// its zod schemas, so a change on either side fails a test. After an intended change run once with <c>GHCOACH_UPDATE_GOLDEN=1</c> to
/// rewrite them, and review the diff (docs/phase-1-plan.md §3.2).
/// </summary>
public sealed class ProtocolGoldenTests
{
    private const string UpdateVariable = "GHCOACH_UPDATE_GOLDEN";

    private static readonly OddsRow SampleOdds = new(3, new OddsPoint(3.125, 0.0625), new OddsPoint(3.9, 0.0059), new OddsPoint(2.4, 0.1211));

    private static string Fixture(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GhCoach.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "tests", "fixtures", "protocol", name);
    }

    private static void Matches(string name, string actualLine)
    {
        var path = Fixture(name);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, actualLine + "\n", new UTF8Encoding(false));
        }
        Assert.True(File.Exists(path), $"Missing fixture {name}. Run once with {UpdateVariable}=1.");
        Assert.Equal(File.ReadAllText(path).ReplaceLineEndings("\n"), actualLine + "\n");
        using var parsed = JsonDocument.Parse(actualLine);
        Assert.Equal(1, parsed.RootElement.GetProperty("v").GetInt32());
    }

    private static string Line<T>(T message, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo) => JsonSerializer.Serialize(message, typeInfo);

    [Fact]
    public void Hello() => Matches("hello.json", Line(new HelloMessage(1, "hello", "0.1.0", "live"), ProtocolJson.Default.HelloMessage));

    [Fact]
    public void Pong() => Matches("pong.json", Line(new PongMessage(1, "pong", 42), ProtocolJson.Default.PongMessage));

    [Fact]
    public void Catalogue_with_a_persistent_bonus_a_round_bonus_and_a_plain_card()
    {
        CatalogueSegment Text(string value) => new("text", value);
        CatalogueSegment Icon(string value) => new("icon", value);
        CatalogueSegment Amount(string value) => new("amount", value);
        CatalogueHalf Half(string pile, bool persistent, bool round, int xp, int tracker, params CatalogueSegment[][] rows) =>
            new(pile, persistent, round, xp, tracker, [.. rows.Select(row => ImmutableArray.CreateRange(row))]);

        var message = new CatalogueMessage(
            1,
            "catalogue",
            [
                new CatalogueClass(
                    "BeastTyrantID",
                    "Beast Tyrant",
                    [
                        new CatalogueCard(
                            1,
                            "Charge",
                            "1",
                            41,
                            Half("discard", false, false, 0, 0, [Text("Attack"), Icon("Attack"), Amount("2")], [Text("Range"), Icon("Range"), Amount("?")]),
                            Half("lost", false, false, 2, 0, [Text("Move"), Icon("Move"), Amount("3")])),
                        new CatalogueCard(
                            499,
                            "Blood Hunger",
                            "6",
                            42,
                            Half("lost", true, false, 0, 5, [Text("After your bear's next five attacks, it performs a \"Heal"), Icon("Heal"), Text("2, Self\" action.")]),
                            Half("discard", false, true, 1, 0, [Text("Command")], [Text("Shield"), Icon("Shield"), Amount("1")])),
                    ]),
                new CatalogueClass(
                    "BerserkerID",
                    "Berserker",
                    [
                        new CatalogueCard(
                            41,
                            "Reckless Offensive",
                            "1",
                            52,
                            Half("discard", false, false, 0, 0, [Text("Move"), Icon("Move"), Amount("2")], [Text("Attack"), Icon("Attack"), Amount("4")]),
                            Half("discard", false, false, 0, 0, [Text("Move"), Icon("Move"), Amount("3")])),
                        new CatalogueCard(
                            42,
                            "Blood Pact",
                            "1",
                            30,
                            Half("discard", false, false, 0, 0, [Text("Attack"), Icon("Attack"), Amount("2")]),
                            Half("lost", false, false, 1, 0, [Text("Heal"), Icon("Heal"), Amount("3")])),
                    ]),
            ]);

        Matches("catalogue.json", Line(message, ProtocolJson.Default.CatalogueMessage));
    }

    [Fact]
    public void Status_with_a_journal_and_the_rules_loaded() =>
        Matches(
            "status.json",
            Line(
                new StatusMessage(1, "status", new JournalStatus("journal-20261119-100000-1.ndjson", 1935, 0, 180), new RulesStatus("loaded", 3), null),
                ProtocolJson.Default.StatusMessage));

    [Fact]
    public void Status_before_any_journal_with_an_error() =>
        Matches(
            "status-error.json",
            Line(
                new StatusMessage(1, "status", null, new RulesStatus("loading", 0), new StatusError("journal-folder-missing", "The journal folder doesn't exist yet.")),
                ProtocolJson.Default.StatusMessage));

    [Fact]
    public void State_with_every_tile_filled_in()
    {
        var tiles = new TileSet(
            new BoardTile(true, [new FactionGroup("ally", 1, 4), new FactionGroup("enemy", 3, 17)], ["Fire"], ["Ice", "Air"]),
            new DamageTile(
                [
                    new DamageRow("BerserkerID", "Berserker", false, 18, 8, 0.3077, 2, 2, 1.0, 1.0, 1.5, 4, 0),
                    new DamageRow("BeastTyrantBearID", "Bear", true, 1, 2, 0.6667, 1, 0, 0.0, null, null, 0, 0, "BerserkerID", "summon"),
                    new DamageRow("BerserkerID", "Berserker total", false, 19, 10, 0.3448, 3, 2, 0.6667, 1.0, 1.5, 4, 0, null, "total"),
                    new DamageRow("SawbonesID", "Sawbones", false, 0, 0, null, 0, 0, null, null, -2.0, 2, 5),
                ],
                3,
                [29, 0, 12])
            {
                Conditions =
                [
                    new ConditionDamageRow("PlagueheraldID", "Plagueherald", false, "Poison", 9, 21, 23, 1.1, 1),
                    new ConditionDamageRow("PlagueheraldID", "Plagueherald", false, "Wound", 4, 7, 6, 0.86, 0),
                ],
                Taken = [new ConditionDamageRow("HoundEliteID", "Hound Elite", false, "Poison", 3, 4, 2, 0.5, 2)],
            },
            new SupportTile([new SupportRow("BerserkerID", "Berserker", false, 4, 25, 1, 2, 0.75, 0.6667, 8, 0, 0, 0, null, "character", 2, 0), new SupportRow("BeastTyrantBearID", "Bear", true, 0, 0, 0, 0, 0.0, 0.0, 0, 0, 0, 0, "BerserkerID", "summon"), new SupportRow("BerserkerID", "Berserker total", false, 4, 25, 1, 2, 0.75, 0.6667, 8, 0, 0, 0, null, "total", 2, 0), new SupportRow("SawbonesID", "Sawbones", false, 0, 5, 0, 0, null, null, 0, 3, 6, 1, null, "character", 0, 2)]),
            new PaceTile([new PaceRow("BerserkerID", "Berserker", 3, 6, 1, 17, 4, false, 2, 3, 1.0, 3, 1, 9, 4, new PaceRecovery("Reviving Ether", 21)), new PaceRow("SawbonesID", "Sawbones", 3, 7, 0, 21, 4, true, 0, 1, null, 0, 0, 0, 0)]),
            new DeckTile(
                "ok",
                "SelectAbilityCardsOrLongRest",
                [
                    new DeckRow("BerserkerID", "Berserker", false, 14, 2, 1, 1, 0, true, 0, false, [SampleOdds]),
                    new DeckRow("SawbonesID", "Sawbones", true, 12, 0, 0, 0, 0, false, 0, false, [], Yours: false),
                ]),
            new ThreatTile(
                "ok",
                5,
                4,
                0.875,
                [
                    new ThreatRow("BerserkerID", "Berserker", false, 9, 6.25, 0.9375, 0.1875, [new ThreatSourceRow("InoxGuardID", "Inox Guard", 4.5), new ThreatSourceRow("HoundID", "Hound", 1.75)]),
                    new ThreatRow("BeastTyrantBearID", "Bear", true, 5, 0.0, 0.0, 0.0, []),
                ]),
            new WinTile(
                "ok",
                5,
                0.6125,
                null,
                true,
                3,
                [0.4, 0.55, 0.6125],
                [
                    new ObjectiveRow("KillAllEnemies", "win", false, false, 0.375, null, true),
                    new ObjectiveRow("ReachRound", "lose", false, false, 0.4, "round 5 of 12", true),
                    new ObjectiveRow("LootX", "win", false, true, 0.3333, "2 of 6", false),
                ],
                new WinDrivers(38.0, null, 11.25, 4.0, 5.5, "cards", "SawbonesID", "Sawbones"))
            {
                Why = new WinWhyRow(
                    "Needs 38 enemy health; the party deals 11.3 a round for about 5.5 rounds: 62 expected, 24 to spare",
                    "Cards run out first for the Sawbones (3.5 rounds); the race ends with the Berserker's cards (5.5 rounds)",
                    "+21% since round 4: the enemy health to remove fell from 56 to 38"),
                Levers =
                [
                    new WinLeverRow("Kill the Bandit Guard (9 health)", 0.09),
                    new WinLeverRow("One more round of cards for the Sawbones: a rest in time, or a card fewer lost", 0.05),
                    new WinLeverRow("One more damage a round from the Berserker", 0.02),
                ],
            },
            new CardsTile(
                "ok",
                [
                    new CharacterCards(
                        "BerserkerID",
                        "Berserker",
                        false,
                        true,
                        1,
                        [
                            new CardRow(12, "Reckless Offensive", 22, true, new HalfRow(4.875, 0, 0, 0, 0, 0, "discard", []), new HalfRow(0, 0, 0, 0, 3, 4, "lost", ["Wound"]), "round"),
                            new CardRow(14, "Blood Pact", 47, false, new HalfRow(0, 3, 1, 0, 0, 4, "permanently-lost", []), new HalfRow(2.5, 0, 0, 1, 2, 0, "discard", []), "hand"),
                        ]),
                    new CharacterCards("SawbonesID", "Sawbones", true, false, 0, [], Yours: false),
                ]),
            new ReviewTile(
                "ok",
                [
                    new ReviewRow(
                        5,
                        "BerserkerID",
                        "Berserker",
                        "turn",
                        "advice",
                        1.25,
                        3,
                        6,
                        new ReviewPlay("Reckless Offensive top, then Blood Pact bottom", [new AdviceCard(41, "top", 1, false, false, null), new AdviceCard(42, "bottom", 2, false, true, null)], null, null, 4.9),
                        new ReviewPlay("Blood Pact top, then Reckless Offensive bottom", [new AdviceCard(42, "top", 1, false, false, null), new AdviceCard(41, "bottom", 2, false, false, null)], null, null, 3.65),
                        new ReviewResults(5.4, 1.2, 0, 2.1),
                        new ReviewResults(7, 1, 0, 3)),
                    new ReviewRow(
                        5,
                        "BerserkerID",
                        "Berserker",
                        "choice",
                        "unweighed",
                        0,
                        0,
                        0,
                        new ReviewPlay("Reckless Offensive and Blood Pact", [new AdviceCard(41, "top", 1, false, false, null), new AdviceCard(42, "bottom", 2, false, false, null)], new AdviceLead(41, 22), null, 5.1),
                        null),
                    new ReviewRow(4, "BerserkerID", "Berserker", "choice", "same", 0, 1, 36, new ReviewPlay("Long rest", [], null, "long", 2.0), new ReviewPlay("Long rest", [], null, "long", 2.0)),
                ],
                new ReviewLine(3, 1, 1, 0, 1, 1.25, 1.25, 5, new ReviewResults(5.4, 1.2, 0, 2.1), new ReviewResults(7, 1, 0, 3)),
                1),
            new GoalTile(
                "ok",
                [
                    new GoalGroup(
                        "reach",
                        "Get to the goal",
                        "2 of 4 at the goal. Steps on the revealed map. A gain counts every move toward the goal, whoever's card made it.",
                        [new GoalColumn("gained", "Hexes gained", "signed"), new GoalColumn("togo", "Hexes to go", "count"), new GoalColumn("round", "Reached on", "round")],
                        [new GoalRow("BerserkerID", "Berserker", false, [6, 0, 4]), new GoalRow("SawbonesID", "Sawbones", false, [-1, 3, null])]),
                    new GoalGroup(
                        "kill",
                        "Kill all enemies",
                        "37% of the enemies killed.",
                        [new GoalColumn("share", "Share of the damage", "percent"), new GoalColumn("kills", "Kills", "count"), new GoalColumn("damage", "Damage dealt", "count")],
                        [new GoalRow("BerserkerID", "Berserker", false, [0.9, 2, 18]), new GoalRow("BeastTyrantBearID", "Bear", true, [0.1, 1, 2])]),
                ]),
            new MomentsTile(
                "ok",
                [
                    new MomentRow("kept-in", 4, "Sawbones healed Berserker for 4, which kept them in: Berserker dealt 14 after", 31.5, "points", "SawbonesID"),
                    new MomentRow("kill", 5, "Berserker killed the Inox Guard before it acted: 4.5 damage was expected of it", 12.0, "points", "BerserkerID"),
                    new MomentRow("shield", 3, "A shield took 3 off a hit that would have downed Sawbones", 6.0, "health", "SawbonesID"),
                ],
                new MomentRow("kill", 5, "Berserker killed the Inox Guard before it acted: 4.5 damage was expected of it", 12.0, "points", "BerserkerID"),
                [
                    new MomentRow("shield", 3, "A shield took 3 off a hit that would have downed Sawbones", 6.0, "health", "SawbonesID"),
                    new MomentRow("kept-in", 4, "Sawbones healed Berserker for 4, which kept them in: Berserker dealt 14 after", 31.5, "points", "SawbonesID"),
                    new MomentRow("kill", 5, "Berserker killed the Inox Guard before it acted: 4.5 damage was expected of it", 12.0, "points", "BerserkerID"),
                    new MomentRow("swing", 5, "Round 5 moved the win chance from 45% to 61%", 16.0, "points", null),
                ],
                [new MomentChance(3, 0.4), new MomentChance(4, 0.45), new MomentChance(5, 0.45), new MomentChance(6, 0.61)]),
            new RecordsTile(
                "ok",
                true,
                3,
                [
                    new RecordCharacter(
                        "BerserkerID",
                        "Berserker",
                        [new RecordFigure("damage", 21, 18, "scenario-3", 15, true), new RecordFigure("kills", 3, 5, "scenario-1", null, false), new RecordFigure("xp", 0, null, null, null, false)]),
                ]),
            new TeamTile(
                "ok",
                0.8,
                5,
                [
                    new TeamRow("BerserkerID", "Berserker", 0.75, 4, 1, new TeamHelped(0, 0, 0, 0, 0, 0, 3, 2), 1, "Round 4: dealt 6 more for itself, and the team gave up 3"),
                    new TeamRow("SawbonesID", "Sawbones", null, 0, 0, new TeamHelped(12, 3, 5, 6, 1, 2, 0, 0), 0, null),
                ],
                [new TeamLine("no-target", 4, "BerserkerID", "SawbonesID", "Berserker killed the Hound, and then Sawbones's attack was not made: Sawbones may have been left without a target")],
                [
                    new TeamTurn(4, "BerserkerID", "Berserker", "Reckless Offensive top, then Blood Pact bottom", "Blood Pact top, then Reckless Offensive bottom", 1.5, 3.0, true, 6.0, false),
                    new TeamTurn(5, "SawbonesID", "Sawbones", "Mending Touch top, then Lay Low bottom", "Mending Touch top, then Lay Low bottom", 2.0, 0.0, false),
                ],
                2));

        Matches(
            "state.json",
            Line(new StateMessage(1, "state", 17, new ScenarioInfo(2, 5, "SelectAbilityCardsOrLongRest", 3, false, "all"), tiles), ProtocolJson.Default.StateMessage));
    }

    [Fact]
    public void State_of_a_scenario_that_has_only_just_started()
    {
        var tiles = new TileSet(
            new BoardTile(false, [], [], []),
            new DamageTile([], 0, []),
            new SupportTile([]),
            new PaceTile([]),
            new DeckTile("no-live", null, []),
            new ThreatTile("no-live", 0, 0, 1.0, []),
            new WinTile("no-live", 0, null, null, false, 0, [], [], null),
            new CardsTile("no-live", []),
            ReviewTile.None(),
            GoalTile.None(),
            MomentsTile.None(),
            RecordsTile.None(),
            TeamTile.None());

        Matches(
            "state-empty.json",
            Line(new StateMessage(1, "state", 1, new ScenarioInfo(1, 0, null, null, false), tiles), ProtocolJson.Default.StateMessage));
    }

    [Fact]
    public void Advice_with_plays_and_a_character_that_has_none()
    {
        var advice = new AdviceBody(
            3,
            "ActionSelection",
            false,
            null,
            812,
            [
                new AdviceCharacter(
                    "BerserkerID",
                    "Berserker",
                    "turn",
                    null,
                    24,
                    24,
                    true,
                    ["Wound"],
                    [
                        new AdvicePlay(
                            "Reckless Offensive top, then Blood Pact bottom",
                            ["Reckless Offensive top: Move 2, then Attack 4 on the Inox Guard", "Blood Pact bottom [card lost]: Heal 3"],
                            4.9,
                            0.6,
                            3,
                            1.3,
                            1.5,
                            1,
                            8.1,
                            "Trades the most health: 4.9 damage, 0.6 kills, 3 healed, 1.3 still to take, worth 1.5 next round. Over the next play it deals 2.5 more damage, is worth 1.5 more next round, costs 1 more turn of stamina.",
                            Progress: 3,
                            Cards: [new AdviceCard(41, "top", 1, false, false, null), new AdviceCard(42, "bottom", 2, false, true, null)],
                            Lead: new AdviceLead(42, 30)),
                        new AdvicePlay(
                            "Blood Pact top, then Reckless Offensive bottom",
                            ["Blood Pact top: Attack 2 on the Inox Guard", "Reckless Offensive bottom: Move 3"],
                            2.4,
                            0.2,
                            0,
                            2.5,
                            0,
                            0,
                            0.1,
                            "8 health traded below the best: deals 2.5 less damage, heals 3 less, takes 1.2 more damage, is worth 1.5 less next round, saves 1 turn of stamina.",
                            OpensDoor: true,
                            Cards: [new AdviceCard(42, "top", 1, true, false, null), new AdviceCard(41, "bottom", 2, false, false, "Ring of Haste")],
                            Lead: new AdviceLead(42, 30)),
                    ]),
                new AdviceCharacter("SawbonesID", "Sawbones", "selection", "SawbonesID's hand is not listed with two cards or more in the line.", 0, 0, true, [], []),
            ]);

        Matches("advice.json", Line(new AdviceMessage(1, "advice", 42, "answer", null, advice), ProtocolJson.Default.AdviceMessage));
    }

    [Fact]
    public void A_party_plan_with_a_character_it_changes()
    {
        var plan = new PlanBody(
            "selection",
            "The Soothsinger takes Melody and Harmony + Echoing Aria, lead Echoing Aria (initiative 27) instead of Crippling Chorus + Echoing Aria, lead Crippling Chorus (initiative 11), and so acts after the Hound. Together that is worth 3.4 more than each character's own best.",
            14.2,
            10.8,
            false,
            4210,
            [
                new PlanCharacter(
                    "PlagueheraldID",
                    "Plagueherald",
                    false,
                    "Vile Pestilence + Dread, lead Dread (initiative 11)",
                    ["Dread top: Attack 2 on the Hound", "Vile Pestilence bottom: Move 4"],
                    [new AdviceCard(41, "top", 1, false, false, null), new AdviceCard(42, "bottom", 2, false, false, null)],
                    new AdviceLead(41, 52),
                    null,
                    Ally: true,
                    Fixed: true),
                new PlanCharacter(
                    "SoothsingerID",
                    "Soothsinger",
                    true,
                    "Melody and Harmony + Echoing Aria, lead Echoing Aria (initiative 27)",
                    ["Echoing Aria top: Shield 2"],
                    [],
                    null,
                    "long"),
            ]);

        Matches("plan.json", Line(new PlanMessage(1, "plan", 42, plan), ProtocolJson.Default.PlanMessage));
    }

    [Fact]
    public void A_party_plan_that_did_not_come() => Matches("plan-none.json", Line(new PlanMessage(1, "plan", 43, null), ProtocolJson.Default.PlanMessage));

    [Fact]
    public void Advice_that_says_why_there_is_no_answer() =>
        Matches(
            "advice-busy.json",
            Line(new AdviceMessage(1, "advice", 43, "busy", "The last question is still being worked out.", null), ProtocolJson.Default.AdviceMessage));

    [Fact]
    public void Writes_property_names_in_camel_case_and_keeps_nulls_explicit()
    {
        var line = Line(new StatusMessage(1, "status", null, new RulesStatus("loaded", 0), null), ProtocolJson.Default.StatusMessage);

        Assert.Equal("{\"v\":1,\"type\":\"status\",\"journal\":null,\"rules\":{\"state\":\"loaded\",\"issues\":0},\"error\":null}", line);
    }
}
