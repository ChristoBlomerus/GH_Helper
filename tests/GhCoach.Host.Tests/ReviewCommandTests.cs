using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.Tests;

/// <summary>The offline review of a recorded journal (docs/phase-4-plan.md §4f): the same moments the Review tile holds, printed.</summary>
public sealed class ReviewCommandTests
{
    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase, string hand, string round) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'KnightID','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],"
            + $"'longResting':false,'yours':true,'hand':{hand},'round':{round}}}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}]}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[]
            {
                Card(11, 30, Half("Attack", 3), Half("Move", 1)),
                Card(12, 40, Half("Attack", 1), Half("Move", 2)),
                Card(13, 50, Half("Attack", 1), Half("Move", 1)),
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

    /// <summary>A round in which the knight took cards 12 and 13, leaving out the one that kills the ooze.</summary>
    private static IReadOnlyList<JournalEvent> AWorseChoice() =>
        JournalReader.Read([Corridor, Live("SelectAbilityCardsOrLongRest", "[11,12,13]", "[]"), Live("MonsterClassesSelectAbilityCards", "[13]", "[12,13]")]).Events;

    private static string Printed(Action<StringWriter> print)
    {
        using var output = new StringWriter();
        print(output);
        return output.ToString();
    }

    [Fact]
    public void A_scenario_is_printed_with_each_moment_the_advice_against_the_play_and_the_scenarios_line()
    {
        var text = Printed(output => ReviewCommand.Report(output, AWorseChoice(), Rules(), TimeSpan.FromMilliseconds(500)));

        Assert.Contains("== scenario 1: 1 moments, 1 judged", text);
        Assert.Contains("round 1  KnightID  choice: advice better by", text);
        Assert.Contains(", played 3 of 3", text);
        Assert.Contains("advice: ", text);
        Assert.Contains("played: ", text);
        Assert.Contains("As advised 0 of 1; advice ahead by", text);
    }

    [Fact]
    public void A_scenario_with_no_moment_that_is_over_prints_nothing()
    {
        var open = JournalReader.Read([Corridor, Live("SelectAbilityCardsOrLongRest", "[11,12,13]", "[]")]).Events;

        Assert.Equal("", Printed(output => ReviewCommand.Report(output, open, Rules(), TimeSpan.FromMilliseconds(500))));
    }

    [Fact]
    public void Another_scenario_is_left_out_when_one_is_asked_for()
    {
        var text = Printed(output => ReviewCommand.Report(output, AWorseChoice(), Rules(), TimeSpan.FromMilliseconds(500), only: 2));

        Assert.Equal("", text);
    }

    [Fact]
    public void A_turns_figures_are_set_against_what_was_expected_of_it_when_that_is_known()
    {
        var actual = new ReviewResults(7, 1, 0, 3);

        Assert.Equal(
            "dealt 7 (expected 5.4); kills 1 (1.2); healed 0 (0); party took 3 (2.1)",
            ReviewCommand.FiguresText(actual, new ReviewResults(5.4, 1.2, 0, 2.1)));
        Assert.Equal("dealt 7; kills 1; healed 0; party took 3", ReviewCommand.FiguresText(actual, null));
    }

    [Fact]
    public void The_scenarios_line_is_followed_by_what_your_turns_did_against_what_was_expected_of_them()
    {
        var line = new ReviewLine(2, 1, 1, 0, 0, 1.5, 1.5, 3, new ReviewResults(9.5, 2, 1, 4), new ReviewResults(12, 2, 0, 5));

        Assert.Equal("Your turns: dealt 12 (expected 9.5); kills 2 (2); healed 0 (1); party took 5 (4)", ReviewCommand.TurnsText(line));
        Assert.Null(ReviewCommand.TurnsText(new ReviewLine(2, 1, 1, 0, 0, 1.5, 1.5, 3)));
    }

    [Fact]
    public void The_line_says_only_what_happened()
    {
        Assert.Equal("As advised 5 of 9", ReviewCommand.LineText(new ReviewLine(9, 5, 0, 0, 0, 0, 0, 0)));
        Assert.Equal(
            "As advised 5 of 9; advice ahead by 6.2 in all; most in round 4 (3.4); your plays ahead twice; 1 not weighed",
            ReviewCommand.LineText(new ReviewLine(9, 5, 3, 2, 1, 6.2, 3.4, 4)));
        Assert.Equal(
            "As advised 1 of 9; advice ahead by 1.0 in all; your plays ahead 4 times",
            ReviewCommand.LineText(new ReviewLine(9, 1, 1, 4, 0, 1.0, 1.0, 2)));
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

        Assert.Equal(2, ReviewCommand.Run(args, output, error));

        Assert.Contains("Usage: GhCoach.Host review", error.ToString());
        Assert.Equal("", output.ToString());
    }

    [Fact]
    public void A_journal_that_cannot_be_read_is_an_error_message_and_exit_code_1()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var missing = Path.Combine(Path.GetTempPath(), "ghcoach-review-missing", Guid.NewGuid().ToString("N"), "j.ndjson");

        Assert.Equal(1, ReviewCommand.Run(["--journal", missing, "--rules", Path.GetTempPath()], output, error));

        Assert.Contains("review failed", error.ToString());
    }
}
