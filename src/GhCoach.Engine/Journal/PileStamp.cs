using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>One character's discard and lost piles in a live line (their card ids).</summary>
public sealed record Piles(ImmutableArray<int> Discard, ImmutableArray<int> Lost)
{
    public bool SameAs(Piles other) => Discard.SequenceEqual(other.Discard) && Lost.SequenceEqual(other.Lost);
}

/// <summary>
/// Every character's discard and lost piles as of a live line, noted each time any of them changed (nothing before the first line is the starting
/// state). Both piles are face up on the table, so the plugin lists them for hidden characters too. It is how a recovery's cards are told: they
/// are the ones that left a pile around the event, which the event itself never names (docs/phase-4-play-plan.md §4o).
/// </summary>
/// <param name="EventCount">How many events the segment had when the line came, like <see cref="ActiveCardsStamp"/>.</param>
/// <param name="Round">The round of the line.</param>
public sealed record PileStamp(int EventCount, int Round, ImmutableDictionary<string, Piles> ByClass)
{
    /// <summary>The piles of every player in a live line; empty when the line lists none.</summary>
    public static ImmutableDictionary<string, Piles> PilesIn(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live || !live.Data.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            return ImmutableDictionary<string, Piles>.Empty;

        var byClass = ImmutableDictionary.CreateBuilder<string, Piles>(StringComparer.Ordinal);
        foreach (var player in players.EnumerateArray())
        {
            if (player.ValueKind != JsonValueKind.Object || !player.TryGetProperty("class", out var id) || id.GetString() is not { Length: > 0 } classId)
                continue;
            byClass[classId] = new Piles(Ids(player, "discard"), Ids(player, "lost"));
        }
        return byClass.ToImmutable();
    }

    private static ImmutableArray<int> Ids(JsonElement player, string name)
    {
        if (!player.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        return [.. list.EnumerateArray().Where(card => card.ValueKind == JsonValueKind.Number && card.TryGetInt32(out _)).Select(card => card.GetInt32())];
    }

    /// <summary>True when this stamp has the same piles for every character as <paramref name="other"/>.</summary>
    public bool SameAs(ImmutableDictionary<string, Piles> other) =>
        ByClass.Count == other.Count && ByClass.All(pair => other.TryGetValue(pair.Key, out var piles) && pair.Value.SameAs(piles));
}
