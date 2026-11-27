using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>The summons' own turns the journals record, and whether the advisor's AI allows what they did (docs/phase-3-plan.md §3j, A3).</summary>
public sealed class SummonAgreementTests
{
    private static readonly HeroSummon Wolf = CatalogueParser.ParseHeroSummon(Samples.Root("""
        Parser: HeroSummon
        ID: WolfID
        LocKey: $Wolf$
        Health: 6
        Move: 3
        Attack: 2
        Range: 1
        """));

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add("WolfID", Wolf),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private static string Line(string kind, string body) => $"{{\"v\":1,\"kind\":\"{kind}\",{body}}}";

    private static string Start(string actorType, string type = "SEventAbilityMove", string guid = "s1") =>
        Line("event", $"\"data\":{{\"$type\":\"{type}\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"{actorType}\",\"ActorClassID\":\"WolfID\",\"Strength\":3,\"CurrentPhaseActorGuid\":\"{guid}\",\"Round\":1}}");

    private static string Hit(string guid, string target) =>
        Line("event", $"\"data\":{{\"$type\":\"SEventActorDamaged\",\"ActorClassID\":\"{target}\",\"ActedOnByGUID\":\"{guid}\",\"AbilityType\":\"Attack\",\"Round\":1}}");

    private static string Live(string phase, int wolf, int ooze = 5) =>
        Line("live", $"\"phase\":\"{phase}\",\"round\":1,\"players\":[],\"heroSummons\":[{{\"class\":\"WolfID\",\"tile\":[{wolf},0],\"conditions\":[]}}],\"monsters\":[{{\"faction\":\"enemy\",\"class\":\"OozeID\",\"level\":1,\"tile\":[{ooze},0],\"conditions\":[],\"guid\":\"o1\"}}]");

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    /// <summary>The ranger's card makes the wolf, which is how the export says who owns it, and card 350 is Song of Speed.</summary>
    private static RulesDatabase RulesWithCards() => Rules() with
    {
        AbilityCards = new[]
        {
            new AbilityCard(21, "RangerID", "$card21$", "1", 35, CardPile.Discard, CardPile.Discard, new CardHalf([], 0, [], (YMapping)YamlReader.Parse("Summon: WolfID").Root), new CardHalf([], 0, [], YMapping.Empty)),
            AbilityCardParser.Parse(Samples.Root("""
                Parser: AbilityCard
                Name: $ABILITY_CARD_Speed$
                Character: SoothsingerID
                ID: 350
                Level: 1
                Initiative: 9
                Discard: [Discard,Discard]
                Data:
                    Top:
                        Abilities:
                            TPlaySong:
                                PlaySong: 1
                                Filter: Self
                                Song:
                                    Filter: Ally
                                    SongEffect:
                                        AbilityType: Move
                                        AbilityOverrides:
                                            TSongAttackBuff:
                                                ParentName: TSong
                                                Strength: 1
                    Bottom:
                        Abilities:
                            BMove:
                                Move: 2
                """)),
        }.ToImmutableDictionary(card => card.Id),
    };

    /// <summary>A corridor with no hex at 4, which cuts what is beyond it off.</summary>
    private static string CutCorridor(string houseRules) =>
        Line("map", $"\"round\":1,\"width\":8,\"height\":1,\"houseRules\":\"{houseRules}\",\"hexes\":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],\"props\":[]");

    private static string LiveWith(string phase, int wolf, int ooze, string player) =>
        Line("live", $"\"phase\":\"{phase}\",\"round\":1,\"players\":[{player}],\"heroSummons\":[{{\"class\":\"WolfID\",\"tile\":[{wolf},0],\"conditions\":[]}}],\"monsters\":[{{\"faction\":\"enemy\",\"class\":\"OozeID\",\"level\":1,\"tile\":[{ooze},0],\"conditions\":[],\"guid\":\"o1\"}}]");

    private const string Ranger = """{"class":"RangerID","tile":[3,0],"conditions":[],"active":[]}""";

