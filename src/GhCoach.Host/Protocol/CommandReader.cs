using System.Text.Json;

namespace GhCoach.Host.Protocol;

/// <summary>
/// Reads the overlay's commands from stdin, one JSON object per line: <c>ping</c> is answered with a <c>pong</c>, <c>ask</c> is handed on to
/// the advisor (its answer is an <c>advice</c> message, written later), and <c>shutdown</c> or the end of input ends the conversation. A line this version doesn't understand is skipped, never fatal, so a newer overlay can talk to an
/// older host.
/// </summary>
public static class CommandReader
{
    /// <summary>Returns when the overlay asks the host to stop, closes stdin, or <paramref name="cancellationToken"/> is cancelled.</summary>
    /// <param name="onAsk">Called with the id of each <c>ask</c> command, on the reading thread: it must return at once and answer in its own time. Without it an ask is skipped.</param>
    public static async Task ReadAsync(TextReader stdin, ProtocolWriter writer, CancellationToken cancellationToken, Action<int>? onAsk = null)
    {
        ArgumentNullException.ThrowIfNull(stdin);
        ArgumentNullException.ThrowIfNull(writer);
        // A console's blocked read can't be interrupted, so race it against the token instead of waiting for a line that may never come.
        var cancelled = new TaskCompletionSource();
        using var registration = cancellationToken.Register(() => cancelled.TrySetResult());
        try
        {
            while (true)
            {
                var read = stdin.ReadLineAsync(cancellationToken).AsTask();
                if (await Task.WhenAny(read, cancelled.Task) != read)
                {
                    _ = read.ContinueWith(static task => _ = task.Exception, TaskContinuationOptions.OnlyOnFaulted); // abandoned: never leave it unobserved
                    return;
                }
                if (await read is not { } line)
                    return;
                if (Handle(line, writer, onAsk))
                    return;
            }
        }
        catch (OperationCanceledException)
        {
            // The host is stopping: a normal end, not a failure.
        }
    }

    /// <returns>True when the overlay asked the host to stop.</returns>
    private static bool Handle(string line, ProtocolWriter writer, Action<int>? onAsk)
    {
        switch (Parse(line))
        {
            case { Type: "shutdown" }:
                return true;
            case { Type: "ping", Id: { } id }:
                writer.Write(new PongMessage(ProtocolVersion.Current, "pong", id), ProtocolJson.Default.PongMessage);
                return false;
            case { Type: "ask", Id: { } id } when onAsk is not null:
                Ask(onAsk, id);
                return false;
            default:
                return false;
        }
    }

    /// <summary>A handler that fails answers for itself; it must not end the conversation with the overlay.</summary>
    private static void Ask(Action<int> onAsk, int id)
    {
        try
        {
            onAsk(id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.Error.WriteLine($"The handler of ask {id} failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private sealed record Command(string Type, int? Id);

    /// <returns>The command, or null when the line isn't one this version understands.</returns>
    private static Command? Parse(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String)
                return null;
            int? id = root.TryGetProperty("id", out var idValue) && idValue.ValueKind == JsonValueKind.Number && idValue.TryGetInt32(out var number) ? number : null;
            return type.GetString() switch
            {
                "shutdown" => new Command("shutdown", null),
                "ping" when id is not null => new Command("ping", id),
                "ask" when id is not null => new Command("ask", id),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
