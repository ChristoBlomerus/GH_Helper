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
                    new DamageRow("BeastTyrantBearID", "Bear", true, 1, 2, 0.6667, 1, 0, 0.0, null, null, 0, 0),
                    new DamageRow("SawbonesID", "Sawbones", false, 0, 0, null, 0, 0, null, null, -2.0, 2, 5),
                ],
                3,
                [29, 0, 12]),
            new SupportTile([new SupportRow("BerserkerID", "Berserker", false, 4, 25, 1, 2, 0.75, 0.6667, 8, 0, 0, 0), new SupportRow("SawbonesID", "Sawbones", false, 0, 5, 0, 0, null, null, 0, 3, 6, 1)]),
            new PaceTile([new PaceRow("BerserkerID", "Berserker", 3, 6, 1, 17, 4, false, 2, 3, 1.0, 3, 1, 9, 4), new PaceRow("SawbonesID", "Sawbones", 3, 7, 0, 21, 4, true, 0, 1, null, 0, 0, 0, 0)]),
            new DeckTile(
                "ok",
                "SelectAbilityCardsOrLongRest",
                [
                    new DeckRow("BerserkerID", "Berserker", false, 14, 2, 1, 1, 0, true, 0, false, [SampleOdds]),
                    new DeckRow("SawbonesID", "Sawbones", true, 12, 0, 0, 0, 0, false, 0, false, []),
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
                new WinDrivers(38.0, null, 11.25, 4.0, 5.5, "cards", "SawbonesID", "Sawbones")),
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
                            new CardRow(12, "Reckless Offensive", 22, true, new HalfRow(4.875, 0, 0, 0, 0, 0, "discard", []), new HalfRow(0, 0, 0, 0, 3, 4, "lost", ["Wound"])),
                            new CardRow(14, "Blood Pact", 47, false, new HalfRow(0, 3, 1, 0, 0, 4, "permanently-lost", []), new HalfRow(2.5, 0, 0, 1, 2, 0, "discard", [])),
                        ]),
                    new CharacterCards("SawbonesID", "Sawbones", true, false, 0, []),
                ]));

        Matches(
            "state.json",
            Line(new StateMessage(1, "state", 17, new ScenarioInfo(2, 5, "SelectAbilityCardsOrLongRest", 3, false), tiles), ProtocolJson.Default.StateMessage));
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
            new CardsTile("no-live", []));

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
                            "Trades the most health: 4.9 damage, 0.6 kills, 3 healed, 1.3 still to take, worth 1.5 next round. Over the next play it deals 2.5 more damage, is worth 1.5 more next round, costs 1 more turn of stamina."),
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
                            "8 health traded below the best: deals 2.5 less damage, heals 3 less, takes 1.2 more damage, is worth 1.5 less next round, saves 1 turn of stamina."),
                    ]),
                new AdviceCharacter("SawbonesID", "Sawbones", "selection", "SawbonesID's hand is not listed with two cards or more in the line.", 0, 0, true, [], []),
            ]);

        Matches("advice.json", Line(new AdviceMessage(1, "advice", 42, "answer", null, advice), ProtocolJson.Default.AdviceMessage));
    }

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
