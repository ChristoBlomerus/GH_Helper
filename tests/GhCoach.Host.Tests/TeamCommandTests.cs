using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Host.Tests;

/// <summary>The offline judging of a recorded journal for the team (docs/phase-4-play-plan.md §4p, part A): the same turns the Team tile holds, printed.</summary>
public sealed class TeamCommandTests
{
    private const string Knight = "KnightID";
    private const string Rogue = "RogueID";

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase, bool oozeAlive = true) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':["
            + $"{{'class':'{Knight}','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],'longResting':false,'yours':true,'hand':[],'round':[11,12]}},"
            + $"{{'class':'{Rogue}','health':6,'maxHealth':6,'tile':[2,0],'conditions':[],'longResting':false,'yours':false,'hand':[],'round':[21,22]}}],"
            + "'heroSummons':[],'monsters':[" + (oozeAlive ? "{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}" : "") + "]}");

    private static string Started(string actor, int card, string abilityType) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{card},"
            + $"'ActorClassID':'{actor}','ActorType':'Player','AbilityType':'{abilityType}','Round':1}}}}");

    private static string Hit(string attacker, int damage, int health) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorDamaged','ActorClassID':'OozeID','ActorType':'Enemy','ActorGuid':'g1',"
            + $"'ActedOnByClassID':'{attacker}','ActedOnType':'Player','DamageTaken':{damage},'Health':{health},'Round':1}}}}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, string owner, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, owner, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[]
            {
                Card(11, Knight, 30, Half("Attack", 3), Half("Move", 1)),
                Card(12, Knight, 40, Half("Attack", 1), Half("Move", 2)),
                Card(21, Rogue, 60, Half("Attack", 3), Half("Move", 1)),
                Card(22, Rogue, 70, Half("Attack", 1), Half("Move", 2)),
            }.ToImmutableDictionary(card => card.Id),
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

    /// <summary>A round in which the knight takes the kill the rogue's attack would have had, and the rogue is left with nothing to hit.</summary>
    private static IReadOnlyList<JournalEvent> TheKnightTakesTheKill() =>
        JournalReader.Read(
        [
            Corridor,
            Live("ActionSelection"), Started(Knight, 11, "Attack"), Hit(Knight, 3, 0),
            Live("ActionSelection", oozeAlive: false), Started(Knight, 12, "Move"),
            Live("ActionSelection", oozeAlive: false), Started(Rogue, 21, "Attack"),
            Live("ActionSelection", oozeAlive: false), Started(Rogue, 22, "Move"),
            Live("EndTurn", oozeAlive: false),
        ]).Events;

    private static string Printed(Action<StringWriter> print)
    {
        using var output = new StringWriter();
        print(output);
        return output.ToString();
    }

    [Fact]
    public void A_scenario_is_printed_with_its_turns_the_party_and_character_figures_and_the_time_taken()
    {
        var text = Printed(output => TeamCommand.Report(output, TheKnightTakesTheKill(), Rules(), TimeSpan.FromSeconds(1)));

        Assert.Contains("== scenario 1: 2 turns due", text);
        Assert.Contains("party teamwork", text);
        Assert.Contains(": teamwork ", text);
        Assert.Contains(": selfish", text); // the knight took the kill the rogue was lined up for
        Assert.Contains("time per turn: median", text);
    }

    [Fact]
    public void A_scenario_with_no_turn_that_is_over_prints_nothing()
    {
        var open = JournalReader.Read([Corridor, Live("ActionSelection")]).Events;

        Assert.Equal("", Printed(output => TeamCommand.Report(output, open, Rules(), TimeSpan.FromSeconds(1))));
    }

    [Fact]
    public void Another_scenario_is_left_out_when_one_is_asked_for()
    {
        var text = Printed(output => TeamCommand.Report(output, TheKnightTakesTheKill(), Rules(), TimeSpan.FromSeconds(1), only: 2));

        Assert.Equal("", text);
    }

    [Theory]
    [InlineData("--journal", "j.ndjson")] // no rules
    [InlineData("--journal", "j.ndjson", "--rules", "r", "--ruleset", "expansion")]
    [InlineData("--journal", "j.ndjson", "--rules", "r", "--budget-ms", "0")]
    [InlineData("--journal", "j.ndjson", "--rules", "r", "--scenario", "x")]
    [InlineData("--journal", "j.ndjson", "--rules", "r", "--surprise", "1")]
    [InlineData("--journal")]
    public void Arguments_it_does_not_understand_get_the_usage_and_exit_code_2(params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, TeamCommand.Run(args, output, error));

        Assert.Contains("Usage: GhCoach.Host team", error.ToString());
        Assert.Equal("", output.ToString());
    }

    [Fact]
    public void A_journal_that_cannot_be_read_is_an_error_message_and_exit_code_1()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var missing = Path.Combine(Path.GetTempPath(), "ghcoach-team-missing", Guid.NewGuid().ToString("N"), "j.ndjson");

        Assert.Equal(1, TeamCommand.Run(["--journal", missing, "--rules", Path.GetTempPath()], output, error));

        Assert.Contains("team failed", error.ToString());
    }
}
