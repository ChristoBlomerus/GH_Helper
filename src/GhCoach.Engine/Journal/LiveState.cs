using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>A character's modifier deck as counts per card name (the order is never written, honest mode).</summary>
public sealed record LiveModifierDeck(ImmutableDictionary<string, int> Available, ImmutableDictionary<string, int> Discarded);

/// <param name="HandCount">Cards in hand: the list's length, or the count the plugin wrote when other players' cards are hidden.</param>
/// <param name="RoundCount">Cards played this round.</param>
/// <param name="ModifierDeck">The deck's contents; null when the plugin only wrote a count (co-op honest mode).</param>
/// <param name="ModifierDeckCount">Cards left in the deck to draw.</param>
/// <param name="ActiveCount">Cards on the board (persistent bonuses): in none of the piles above until the bonus ends. Zero for journals older than this field.</param>
/// <param name="ActiveLostCount">How many of those go to the lost pile when the bonus ends; the rest return to the discard pile.</param>
public sealed record LivePlayer(
    string ClassId,
    int Health,
    int MaxHealth,
    bool LongResting,
    int HandCount,
    int RoundCount,
    int DiscardCount,
    int LostCount,
    LiveModifierDeck? ModifierDeck,
    int ModifierDeckCount,
    int ActiveCount = 0,
    int ActiveLostCount = 0)
{
    public bool CardsHidden => ModifierDeck is null;

    /// <summary>The ability card IDs in hand; empty when the plugin only wrote a count (co-op honest mode).</summary>
    public ImmutableArray<int> HandCards { get; init; } = [];

    /// <summary>The ability card IDs chosen for this round and not yet played; empty when only a count was written.</summary>
    public ImmutableArray<int> RoundCards { get; init; } = [];

    /// <summary>The ability card IDs on the board (persistent bonuses, songs among them), credited to the player whose deck each belongs to; empty for a journal from before the field.</summary>
    public ImmutableArray<int> ActiveCards { get; init; } = [];
}

/// <param name="Faction"><c>enemy</c>, <c>ally</c>, <c>enemy2</c> or <c>neutral</c>.</param>
public sealed record LiveMonster(string Faction, string ClassId, int Health, int MaxHealth, bool Summon);

public sealed record LiveSummon(string ClassId, int Health, int MaxHealth);

/// <summary>The running scenario as the plugin's <c>live</c> line reports it: current mid-round, unlike the saved snapshot.</summary>
/// <param name="Elements">Element name (Fire, Ice, …) to column (<c>Inert</c>, <c>Waning</c>, <c>Strong</c>).</param>
public sealed record LiveState(
    int Round,
    string? Phase,
    ImmutableArray<LivePlayer> Players,
    ImmutableArray<LiveMonster> Monsters,
    ImmutableArray<LiveSummon> HeroSummons,
    ImmutableDictionary<string, string> Elements)
{
    /// <summary>Reads a live line. Missing or wrongly typed fields give defaults: a game patch must not take the overlay down.</summary>
    /// <exception cref="ArgumentException">The entry is not a live line.</exception>
    public static LiveState From(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));

        var root = live.Data;
        return new LiveState(
            live.Round,
            live.Phase,
            [.. Objects(root, "players").Select(ReadPlayer)],
            [.. Objects(root, "monsters").Select(monster => new LiveMonster(Text(monster, "faction"), Text(monster, "class"), Number(monster, "health"), Number(monster, "maxHealth"), Flag(monster, "summon")))],
            [.. Objects(root, "heroSummons").Select(summon => new LiveSummon(Text(summon, "class"), Number(summon, "health"), Number(summon, "maxHealth")))],
            ReadElements(root));
    }

    private static LivePlayer ReadPlayer(JsonElement player)
    {
        var deck = player.TryGetProperty("modifierDeck", out var deckElement) && deckElement.ValueKind == JsonValueKind.Object
            ? new LiveModifierDeck(Counts(deckElement, "available"), Counts(deckElement, "discarded"))
            : null;
        return new LivePlayer(
            Text(player, "class"),
            Number(player, "health"),
            Number(player, "maxHealth"),
            Flag(player, "longResting"),
            Size(player, "hand", "handCount"),
            Size(player, "round", "roundCount"),
            Size(player, "discard", null),
            Size(player, "lost", null),
            deck,
            deck is null ? Number(player, "modifierDeckCount") : deck.Available.Values.Sum(),
            Size(player, "active", null),
            Size(player, "activeLost", null))
        {
            HandCards = Ids(player, "hand"),
            RoundCards = Ids(player, "round"),
            ActiveCards = Ids(player, "active"),
        };
    }

    /// <summary>The whole numbers in a list of card IDs; anything else in it, or a field that isn't a list, gives none.</summary>
    private static ImmutableArray<int> Ids(JsonElement parent, string list)
    {
        if (!parent.TryGetProperty(list, out var items) || items.ValueKind != JsonValueKind.Array)
            return [];
        return [.. items.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out _))
            .Select(item => item.GetInt32())];
    }

    private static ImmutableDictionary<string, string> ReadElements(JsonElement root)
    {
        if (!root.TryGetProperty("elements", out var elements) || elements.ValueKind != JsonValueKind.Object)
            return ImmutableDictionary<string, string>.Empty;
        var result = ImmutableDictionary.CreateBuilder<string, string>();
        foreach (var pair in elements.EnumerateObject().Where(pair => pair.Value.ValueKind == JsonValueKind.String))
            result[pair.Name] = pair.Value.GetString()!; // a repeated name keeps the last value instead of throwing
        return result.ToImmutable();
    }

    private static ImmutableDictionary<string, int> Counts(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var counts) || counts.ValueKind != JsonValueKind.Object)
            return ImmutableDictionary<string, int>.Empty;
        var result = ImmutableDictionary.CreateBuilder<string, int>();
        foreach (var pair in counts.EnumerateObject().Where(pair => pair.Value.ValueKind == JsonValueKind.Number && pair.Value.TryGetInt32(out _)))
            result[pair.Name] = pair.Value.GetInt32(); // a repeated name keeps the last value instead of throwing
        return result.ToImmutable();
    }

    /// <summary>The length of the list when the cards are written, else the plugin's count field.</summary>
    private static int Size(JsonElement parent, string list, string? countField)
    {
        if (parent.TryGetProperty(list, out var items) && items.ValueKind == JsonValueKind.Array)
            return items.GetArrayLength();
        return countField is null ? 0 : Number(parent, countField);
    }

    private static IEnumerable<JsonElement> Objects(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object)
            : [];

    private static string Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static int Number(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

    private static bool Flag(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
