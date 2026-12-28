using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// The advisor's answer made before F10 is pressed (docs/phase-4-plan.md §4f decision 1): once for each live line a choice or a turn is made
/// on, in the background, out of the way of F10, so that F10 on the same line has its answer at once.
/// </summary>
public sealed class PredictionServiceTests : IDisposable
{
    private const string Selecting = "SelectAbilityCardsOrLongRest";
    private const string Acting = "ActionSelection";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-prediction-tests", Guid.NewGuid().ToString("N"));
    private readonly StringWriter _log = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
    private readonly RulesHolder _rules = new();
    private readonly JournalPipeline _pipeline;

    public PredictionServiceTests()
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

    private static string LiveLine(string phase, int round = 1) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{phase}\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[]}}";

    private const string EventLine = "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAbilityMove\",\"Round\":1}}";

    private void AScenarioIsUnderWay(string phase)
    {
        _pipeline.FileOpened("journal-1.ndjson");
        _pipeline.LinesRead([LiveLine(phase)]);
    }

    private IReadOnlyList<JournalEvent> Input()
    {
        Assert.True(_pipeline.TryGetAskInput(out var input));
        return input!;
    }

    private static LiveAnswer Answer(string note) => new(1, Acting, ImmutableArray<LiveCharacter>.Empty, note, false, 7);

    private sealed class Advisor
    {
        public int Calls { get; private set; }

        public Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> Run => (_, _) =>
        {
            Calls++;
            return Answer($"call {Calls}");
        };
    }

    private PredictionService Service(Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> advisor, Func<bool>? busy = null, TimeSpan? poll = null) =>
        new(_pipeline, _rules, _log, advisor, busy, poll);

    [Theory]
    [InlineData(Selecting)]
    [InlineData(Acting)]
    public async Task A_card_choice_line_and_a_turn_line_are_predicted_once_and_the_prediction_is_found_for_the_same_input(string phase)
    {
        await LoadRules();
        AScenarioIsUnderWay(phase);
        var advisor = new Advisor();
        var service = Service(advisor.Run);

        Assert.True(service.Step());
        Assert.False(service.Step()); // the same line again

        Assert.Equal(1, advisor.Calls);
        var found = service.Find(Input());
        Assert.NotNull(found);
        Assert.Equal("call 1", (await found)!.Note);
    }

    [Fact]
    public async Task A_line_of_another_phase_is_not_predicted()
    {
        await LoadRules();
        AScenarioIsUnderWay("MonsterClassesSelectAbilityCards");
        var advisor = new Advisor();
        var service = Service(advisor.Run);

        Assert.False(service.Step());

        Assert.Equal(0, advisor.Calls);
        Assert.Null(service.Find(Input()));
    }

    [Fact]
    public async Task A_later_line_is_predicted_again_and_the_earlier_input_is_no_longer_found()
    {
        await LoadRules();
        AScenarioIsUnderWay(Selecting);
        var advisor = new Advisor();
        var service = Service(advisor.Run);
        service.Step();
        var earlier = Input();

        _pipeline.LinesRead([LiveLine(Acting)]);
        Assert.True(service.Step());

        Assert.Equal(2, advisor.Calls);
        Assert.Null(service.Find(earlier));
        Assert.Equal("call 2", (await service.Find(Input())!)!.Note);
    }

    [Fact]
    public async Task What_the_game_wrote_after_the_line_is_not_answered_from_the_prediction_and_does_not_start_another()
    {
        await LoadRules();
        AScenarioIsUnderWay(Acting);
        var advisor = new Advisor();
        var service = Service(advisor.Run);
        service.Step();

        _pipeline.LinesRead([EventLine]);

        // The acting figure is read from the events after the live line, so an input with more of them is another question.
        Assert.Null(service.Find(Input()));
        Assert.False(service.Step());
        Assert.Equal(1, advisor.Calls);
    }

    [Fact]
    public async Task Nothing_is_predicted_while_an_answer_is_being_worked_out_and_it_is_after()
    {
        await LoadRules();
        AScenarioIsUnderWay(Selecting);
        var advisor = new Advisor();
        var busy = true;
        var service = Service(advisor.Run, () => busy);

        Assert.False(service.Step());
        Assert.Equal(0, advisor.Calls);

        busy = false;
        Assert.True(service.Step());
        Assert.Equal(1, advisor.Calls);
    }

    [Fact]
    public async Task A_prediction_that_fails_is_logged_and_gives_nothing_to_wait_for_and_is_not_tried_again()
    {
        await LoadRules();
        AScenarioIsUnderWay(Selecting);
        var service = Service((_, _) => throw new InvalidOperationException("the search broke"));

        Assert.True(service.Step());

        Assert.Contains("the search broke", _log.ToString());
        Assert.Null(await service.Find(Input())!);
        Assert.False(service.Step());
        Assert.False(service.IsWorking);
    }

    [Fact]
    public async Task It_is_working_while_the_advisor_runs_and_a_question_for_the_same_input_can_wait_for_it()
    {
        await LoadRules();
        AScenarioIsUnderWay(Selecting);
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var service = Service((_, _) =>
        {
            started.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
            return Answer("slow");
        });

        var running = Task.Run(service.Step, TestContext.Current.CancellationToken);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var waiting = service.Find(Input());

        Assert.True(service.IsWorking);
        Assert.NotNull(waiting);
        Assert.False(waiting.IsCompleted);

        release.Set();
        Assert.True(await running);
        Assert.Equal("slow", (await waiting)!.Note);
        Assert.False(service.IsWorking);
    }

    [Fact]
    public async Task Nothing_is_predicted_before_the_rules_are_loaded_or_a_scenario_is_under_way()
    {
        var advisor = new Advisor();
        var service = Service(advisor.Run);

        Assert.False(service.Step()); // no rules

        await LoadRules();
        Assert.False(service.Step()); // no scenario
        Assert.Equal(0, advisor.Calls);
    }

    [Fact]
    public async Task The_service_predicts_on_its_own_and_stops_when_it_is_told_to()
    {
        await LoadRules();
        AScenarioIsUnderWay(Selecting);
        var advisor = new Advisor();
        using var stop = new CancellationTokenSource();

        var running = Service(advisor.Run, poll: TimeSpan.FromMilliseconds(20)).RunAsync(stop.Token);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (advisor.Calls == 0 && DateTime.UtcNow < until)
            await Task.Delay(10, TestContext.Current.CancellationToken);
        await stop.CancelAsync();

        Assert.Same(running, await Task.WhenAny(running, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)));
        Assert.Equal(1, advisor.Calls);
    }
}
