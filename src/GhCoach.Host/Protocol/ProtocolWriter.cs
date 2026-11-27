using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GhCoach.Host.Protocol;

/// <summary>
/// The only writer to stdout. Several tasks send messages (hello, status, state, pong), so each message is written whole under a lock,
/// ends in a single <c>\n</c> whatever the writer's own newline is, and is flushed at once: the overlay reads one line per message.
/// </summary>
public sealed class ProtocolWriter(TextWriter output)
{
    private readonly object _gate = new();

    public void Write<T>(T message, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(typeInfo);
        var line = JsonSerializer.Serialize(message, typeInfo);
        lock (_gate)
        {
            output.Write(line);
            output.Write('\n');
            output.Flush();
        }
    }
}
