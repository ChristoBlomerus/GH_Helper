using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>
/// The ability cards on the board (the active area, where a persistent card stays while its bonus lasts) from one point on in a scenario.
/// Taken from the live lines, which list them per player; the events only show a card being played, never a persistent bonus ending.
/// </summary>
/// <param name="EventCount">How many of the scenario's events had happened before this was seen: it holds from the event at this index on.</param>
/// <param name="Cards">Every player's active card IDs together; who owns each is in the rules.</param>
public sealed record ActiveCardsStamp(int EventCount, ImmutableHashSet<int> Cards)
{
    /// <summary>The active cards of every player in a live line; empty when the line lists none.</summary>
    public static ImmutableHashSet<int> CardsIn(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live || !live.Data.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array)
            return [];

        var cards = ImmutableHashSet.CreateBuilder<int>();
        foreach (var player in players.EnumerateArray())
        {
            if (player.ValueKind != JsonValueKind.Object || !player.TryGetProperty("active", out var active) || active.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var card in active.EnumerateArray())
            {
                if (card.ValueKind == JsonValueKind.Number && card.TryGetInt32(out var id))
                    cards.Add(id);
            }
        }
        return cards.ToImmutable();
    }
}
