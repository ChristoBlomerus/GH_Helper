using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

public enum JournalKind
{
    Start,
    Phase,
    Event,

    /// <summary>The saved scenario state: exact at round start, stale in between. Only its round and the scenario level are kept.</summary>
    Snapshot,

    /// <summary>The running actors, current mid-round. The whole line is kept in <see cref="JournalEvent.Data"/>.</summary>
    Live,

    /// <summary>The revealed board (hexes, doors, traps, terrain), written when it changes. The whole line is kept in <see cref="JournalEvent.Data"/>.</summary>
    Map,

    /// <summary>How the scenario ended, <c>win</c> or <c>lose</c>, written once by the plugin. The whole line is kept in <see cref="JournalEvent.Data"/>.</summary>
    Result,

    /// <summary>
    /// Which campaign and scenario the lines after it belong to (plugin 0.4.0), written once per scenario. The whole line is kept in
    /// <see cref="JournalEvent.Data"/>; <see cref="ScenarioKey"/> reads it.
    /// </summary>
    Scenario,
}

/// <summary>One line of the plugin's journal. Pure data: no file access.</summary>
/// <param name="Type">The game's event type, e.g. <c>SEventActorDamaged</c>; null for every other kind.</param>
/// <param name="Phase">The phase name of a phase, snapshot or live line.</param>
/// <param name="Round">The round the line belongs to; -1 when the plugin didn't know it.</param>
/// <param name="Data">An event's own data object, or the whole body of a live line; empty for the other kinds.</param>
/// <param name="Time">When the plugin wrote the line, in Unix milliseconds; null on journals written before the plugin stamped lines.</param>
public sealed record JournalEvent(JournalKind Kind, string? Type, string? Phase, int Round, JsonElement Data, long? Time = null)
{
    /// <summary>The scenario level a snapshot line says; null on every other line, and when it doesn't say one.</summary>
    public int? ScenarioLevel { get; init; }

    /// <summary>A text field of the event; null when missing or not text.</summary>
    public string? Str(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>A whole-number field of the event; 0 when missing, not a number, or not a whole number that fits.</summary>
    public int Int(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

    /// <summary>Whether the event carries the field at all, which <see cref="Int"/> and <see cref="Bool"/> can't tell from a zero or false.</summary>
    public bool Has(string name) => Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out _);

    public bool Bool(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    /// <summary>A hex written as <c>[x,y]</c>, such as a move's start and end (plugin 0.4.0); null when the field is missing or not a pair of whole numbers.</summary>
    public (int X, int Y)? Hex(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) ? HexOf(value) : null;

    /// <summary>The text items of a list field, such as an actor's condition names (plugin 0.4.0); empty when it is missing or not a list, and an item that isn't text is skipped.</summary>
    public IReadOnlyList<string> Strings(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
            : [];

    /// <summary>
    /// The figures a push or pull moved, each written as <c>[distance,[fromX,fromY],[toX,toY]]</c> (plugin 0.4.0); empty when the field is
    /// missing or not a list, and an item of another shape is skipped. A hex the plugin couldn't read is null.
    /// </summary>
    public IReadOnlyList<PushedFigure> Pushes(string name) =>
        Data.ValueKind == JsonValueKind.Object && Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? [.. value.EnumerateArray().Select(PushOf).OfType<PushedFigure>()]
            : [];

    private static (int X, int Y)? HexOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2
            && value[0].ValueKind == JsonValueKind.Number && value[0].TryGetInt32(out var x)
            && value[1].ValueKind == JsonValueKind.Number && value[1].TryGetInt32(out var y)
            ? (x, y)
            : null;

    private static PushedFigure? PushOf(JsonElement item) =>
        item.ValueKind == JsonValueKind.Array && item.GetArrayLength() == 3
            && item[0].ValueKind == JsonValueKind.Number && item[0].TryGetInt32(out var distance)
            ? new PushedFigure(distance, HexOf(item[1]), HexOf(item[2]))
            : null;
}

/// <summary>One figure moved by a push or pull: how far, and from and to which hex (null when the plugin couldn't read it).</summary>
public sealed record PushedFigure(int Distance, (int X, int Y)? From, (int X, int Y)? To);

/// <param name="BadLines">1-based numbers of the lines that weren't valid journal entries (blank lines don't count).</param>
public sealed record JournalReadResult(ImmutableArray<JournalEvent> Events, ImmutableArray<int> BadLines);

/// <summary>Reads the NDJSON journal written by the game plugin (<c>src/GhCoach.Bridge</c>).</summary>
public static class JournalReader
{
    /// <summary>Reads every line; a damaged line (for example one cut off by a crash) is reported and skipped, never fatal.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="lines"/> is null.</exception>
    public static JournalReadResult Read(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var events = ImmutableArray.CreateBuilder<JournalEvent>();
        var bad = ImmutableArray.CreateBuilder<int>();
        var number = 0;
        foreach (var line in lines)
        {
            number++;
            if (!TryParseLine(line, out var entry))
                bad.Add(number);
            else if (entry is not null)
                events.Add(entry);
        }
        return new JournalReadResult(events.ToImmutable(), bad.ToImmutable());
    }

    /// <summary>
    /// Parses one journal line, for readers that follow a file as it grows.
    /// </summary>
    /// <param name="entry">The entry; null for a blank line or a kind this version doesn't know.</param>
    /// <returns>False when the line is damaged (for example cut off by a crash); true otherwise, including when there is nothing to read.</returns>
    public static bool TryParseLine(string? line, out JournalEvent? entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(line))
            return true;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "kind") is not { } kind)
                return false;
            var time = Time(root);
            switch (kind)
            {
                case "start":
                    entry = new JournalEvent(JournalKind.Start, null, null, -1, default, time);
                    return true;
                case "phase":
                    entry = new JournalEvent(JournalKind.Phase, null, Text(root, "phase"), Number(root, "round"), default, time);
                    return true;
                case "snapshot":
                    entry = new JournalEvent(JournalKind.Snapshot, null, Text(root, "phase"), Number(root, "round"), default, time)
                    {
                        ScenarioLevel = Number(root, "level") is >= 0 and var level ? level : null,
                    };
                    return true;
                case "live":
                    entry = new JournalEvent(JournalKind.Live, null, Text(root, "phase"), Number(root, "round"), root.Clone(), time);
                    return true;
                case "map":
                    entry = new JournalEvent(JournalKind.Map, null, null, Number(root, "round"), root.Clone(), time);
                    return true;
                case "result":
                    entry = new JournalEvent(JournalKind.Result, null, null, Number(root, "round"), root.Clone(), time);
                    return true;
                case "scenario":
                    entry = new JournalEvent(JournalKind.Scenario, null, null, -1, root.Clone(), time);
                    return true;
                case "event":
                    if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                        return false;
                    entry = new JournalEvent(JournalKind.Event, Text(data, "$type"), null, Number(data, "Round"), data.Clone(), time);
                    return true;
                default:
                    return true;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    private static long? Time(JsonElement root) =>
        root.TryGetProperty("t", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var millis) ? millis : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : -1;
}
