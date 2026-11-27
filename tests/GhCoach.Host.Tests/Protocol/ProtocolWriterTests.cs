using System.Text.Json;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.Tests.Protocol;

/// <summary>The single stdout writer: whole lines, ending in <c>\n</c>, never interleaved (docs/phase-1-plan.md §3.1).</summary>
public sealed class ProtocolWriterTests
{
    [Fact]
    public void Writes_one_json_line_ending_in_a_plain_newline_whatever_the_writers_newline_is()
    {
        using var output = new StringWriter { NewLine = "\r\n" };

        new ProtocolWriter(output).Write(new PongMessage(1, "pong", 7), ProtocolJson.Default.PongMessage);

        Assert.Equal("{\"v\":1,\"type\":\"pong\",\"id\":7}\n", output.ToString());
    }

    [Fact]
    public void Flushes_every_message()
    {
        var output = new FlushCounter();

        var writer = new ProtocolWriter(output);
        writer.Write(new PongMessage(1, "pong", 1), ProtocolJson.Default.PongMessage);
        writer.Write(new PongMessage(1, "pong", 2), ProtocolJson.Default.PongMessage);

        Assert.Equal(2, output.Flushes);
    }

    [Fact]
    public async Task Keeps_messages_whole_when_many_tasks_write_at_once()
    {
        using var output = new StringWriter();
        var writer = new ProtocolWriter(output);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(task => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
                writer.Write(new PongMessage(1, "pong", task * 1000 + i), ProtocolJson.Default.PongMessage);
        }, TestContext.Current.CancellationToken)));

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(1600, lines.Length);
        Assert.All(lines, line => Assert.Equal("pong", JsonDocument.Parse(line).RootElement.GetProperty("type").GetString()));
    }

    [Fact]
    public void Rejects_missing_arguments()
    {
        var writer = new ProtocolWriter(new StringWriter());

        Assert.Throws<ArgumentNullException>(() => writer.Write<PongMessage>(null!, ProtocolJson.Default.PongMessage));
        Assert.Throws<ArgumentNullException>(() => writer.Write(new PongMessage(1, "pong", 1), null!));
    }

    private sealed class FlushCounter : StringWriter
    {
        public int Flushes { get; private set; }

        public override void Flush()
        {
            Flushes++;
            base.Flush();
        }
    }
}
