using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace GhCoach.Host.Tests;

/// <summary>The whole host without a process: its stdin and stdout are injected, and the journal is a real file in a temp folder.</summary>
public sealed class HostAppTests : IDisposable
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "ghcoach-hostapp-tests", Guid.NewGuid().ToString("N"));

    public HostAppTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---- helpers ----

    /// <summary>Stdin that stays open until told otherwise, so the host keeps running like a real one.</summary>
    private sealed class OpenStdin : TextReader
    {
        private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

        public void Send(string line) => _lines.Writer.TryWrite(line);

        public void Finish() => _lines.Writer.TryComplete();

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await _lines.Reader.ReadAsync(cancellationToken);
            }
            catch (ChannelClosedException)
            {
                return null;
            }
        }
    }

    /// <summary>A writer the test can read while the host is still writing to it.</summary>
    private sealed class SharedWriter : StringWriter
    {
        private readonly object _gate = new();

        public override void Write(char value)
        {
            lock (_gate)
                base.Write(value);
        }

        public override void Write(string? value)
        {
            lock (_gate)
                base.Write(value);
        }

        public string[] Lines()
        {
            lock (_gate)
                return base.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    private HostOptions Live(string? journalDirectory = null) =>
        new(HostMode.Live, journalDirectory ?? Path.Combine(_root, "journals"), null, false, 0, Path.Combine(_root, "no-export"), "campaign", Path.Combine(_root, "sessions"));

    private HostOptions Replay(string journal, bool instant = true) =>
        new(HostMode.Replay, null, journal, instant, 0, Path.Combine(_root, "no-export"), "campaign", Path.Combine(_root, "sessions"));

    private static async Task<(int ExitCode, JsonElement[] Messages)> RunToEnd(HostOptions options, string input, CancellationToken cancellationToken = default)
    {
        using var stdin = new StringReader(input);
        using var stdout = new SharedWriter();

        var exitCode = await HostApp.RunAsync(options, stdin, stdout, TextWriter.Null, TimeProvider.System, cancellationToken);

        return (exitCode, Parse(stdout.Lines()));
    }

    private static JsonElement[] Parse(IEnumerable<string> lines) => [.. lines.Select(line => JsonDocument.Parse(line).RootElement.Clone())];

    private static string[] Types(JsonElement[] messages) => [.. messages.Select(message => message.GetProperty("type").GetString()!)];

    private string WriteJournal(params string[] lines)
    {
        var path = Path.Combine(_root, "journals", "journal-20261119-100000-1.ndjson");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, lines, new UTF8Encoding(false));
        return path;
    }

    private static string Phase(string name, int round) => $"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{name}\",\"round\":{round},\"t\":1}}";

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for the host.");
            await Task.Delay(20);
        }
    }

    // ---- the conversation ----

    [Fact]
    public async Task Prints_hello_first_then_status_and_exits_cleanly_when_stdin_closes()
    {
        var (exitCode, messages) = await RunToEnd(Live(), input: "", TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Equal("hello", messages[0].GetProperty("type").GetString());
        Assert.Equal(1, messages[0].GetProperty("v").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(messages[0].GetProperty("host").GetString()));
        Assert.Equal("live", messages[0].GetProperty("mode").GetString());
        Assert.Contains("status", Types(messages));
    }

    [Fact]
    public async Task Reports_replay_mode_in_hello()
    {
        var journal = WriteJournal(Phase(Select, 1));

        var (_, messages) = await RunToEnd(Replay(journal, instant: false), input: "", TestContext.Current.CancellationToken);

        Assert.Equal("replay", messages[0].GetProperty("mode").GetString());
    }

    [Fact]
    public async Task Answers_a_ping_with_a_pong_carrying_the_same_id()
    {
        var (exitCode, messages) = await RunToEnd(Live(), "{\"v\":1,\"type\":\"ping\",\"id\":42}\n", TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        var pong = Assert.Single(messages, message => message.GetProperty("type").GetString() == "pong");
        Assert.Equal(42, pong.GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task Exits_on_shutdown_without_reading_further_commands()
    {
        var (exitCode, messages) = await RunToEnd(Live(), "{\"v\":1,\"type\":\"shutdown\"}\n{\"v\":1,\"type\":\"ping\",\"id\":1}\n", TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("pong", Types(messages)); // the ping after shutdown is never answered
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"v\":1}")]
    [InlineData("{\"v\":1,\"type\":\"unknown\"}")]
    [InlineData("{\"v\":1,\"type\":\"ping\"}")]
    [InlineData("")]
    public async Task Ignores_commands_it_does_not_understand_and_keeps_running(string badLine)
    {
        var (exitCode, messages) = await RunToEnd(Live(), badLine + "\n{\"v\":1,\"type\":\"ping\",\"id\":7}\n", TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Single(messages, message => message.GetProperty("type").GetString() == "pong");
    }

    [Fact]
    public async Task Stops_with_exit_code_zero_when_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var (exitCode, _) = await RunToEnd(Live(), input: "", cancellation.Token);

        Assert.Equal(0, exitCode);
    }

    // ---- live ----

    [Fact]
    public async Task Follows_a_live_journal_publishes_its_state_and_writes_the_scenario_file_on_shutdown()
    {
        var journal = WriteJournal(Phase(Select, 4), Phase("Action", 4));
        using var stdin = new OpenStdin();
        using var stdout = new SharedWriter();
        var run = HostApp.RunAsync(Live(), stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        await WaitForAsync(() => Types(Parse(stdout.Lines())).Contains("state"));
        stdin.Send("{\"v\":1,\"type\":\"shutdown\"}");

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        var state = Parse(stdout.Lines()).Last(message => message.GetProperty("type").GetString() == "state");
        Assert.Equal((1, 4, "Action"), (state.GetProperty("scenario").GetProperty("segment").GetInt32(), state.GetProperty("scenario").GetProperty("round").GetInt32(), state.GetProperty("scenario").GetProperty("phase").GetString()));
        Assert.True(File.Exists(Path.Combine(_root, "sessions", Path.GetFileNameWithoutExtension(journal) + "-s1.json")));
    }

    [Fact]
    public async Task Reports_a_missing_journal_folder_in_status_and_keeps_running()
    {
        using var stdin = new OpenStdin();
        using var stdout = new SharedWriter();
        var run = HostApp.RunAsync(Live(Path.Combine(_root, "not-there")), stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        await WaitForAsync(() => Parse(stdout.Lines()).Any(message => message.GetProperty("type").GetString() == "status" && message.GetProperty("error").ValueKind == JsonValueKind.Object));
        stdin.Finish();

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        var status = Parse(stdout.Lines()).Last(message => message.GetProperty("type").GetString() == "status");
        Assert.Equal("journal-folder-missing", status.GetProperty("error").GetProperty("code").GetString());
    }

    // ---- replay ----

    [Fact]
    public async Task Instant_replay_prints_the_final_state_writes_the_scenario_files_and_exits_without_waiting_for_stdin()
    {
        var journal = WriteJournal(Phase(Select, 5), Phase(Select, 6), "{\"v\":1,\"kind\":\"event\",\"data\":{\"$type\":\"SEventRound\",\"Round\":1}}");

        var (exitCode, messages) = await RunToEnd(Replay(journal), input: "", TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Equal(["hello", "state", "status"], Types(messages));
        Assert.Equal(2, messages[1].GetProperty("scenario").GetProperty("segment").GetInt32());
        Assert.Equal(3, messages[2].GetProperty("journal").GetProperty("lines").GetInt32());
        Assert.Equal(["journal-20261119-100000-1-s1.json", "journal-20261119-100000-1-s2.json"], Directory.EnumerateFiles(Path.Combine(_root, "sessions")).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Instant_replay_of_a_missing_file_reports_it_and_exits_with_a_failure_code()
    {
        var (exitCode, messages) = await RunToEnd(Replay(Path.Combine(_root, "missing.ndjson")), input: "", TestContext.Current.CancellationToken);

        Assert.Equal(1, exitCode);
        var status = messages.Last();
        Assert.Equal("status", status.GetProperty("type").GetString());
        Assert.Equal("replay-file-unreadable", status.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_paced_replay_stays_up_after_the_file_ends_until_stdin_closes()
    {
        var journal = WriteJournal(Phase(Select, 2), Phase("Action", 2));
        using var stdin = new OpenStdin();
        using var stdout = new SharedWriter();
        var run = HostApp.RunAsync(Replay(journal, instant: false), stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        await WaitForAsync(() => Parse(stdout.Lines()).Any(message => message.GetProperty("type").GetString() == "state" && message.GetProperty("scenario").GetProperty("phase").GetString() == "Action"));
        Assert.False(run.IsCompleted);
        stdin.Send("{\"v\":1,\"type\":\"ping\",\"id\":3}");
        await WaitForAsync(() => Types(Parse(stdout.Lines())).Contains("pong"));
        stdin.Finish();

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_paced_replay_writes_the_last_scenario_file_when_the_file_ends_without_waiting_for_shutdown()
    {
        var journal = WriteJournal(Phase(Select, 2), Phase("Action", 2));
        using var stdin = new OpenStdin();
        using var stdout = new SharedWriter();
        var run = HostApp.RunAsync(Replay(journal, instant: false), stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        await WaitForAsync(() => File.Exists(Path.Combine(_root, "sessions", Path.GetFileNameWithoutExtension(journal) + "-s1.json")));
        Assert.False(run.IsCompleted);
        stdin.Finish();
        await run.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_paced_replay_of_a_missing_file_reports_it_in_status_and_keeps_running()
    {
        using var stdin = new OpenStdin();
        using var stdout = new SharedWriter();
        var run = HostApp.RunAsync(Replay(Path.Combine(_root, "missing.ndjson"), instant: false), stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        await WaitForAsync(() => Parse(stdout.Lines()).Any(message => message.GetProperty("type").GetString() == "status" && message.GetProperty("error").ValueKind == JsonValueKind.Object));
        Assert.False(run.IsCompleted);
        stdin.Finish();

        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
        var status = Parse(stdout.Lines()).Last(message => message.GetProperty("type").GetString() == "status");
        Assert.Equal("replay-file-missing", status.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Rejects_missing_arguments()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => HostApp.RunAsync(null!, TextReader.Null, TextWriter.Null, TextWriter.Null, TimeProvider.System, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => HostApp.RunAsync(Live(), null!, TextWriter.Null, TextWriter.Null, TimeProvider.System, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => HostApp.RunAsync(Live(), TextReader.Null, null!, TextWriter.Null, TimeProvider.System, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => HostApp.RunAsync(Live(), TextReader.Null, TextWriter.Null, null!, TimeProvider.System, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => HostApp.RunAsync(Live(), TextReader.Null, TextWriter.Null, TextWriter.Null, null!, CancellationToken.None));
    }
}
