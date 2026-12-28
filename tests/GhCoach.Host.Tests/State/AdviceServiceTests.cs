using System.Collections.Immutable;
using System.Text.Json;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// "What should I do next?" as the host answers it (docs/phase-3-plan.md, P3-M6): one question at a time, an answer that says why when there
/// is none, and never an exception on the way to the overlay.
/// </summary>
public sealed class AdviceServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ghcoach-advice-tests", Guid.NewGuid().ToString("N"));
    private readonly StringWriter _output = new();
    private readonly StringWriter _log = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
    private readonly RulesHolder _rules = new();
    private readonly JournalPipeline _pipeline;

    public AdviceServiceTests()
    {
        Directory.CreateDirectory(_directory);
        _pipeline = new JournalPipeline(_rules, new SessionDumper(Path.Combine(_directory, "sessions"), TextWriter.Null), _time);
    }

    public void Dispose()
    {
        _output.Dispose();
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

    private void AScenarioIsUnderWay()
    {
        _pipeline.FileOpened("journal-1.ndjson");
        _pipeline.LinesRead(["{\"v\":1,\"kind\":\"live\",\"phase\":\"ActionSelection\",\"round\":2,\"players\":[],\"monsters\":[],\"heroSummons\":[]}"]);
    }

    private static LiveAnswer Answer(string note) => new(2, "ActionSelection", ImmutableArray<LiveCharacter>.Empty, note, false, 7);

    private AdviceService Service(Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer>? advisor = null) =>
        new(_pipeline, _rules, new ProtocolWriter(_output), _log, advisor ?? ((_, _) => Answer("fake")));

    private List<JsonElement> Messages() =>
        [.. _output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement.Clone())];

    private static string Status(JsonElement message) => message.GetProperty("status").GetString()!;

    [Fact]
    public async Task An_ask_is_answered_with_the_advisors_answer_and_the_id_it_came_with()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        IReadOnlyList<JournalEvent>? given = null;

        await Service((events, _) =>
        {
            given = events;
            return Answer("a monster is acting");
        }).AskAsync(41);

        var message = Assert.Single(Messages());
        Assert.Equal(("advice", 41, "answer"), (message.GetProperty("type").GetString(), message.GetProperty("id").GetInt32(), Status(message)));
        Assert.Equal(JsonValueKind.Null, message.GetProperty("message").ValueKind);
        var advice = message.GetProperty("advice");
        Assert.Equal((2, "a monster is acting"), (advice.GetProperty("round").GetInt32(), advice.GetProperty("note").GetString()));
        Assert.Equal("ActionSelection", Assert.Single(given!).Phase);
    }

    private AdviceService ServiceWithPredictions(
        PredictionService predictions,
        Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer>? advisor = null,
        TimeSpan? wait = null) =>
        new(_pipeline, _rules, new ProtocolWriter(_output), _log, advisor ?? ((_, _) => Answer("asked")), predictions: predictions, predictionWait: wait);

    private PredictionService Predictions(Func<IReadOnlyList<JournalEvent>, RulesDatabase, LiveAnswer> advisor) =>
        new(_pipeline, _rules, _log, advisor);

    private static string NoteOf(JsonElement message) => message.GetProperty("advice").GetProperty("note").GetString()!;

    [Fact]
    public async Task An_ask_on_a_line_that_was_predicted_is_answered_from_the_prediction_and_the_advisor_is_not_asked()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var predictions = Predictions((_, _) => Answer("predicted"));
        Assert.True(predictions.Step());
        var asked = false;

        await ServiceWithPredictions(predictions, (_, _) =>
        {
            asked = true;
            return Answer("asked");
        }).AskAsync(5);

        Assert.Equal("predicted", NoteOf(Assert.Single(Messages())));
        Assert.False(asked);
    }

    [Fact]
    public async Task An_ask_on_a_line_that_was_not_predicted_asks_the_advisor_as_it_always_did()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var predictions = Predictions((_, _) => Answer("predicted"));
        Assert.True(predictions.Step());
        // The game wrote something after the line the prediction was made for.
        _pipeline.LinesRead(["{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventAbilityMove\",\"Round\":2}}"]);

        await ServiceWithPredictions(predictions).AskAsync(5);

        Assert.Equal("asked", NoteOf(Assert.Single(Messages())));
    }

    [Fact]
    public async Task An_ask_while_the_prediction_is_still_being_worked_out_waits_for_it_instead_of_searching_again()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var predictions = Predictions((_, _) =>
        {
            started.Set();
            Assert.True(release.Wait(TimeSpan.FromSeconds(10)));
            return Answer("predicted late");
        });
        var making = Task.Run(predictions.Step, TestContext.Current.CancellationToken);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var asked = false;

        var answering = ServiceWithPredictions(predictions, (_, _) =>
        {
            asked = true;
            return Answer("asked");
        }).AskAsync(5);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.False(answering.IsCompleted); // it is waiting for the prediction
        release.Set();
        await making;
        await answering;

        Assert.Equal("predicted late", NoteOf(Assert.Single(Messages())));
        Assert.False(asked);
    }

    [Fact]
    public async Task An_ask_that_waited_too_long_for_a_prediction_works_the_answer_out_itself()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var predictions = Predictions((_, _) =>
        {
            started.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return Answer("predicted late");
        });
        var making = Task.Run(predictions.Step, TestContext.Current.CancellationToken);
        Assert.True(started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        await ServiceWithPredictions(predictions, wait: TimeSpan.FromMilliseconds(30)).AskAsync(5);
        release.Set();
        await making;

        Assert.Equal("asked", NoteOf(Assert.Single(Messages())));
    }

    [Fact]
    public async Task An_ask_on_a_line_whose_prediction_failed_asks_the_advisor()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var predictions = Predictions((_, _) => throw new InvalidOperationException("the search broke"));
        Assert.True(predictions.Step());

        await ServiceWithPredictions(predictions).AskAsync(5);

        Assert.Equal("asked", NoteOf(Assert.Single(Messages())));
    }

    [Fact]
    public async Task Before_the_rules_have_loaded_there_is_no_answer_and_it_says_so()
    {
        AScenarioIsUnderWay();
        var called = false;

        await Service((_, _) =>
        {
            called = true;
            return Answer("never");
        }).AskAsync(1);

        var message = Assert.Single(Messages());
        Assert.Equal("rules-loading", Status(message));
        Assert.Contains("loading", message.GetProperty("message").GetString());
        Assert.Equal(JsonValueKind.Null, message.GetProperty("advice").ValueKind);
        Assert.False(called);
    }

    [Fact]
    public async Task A_missing_export_and_a_failed_read_are_told_apart()
    {
        await _rules.LoadAsync(Path.Combine(_directory, "no-export"), _ => EmptyRules(), TextWriter.Null, CancellationToken.None);
        AScenarioIsUnderWay();
        await Service().AskAsync(1);

        var failing = new RulesHolder();
        await failing.LoadAsync(_directory, _ => throw new InvalidDataException("bad export"), TextWriter.Null, CancellationToken.None);
        using var output = new StringWriter();
        await new AdviceService(_pipeline, failing, new ProtocolWriter(output), _log, (_, _) => Answer("never")).AskAsync(2);

        Assert.Equal("rules-missing", Status(Assert.Single(Messages())));
        Assert.Equal("rules-failed", Status(JsonDocument.Parse(output.ToString().Trim()).RootElement));
    }

    [Fact]
    public async Task With_no_scenario_yet_there_is_no_answer_and_it_says_so()
    {
        await LoadRules();

        await Service().AskAsync(1);

        var message = Assert.Single(Messages());
        Assert.Equal("no-scenario", Status(message));
        Assert.Contains("scenario", message.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_second_ask_while_one_is_being_worked_out_is_told_it_is_busy_at_once()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        using var entered = new SemaphoreSlim(0);
        using var release = new SemaphoreSlim(0);
        var service = Service((_, _) =>
        {
            entered.Release();
            release.Wait(TimeSpan.FromSeconds(10));
            return Answer("slow");
        });

        var first = service.AskAsync(1);
        Assert.True(await entered.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await service.AskAsync(2).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        release.Release();
        await first;

        var messages = Messages();
        Assert.Equal([(2, "busy"), (1, "answer")], messages.Select(message => (message.GetProperty("id").GetInt32(), Status(message))));
    }

    [Fact]
    public async Task After_an_answer_the_next_ask_is_worked_out_again()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var service = Service();

        await service.AskAsync(1);
        await service.AskAsync(2);

        Assert.Equal(["answer", "answer"], Messages().Select(Status));
    }

    private static readonly LivePlan Plan = new(
        AdviceMode.Selection,
        [new LivePlanSeat("KnightID", new LivePlay("Strike + Step", ["Strike top: Attack 3"], 3, 1, 0, 0, 0, 3, ""), true)],
        6.04,
        3,
        "Party plan.",
        false,
        1200);

    private AdviceService Planning(Func<CancellationToken, LivePlan?> followUp) =>
        new(_pipeline, _rules, new ProtocolWriter(_output), _log, (_, _) => Answer("fake"), _ => followUp);

    [Fact]
    public async Task A_plan_follows_the_answer_that_says_one_will()
    {
        await LoadRules();
        AScenarioIsUnderWay();

        await Planning(_ => Plan).AskAsync(5);

        var messages = Messages();
        Assert.Equal(["advice", "plan"], messages.Select(message => message.GetProperty("type").GetString()));
        Assert.True(messages[0].GetProperty("advice").GetProperty("planFollows").GetBoolean());
        Assert.Equal(5, messages[1].GetProperty("id").GetInt32());
        var plan = messages[1].GetProperty("plan");
        Assert.Equal(("selection", "Party plan.", 6.0), (plan.GetProperty("mode").GetString(), plan.GetProperty("summary").GetString(), plan.GetProperty("value").GetDouble()));
        var seat = Assert.Single(plan.GetProperty("characters").EnumerateArray().ToList());
        Assert.Equal(("KnightID", "Strike + Step", true), (seat.GetProperty("classId").GetString(), seat.GetProperty("title").GetString(), seat.GetProperty("changed").GetBoolean()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_plan_that_does_not_come_is_said_so_that_nothing_waits_for_it(bool fails)
    {
        await LoadRules();
        AScenarioIsUnderWay();

        await Planning(_ => fails ? throw new InvalidOperationException("secret detail") : null).AskAsync(6);

        var last = Messages()[^1];
        Assert.Equal(("plan", JsonValueKind.Null), (last.GetProperty("type").GetString(), last.GetProperty("plan").ValueKind));
        Assert.Equal(fails, _log.ToString().Contains("secret detail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Another_ask_while_a_plan_is_being_worked_out_is_answered_and_the_earlier_plan_is_dropped()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        using var planning = new SemaphoreSlim(0);
        var asked = 0;
        var service = Planning(cancel =>
        {
            // The first plan waits to be told it is no longer wanted; the second is there at once.
            if (Interlocked.Increment(ref asked) > 1)
                return Plan;
            planning.Release();
            cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            return Plan;
        });

        var first = service.AskAsync(1);
        Assert.True(await planning.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await service.AskAsync(2).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await first.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(
            [("advice", 1), ("advice", 2), ("plan", 2)],
            Messages().Select(message => (message.GetProperty("type").GetString()!, message.GetProperty("id").GetInt32())));
    }

    [Fact]
    public async Task An_advisor_that_throws_is_answered_with_a_failure_and_the_details_go_to_the_log()
    {
        await LoadRules();
        AScenarioIsUnderWay();
        var service = Service((_, _) => throw new InvalidOperationException("secret detail"));

        await service.AskAsync(9);
        await service.AskAsync(10);

        var messages = Messages();
        Assert.Equal(["failed", "failed"], messages.Select(Status));
        Assert.DoesNotContain("secret detail", messages[0].GetProperty("message").GetString());
        Assert.Contains("secret detail", _log.ToString());
    }
}