    private static TurnResult Returning(string houseRules, int endsAt)
    {
        var events = Journal(CutCorridor(houseRules), LiveWith("ActionSelection", 0, 6, Ranger), Start("HeroSummon"), LiveWith("EndTurn", endsAt, 6, Ranger));
        return Assert.Single(SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, RulesWithCards()).Turns);
    }

    [Fact]
    public void With_nobody_to_go_for_and_the_house_rule_going_back_to_its_owner_agrees()
    {
        Assert.Equal(TurnOutcome.Agree, Returning("FrosthavenSummonFocus", endsAt: 2).Outcome);
    }

    [Fact]
    public void A_summon_the_player_kept_where_it_was_is_a_miss_that_says_the_return_was_skipped()
    {
        var result = Returning("FrosthavenSummonFocus", endsAt: 0);

        Assert.Equal(TurnOutcome.MoveDiffers, result.Outcome);
        Assert.Contains("(agrees if you skipped the return, keeping it where it is)", result.Detail);
    }

    [Fact]
    public void Without_the_house_rule_a_summon_with_nobody_to_go_for_stays()
    {
        Assert.Equal(TurnOutcome.Agree, Returning("", endsAt: 0).Outcome);
    }

    [Theory]
    [InlineData("[350]", TurnOutcome.Agree)]
    [InlineData("[]", TurnOutcome.MoveAndTargetsDiffer)]
    public void Under_the_song_of_speed_a_summon_moves_one_hex_further(string songsUp, TurnOutcome expected)
    {
        // From 0 the wolf's move 3 ends short of the ooze on 5; the song's fourth hex reaches it.
        var singer = $"{{\"class\":\"SoothsingerID\",\"tile\":[7,0],\"conditions\":[],\"active\":{songsUp}}}";
        var events = Journal(Corridor, LiveWith("ActionSelection", 0, 5, singer), Start("HeroSummon"), Hit("s1", "OozeID"), LiveWith("EndTurn", 4, 5, singer));

        var result = Assert.Single(SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, RulesWithCards()).Turns);

        Assert.Equal(expected, result.Outcome);
    }

    [Fact]
    public void A_summons_own_turn_runs_from_its_first_move_or_attack_to_the_end_of_turn()
    {
        var events = Journal(Corridor, Live("ActionSelection", 1), Start("HeroSummon"), Start("HeroSummon", "SEventAbilityAttack"), Hit("s1", "OozeID"), Live("EndTurn", 4));

        var turn = Assert.Single(SummonTurnExtractor.Extract(events));

        Assert.Equal(("WolfID", "s1", 3, 1), (turn.ClassId, turn.Guid, turn.MoveStrength, turn.Round));
        Assert.Equal(["OozeID"], turn.TargetsHit);
        Assert.Equal(1, turn.Before.Figures.Single(f => f.Role == FigureRole.HeroSummon).X);
        Assert.Equal(2, turn.EntriesBefore);
    }

    [Fact]
    public void A_commanded_move_is_not_a_summons_own_turn()
    {
        var events = Journal(Corridor, Live("ActionSelection", 1), Start("Player"), Live("EndTurn", 4));

        Assert.Empty(SummonTurnExtractor.Extract(events));
    }

    [Fact]
    public void A_turn_the_ai_allows_agrees()
    {
        // From 1 the wolf moves 3 to 4, next to the ooze on 5, and hits it.
        var events = Journal(Corridor, Live("ActionSelection", 1), Start("HeroSummon"), Hit("s1", "OozeID"), Live("EndTurn", 4));

        var report = SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, Rules());

        var result = Assert.Single(report.Turns);
        Assert.Equal(TurnOutcome.Agree, result.Outcome);
    }

    [Fact]
    public void A_summon_that_ended_where_no_play_allows_is_a_miss_with_the_board()
    {
        var events = Journal(Corridor, Live("ActionSelection", 1), Start("HeroSummon"), Live("EndTurn", 2));

        var result = Assert.Single(SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, Rules()).Turns);

        Assert.Equal(TurnOutcome.MoveDiffers, result.Outcome);
        Assert.Contains("WolfID move 3", result.Detail);
        Assert.False(string.IsNullOrEmpty(result.Board));
    }

    [Fact]
    public void A_summon_the_export_does_not_have_is_skipped_with_the_reason()
    {
        var events = Journal(Corridor, Live("ActionSelection", 1), Start("HeroSummon"), Live("EndTurn", 4));
        var rules = Rules() with { Summons = ImmutableDictionary<string, HeroSummon>.Empty };

        var result = Assert.Single(SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, rules).Turns);

        Assert.Equal((TurnOutcome.Skipped, "summon WolfID not in the rules export"), (result.Outcome, result.Detail));
    }
}

/// <summary>Every summon turn of the saved journals against the advisor's AI. Skipped unless GHCOACH_JOURNAL_DIR and GHCOACH_EXPORT_DIR are set.</summary>
public sealed class SummonAgreementRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    [Fact]
    public void The_summons_turns_in_the_saved_journals_are_mostly_allowed_by_the_ai()
    {
        var folder = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folder) || fixture.Database is null, $"Set {JournalVariable} and {RealExportFixture.Variable} to run this test.");

        var compared = 0;
        var agreed = 0;
        foreach (var path in Directory.GetFiles(folder!, "*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(path)).Events;
            var report = SummonAgreement.Run(SummonTurnExtractor.Extract(events), events, fixture.Database!);
            if (report.Turns.IsEmpty)
                continue;
            output.WriteLine($"{Path.GetFileName(path)}: {report.Agreed} of {report.Compared} agree, {report.Turns.Length - report.Compared} skipped");
            foreach (var miss in report.Turns.Where(turn => turn.Outcome is not TurnOutcome.Agree))
                output.WriteLine($"   round {miss.Round} {miss.ClassId}: {miss.Outcome}: {miss.Detail}");
            compared += report.Compared;
            agreed += report.Agreed;
        }
        output.WriteLine($"all: {agreed} of {compared} compared summon turns agree");

        Assert.True(compared > 0, "the journals have no summon turn to compare");
    }
}
