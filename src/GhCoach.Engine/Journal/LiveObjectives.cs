using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>
/// One objective of the scenario as the plugin wrote it into a <c>live</c> line (docs/phase-2-m5-plan.md §3.1). Only objectives the game's
/// panel shows are there. A kill objective carries a <see cref="Fraction"/> and never counts: how many monsters there are in all is not public.
/// </summary>
/// <param name="Type">The game's objective type, e.g. <c>KillAllEnemies</c>, <c>ReachRound</c>, <c>LootX</c>.</param>
/// <param name="IsWin">A win objective; otherwise a lose objective.</param>
/// <param name="Fraction">The share of enemies killed, 0 to 1; null when the game hadn't counted or the type has none.</param>
/// <param name="ReachRound">The round a ReachRound objective is reached on (counted from activation when <paramref name="CountFromActivation"/>).</param>
/// <param name="Current">How far a loot, destroy or kill-count objective has got.</param>
/// <param name="Target">How far it has to get for this party's size.</param>
public sealed record LiveObjective(
    string Type,
    bool IsWin,
    bool Complete,
    bool Unable,
    bool Optional,
    bool EnoughToWinAlone,
    bool WinsDespiteExhaustion,
    double? Fraction,
    int? ReachRound,
    bool CountFromActivation,
    int? RoundActivatedOn,
    int? Current,
    int? Target)
{
    /// <summary>
    /// The goal hexes of a reach-position objective (<c>ActorReachPosition</c>, <c>AnyActorReachPosition</c>), as tile <c>[x, y]</c>: only
    /// those on revealed tiles, so a goal in a room not opened yet is missing. Empty for every other type, and on older journals.
    /// </summary>
    public ImmutableArray<(int X, int Y)> Positions { get; init; } = [];
}

/// <summary>Reads the <c>objectives</c> of a <c>live</c> line.</summary>
public static class LiveObjectives
{
    /// <returns>
    /// The objectives the line lists, win ones first; empty when it lists none. Null when the line has no usable <c>objectives</c> field at
    /// all (a journal written before the plugin sent them): "not known", which is not the same as none.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="live"/> isn't a live line.</exception>
    public static IReadOnlyList<LiveObjective>? From(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));
        if (live.Data.ValueKind != JsonValueKind.Object
            || !live.Data.TryGetProperty("objectives", out var list)
            || list.ValueKind != JsonValueKind.Array)
            return null;

        var objectives = ImmutableArray.CreateBuilder<LiveObjective>();
        foreach (var item in list.EnumerateArray())
        {
            if (Read(item) is { } objective)
                objectives.Add(objective);
        }
        return objectives.ToImmutable();
    }

    private static LiveObjective? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || Text(item, "type") is not { Length: > 0 } type)
            return null;
        var isWin = Text(item, "result") switch { "win" => true, "lose" => false, _ => (bool?)null };
        if (isWin is null)
            return null;

        return new LiveObjective(
            type,
            isWin.Value,
            Flag(item, "complete"),
            Flag(item, "unable"),
            Flag(item, "optional"),
            Flag(item, "enoughToWinAlone"),
            Flag(item, "winsDespiteExhaustion"),
            Real(item, "fraction"),
            Whole(item, "reachRound"),
            Flag(item, "countFromActivation"),
            Whole(item, "roundActivatedOn"),
            Whole(item, "current"),
            Whole(item, "target"))
        {
            Positions = Hexes(item, "positions"),
        };
    }

    /// <summary>A list of <c>[x, y]</c>; an entry that is not two whole numbers is skipped.</summary>
    private static ImmutableArray<(int X, int Y)> Hexes(JsonElement element, string name)
    {
        var hexes = ImmutableArray.CreateBuilder<(int X, int Y)>();
        if (!element.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            return hexes.ToImmutable();
        foreach (var hex in list.EnumerateArray())
        {
            if (hex.ValueKind == JsonValueKind.Array && hex.GetArrayLength() >= 2
                && hex[0].ValueKind == JsonValueKind.Number && hex[0].TryGetInt32(out var x)
                && hex[1].ValueKind == JsonValueKind.Number && hex[1].TryGetInt32(out var y))
                hexes.Add((x, y));
        }
        return hexes.ToImmutable();
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static int? Whole(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static double? Real(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) ? number : null;
}
