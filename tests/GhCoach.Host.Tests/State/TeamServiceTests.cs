using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// The team judging as the host works it out in the background (docs/phase-4-play-plan.md §4p, part A): each turn once, the latest round first,
/// out of the way of F10, and never an exception that stops the rest. It is the review's service for another question, so these are the review's
/// service tests for it.
/// </summary>
public sealed class TeamServiceTests : IDisposable
{
    private const string File = "journal-1.ndjson";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-team-tests", Guid.NewGuid().ToString("N"));
    private readonly StringWriter _log = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
    private readonly RulesHolder _rules = new();
    private readonly JournalPipeline _pipeline;

    public TeamServiceTests()
    {
        Directory.CreateDirectory(_directory);
        _pipeline = new JournalPipeline(_rules, new SessionDumper(Path.Combine(_directory, "sessions"), TextWriter.Null), _time);
    }

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    private static RulesDatabase EmptyRules() =>
        new(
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

    private Task LoadRules() => _rules.LoadAsync(_directory, _ => EmptyRules(), TextWriter.Null, CancellationToken.None);

    private static string LiveLine(string phase, int round) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[]}}";

    private void AScenarioIsUnderWay()
    {
        _pipeline.FileOpened(File);
        _pipeline.LinesRead([LiveLine("ActionSelection", 1)]);
    }

    private static MomentKey Key(int round) => new(round, "KnightID", ReviewKind.Turn);

    private static TeamJudgement Judgement(MomentKey key) =>
        new(key, "played", "best", Gain: 1, Possible: 2, OwnGain: 0, Cost: 1, Selfish: false);

    /// <summary>Turns for these rounds that record the order they were judged in and the budget they were given.</summary>
    private static (Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueTeamTurn>> Due, List<(int Round, TimeSpan? Budget)> Judged) Rounds(params int[] rounds)
    {
        var judged = new List<(int, TimeSpan?)>();
        ImmutableArray<DueTeamTurn> Due(IReadOnlyList<JournalEvent> lines, RulesDatabase database) =>
            [.. rounds.Select(round => new DueTeamTurn(Key(round), budget =>
            {
                judged.Add((round, budget));
                return new TeamOutcome(Judgement(Key(round)), null);
            }))];
        return (Due, judged);
    }

    private TeamService Service(Func<IReadOnlyList<JournalEvent>, RulesDatabase, ImmutableArray<DueTeamTurn>> due, Func<bool>? busy = null, TimeSpan? poll = null) =>
        new(_pipeline, _rules, _log, busy, due, poll, budget: TimeSpan.FromMilliseconds(250));

    [Fact]
    public async Task Each_turn_is_judged_the_latest_round_first_with_the_budget_it_was_given_and_kept()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var (due, judged) = Rounds(1, 3, 2);

        var count = Service(due).Pass(CancellationToken.None);

        Assert.Equal(3, count);
        Assert.Equal([(3, (TimeSpan?)TimeSpan.FromMilliseconds(250)), (2, TimeSpan.FromMilliseconds(250)), (1, TimeSpan.FromMilliseconds(250))], judged);
        var snapshot = _pipeline.Team.Of(File, 1);
        Assert.Equal([1, 2, 3], snapshot.Judgements.Select(judgement => judgement.Round).Order());
        Assert.Equal(0, snapshot.Pending);
    }

    [Fact]
    public async Task Judging_asks_for_the_next_publish()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        Assert.True(_pipeline.TryBuildState(out _, out _)); // the line that arrived
        Assert.False(_pipeline.TryBuildState(out _, out _));

        Service(Rounds(1).Due).Pass(CancellationToken.None);

        Assert.True(_pipeline.TryBuildState(out var state, out _));
        Assert.Equal("ok", state!.Tiles.Team.Availability);
        Assert.Equal(0, state.Tiles.Team.Pending);
        Assert.Single(_pipeline.Team.Of(File, 1).Judgements);
    }

    [Fact]
    public async Task A_turn_judged_is_not_judged_again_and_a_look_with_nothing_new_judges_nothing()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var (due, judged) = Rounds(1);
        var service = Service(due);
        service.Pass(CancellationToken.None);

        Assert.Equal(0, service.Pass(CancellationToken.None)); // no new line
        _pipeline.LinesRead([LiveLine("EndTurn", 1)]);
        Assert.Equal(0, service.Pass(CancellationToken.None)); // a new line, the same turn

        Assert.Single(judged);
    }

    [Fact]
    public async Task A_turn_that_comes_with_later_lines_is_judged_alone()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var rounds = new List<int> { 1 };
        var judged = new List<int>();
        ImmutableArray<DueTeamTurn> Due(IReadOnlyList<JournalEvent> lines, RulesDatabase database) =>
            [.. rounds.Select(round => new DueTeamTurn(Key(round), _ =>
            {
                judged.Add(round);
                return new TeamOutcome(Judgement(Key(round)), null);
            }))];
        var service = Service(Due);
        service.Pass(CancellationToken.None);

        rounds.Add(2);
        _pipeline.LinesRead([LiveLine("EndTurn", 2)]);
        service.Pass(CancellationToken.None);

        Assert.Equal([1, 2], judged);
    }

    [Fact]
    public async Task A_turn_with_nothing_to_judge_is_done_and_not_shown()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        ImmutableArray<DueTeamTurn> Due(IReadOnlyList<JournalEvent> lines, RulesDatabase database) =>
            [new DueTeamTurn(Key(1), _ => TeamOutcome.Not("no team choice in the turn"))];
        var service = Service(Due);

        Assert.Equal(1, service.Pass(CancellationToken.None));

        Assert.True(_pipeline.Team.IsDone(File, 1, Key(1)));
        Assert.Empty(_pipeline.Team.Of(File, 1).Judgements);
        Assert.Equal(0, service.Pass(CancellationToken.None));
    }

    [Fact]
    public async Task It_stands_aside_while_an_answer_is_being_worked_out_and_goes_on_after()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var (due, judged) = Rounds(1, 2);
        var busy = true;
        var service = Service(due, () => busy);

        Assert.Equal(0, service.Pass(CancellationToken.None));
        Assert.Empty(judged);
        Assert.Equal(2, _pipeline.Team.Of(File, 1).Pending);

        busy = false;
        Assert.Equal(2, service.Pass(CancellationToken.None));
        Assert.Equal(0, _pipeline.Team.Of(File, 1).Pending);
    }

    [Fact]
    public async Task A_turn_the_advisor_fails_on_is_logged_and_left_out_and_the_others_are_still_judged()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        ImmutableArray<DueTeamTurn> Due(IReadOnlyList<JournalEvent> lines, RulesDatabase database) =>
        [
            new DueTeamTurn(Key(2), _ => throw new InvalidOperationException("the search broke")),
            new DueTeamTurn(Key(1), _ => new TeamOutcome(Judgement(Key(1)), null)),
        ];
        var service = Service(Due);

        Assert.Equal(2, service.Pass(CancellationToken.None));

        Assert.Equal(1, Assert.Single(_pipeline.Team.Of(File, 1).Judgements).Round);
        Assert.True(_pipeline.Team.IsDone(File, 1, Key(2)));
        Assert.Contains("the search broke", _log.ToString());
    }

    [Fact]
    public async Task Nothing_is_judged_until_the_rules_are_loaded_or_a_scenario_is_under_way()
    {
        var (due, judged) = Rounds(1);
        var service = Service(due);

        Assert.Equal(0, service.Pass(CancellationToken.None)); // no rules

        await LoadRules();
        Assert.Equal(0, service.Pass(CancellationToken.None)); // no scenario
        Assert.Empty(judged);
    }

    [Fact]
    public async Task A_cancelled_pass_judges_nothing_and_says_so()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var (due, judged) = Rounds(1);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.Throws<OperationCanceledException>(() => Service(due).Pass(cancelled.Token));

        Assert.Empty(judged);
        Assert.Empty(_pipeline.Team.Of(File, 1).Judgements);
    }

    [Fact]
    public async Task The_service_looks_again_on_its_own_and_stops_when_it_is_told_to()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var (due, judged) = Rounds(1);
        using var stop = new CancellationTokenSource();

        var running = Service(due, poll: TimeSpan.FromMilliseconds(20)).RunAsync(stop.Token);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (_pipeline.Team.Of(File, 1).Judgements.IsEmpty && DateTime.UtcNow < until)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        await stop.CancelAsync();

        Assert.Same(running, await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)));
        Assert.Single(judged);
    }
}
