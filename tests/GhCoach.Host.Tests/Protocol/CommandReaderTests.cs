using GhCoach.Host.Protocol;

namespace GhCoach.Host.Tests.Protocol;

/// <summary>Reading the overlay's commands from stdin without ever hanging the host's shutdown.</summary>
public sealed class CommandReaderTests
{
    /// <summary>A console's stdin: a blocked read that ignores the cancellation token.</summary>
    private sealed class UninterruptibleReader : TextReader
    {
        public override ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken) => new(new TaskCompletionSource<string?>().Task);
    }

    [Fact]
    public async Task Returns_when_cancelled_even_though_the_blocked_read_cannot_be_interrupted()
    {
        using var cancellation = new CancellationTokenSource();
        var read = CommandReader.ReadAsync(new UninterruptibleReader(), new ProtocolWriter(TextWriter.Null), cancellation.Token);

        await cancellation.CancelAsync();

        await read.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Returns_at_once_when_the_token_is_already_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await CommandReader.ReadAsync(new UninterruptibleReader(), new ProtocolWriter(TextWriter.Null), cancellation.Token)
            .WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Answers_a_ping_and_stops_at_shutdown()
    {
        using var output = new StringWriter();

        await CommandReader.ReadAsync(
            new StringReader("{\"v\":1,\"type\":\"ping\",\"id\":5}\n{\"v\":1,\"type\":\"shutdown\"}\n{\"v\":1,\"type\":\"ping\",\"id\":6}\n"),
            new ProtocolWriter(output),
            TestContext.Current.CancellationToken);

        Assert.Equal("{\"v\":1,\"type\":\"pong\",\"id\":5}\n", output.ToString());
    }

    [Fact]
    public async Task Hands_an_ask_with_its_id_to_the_handler_and_keeps_reading()
    {
        var asked = new List<int>();

        await CommandReader.ReadAsync(
            new StringReader("{\"v\":1,\"type\":\"ask\",\"id\":7}\n{\"v\":1,\"type\":\"ask\"}\n{\"v\":1,\"type\":\"ask\",\"id\":8}\n{\"v\":1,\"type\":\"shutdown\"}\n{\"v\":1,\"type\":\"ask\",\"id\":9}\n"),
            new ProtocolWriter(TextWriter.Null),
            TestContext.Current.CancellationToken,
            asked.Add);

        Assert.Equal([7, 8], asked);
    }

    [Fact]
    public async Task An_ask_with_no_handler_is_skipped_like_any_line_the_host_does_not_understand()
    {
        using var output = new StringWriter();

        await CommandReader.ReadAsync(
            new StringReader("{\"v\":1,\"type\":\"ask\",\"id\":7}\n{\"v\":1,\"type\":\"ping\",\"id\":5}\n"),
            new ProtocolWriter(output),
            TestContext.Current.CancellationToken);

        Assert.Equal("{\"v\":1,\"type\":\"pong\",\"id\":5}\n", output.ToString());
    }

    [Fact]
    public async Task A_handler_that_throws_does_not_stop_the_conversation()
    {
        using var output = new StringWriter();

        await CommandReader.ReadAsync(
            new StringReader("{\"v\":1,\"type\":\"ask\",\"id\":7}\n{\"v\":1,\"type\":\"ping\",\"id\":5}\n"),
            new ProtocolWriter(output),
            TestContext.Current.CancellationToken,
            _ => throw new InvalidOperationException("the advisor is not ready"));

        Assert.Equal("{\"v\":1,\"type\":\"pong\",\"id\":5}\n", output.ToString());
    }

    [Fact]
    public async Task Rejects_missing_arguments()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => CommandReader.ReadAsync(null!, new ProtocolWriter(TextWriter.Null), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => CommandReader.ReadAsync(TextReader.Null, null!, CancellationToken.None));
    }
}
