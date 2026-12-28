using System.Collections.Immutable;
using System.Text.Json;

namespace GhCoach.Engine.Journal;

/// <summary>A character's modifier deck as counts per card name (the order is never written, honest mode).</summary>
public sealed record LiveModifierDeck(ImmutableDictionary<string, int> Available, ImmutableDictionary<string, int> Discarded);

/// <summary>
/// An item a character carries: its card ID and the state the game has it in (<c>Equipped</c>, <c>Useable</c>, <c>Selected</c>, <c>Locked</c>,
/// <c>Consumed</c>, <c>Spent</c> or <c>Active</c>).
/// </summary>
public sealed record LiveItem(int Id, string State);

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

    /// <summary>The ability card IDs in the discard pile, which a rest brings back. Face up on the table, so written for every character, hidden or not.</summary>
    public ImmutableArray<int> DiscardCards { get; init; } = [];

    /// <summary>The ability card IDs on the board (persistent bonuses, songs among them), credited to the player whose deck each belongs to; empty for a journal from before the field.</summary>
    public ImmutableArray<int> ActiveCards { get; init; } = [];

    /// <summary>The ability card IDs in the lost pile. Face up on the table, so written for every character, hidden or not.</summary>
    public ImmutableArray<int> LostCards { get; init; } = [];

    /// <summary>The items carried, in the game's slot order; empty when there are none, null on a line from before the plugin wrote them.</summary>
    public ImmutableArray<LiveItem>? Items { get; init; }

    /// <summary>Whether the character has short rested this round; null when the line doesn't say.</summary>
    public bool? ShortRested { get; init; }

    /// <summary>
    /// The initiative of a character whose cards are hidden, written once the cards are revealed; null when its cards are listed, before the
    /// reveal, and on older lines.
    /// </summary>
    public int? Initiative { get; init; }

    /// <summary>
    /// Whether the character is one of yours (plugin 0.4.0), whether or not its cards are listed: offline every character, online the ones you
    /// control. Null on a line from before the field.
    /// </summary>
    public bool? Yours { get; init; }

    /// <summary>
    /// Whether the character is yours for the advice. Once allies' cards can be listed (<see cref="LiveState.Sharing"/> is <c>all</c>),
    /// "listed" no longer means "yours", so a line that says is believed; an older line only has the cards to go by.
    /// </summary>
    public bool IsMine => Yours ?? !CardsHidden;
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
    /// <summary>
    /// Whose cards the plugin listed (0.4.0): <c>yours</c>, <c>all</c> or <c>none</c>; null on a line from before the field, and for a word
    /// that is none of them.
    /// </summary>
    public string? Sharing { get; init; }

    /// <summary>Every character's cards are listed, because you chose to share them (<c>all</c>).</summary>
    public bool AllHandsShared => Sharing == "all";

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
            ReadElements(root))
        {
            Sharing = ReadSharing(root),
        };
    }

    /// <summary>
    /// Only the element columns of a live line, for a caller that looks at them for many lines and needs nothing else: <see cref="From"/> reads
    /// every player's cards and every monster as well, which costs far more than the few elements.
    /// </summary>
    public static ImmutableDictionary<string, string> ElementsOf(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));
        return ReadElements(live.Data);
    }

    /// <summary>Whether any monster that fights the party (faction <c>enemy</c> or <c>enemy2</c>) still has health on the line.</summary>
    public static bool HostileMonsterAlive(JournalEvent live)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (live.Kind != JournalKind.Live)
            throw new ArgumentException("Not a live line.", nameof(live));
        return Objects(live.Data, "monsters").Any(monster => Text(monster, "faction") is "enemy" or "enemy2" && Number(monster, "health") > 0);
    }

    /// <summary>The mode the line names; null when it names none or a word that is not one of the three.</summary>
    private static string? ReadSharing(JsonElement root)
    {
        var text = Text(root, "sharing");
        return text is "yours" or "all" or "none" ? text : null;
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
            DiscardCards = Ids(player, "discard"),
            ActiveCards = Ids(player, "active"),
            LostCards = Ids(player, "lost"),
            Items = ReadItems(player),
            ShortRested = OptionalFlag(player, "shortRested"),
            Yours = OptionalFlag(player, "yours"),
            Initiative = player.TryGetProperty("initiative", out var initiative) && initiative.ValueKind == JsonValueKind.Number && initiative.TryGetInt32(out var value) ? value : null,
        };
    }

    /// <summary>The <c>[card ID, state]</c> pairs of <c>items</c>, skipping an entry of the wrong shape; null when there is no list.</summary>
    private static ImmutableArray<LiveItem>? ReadItems(JsonElement player)
    {
        if (!player.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;
        ImmutableArray<LiveItem> read =
        [
            .. items.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Array && item.GetArrayLength() >= 2
                    && item[0].ValueKind == JsonValueKind.Number && item[0].TryGetInt32(out _) && item[1].ValueKind == JsonValueKind.String)
                .Select(item => new LiveItem(item[0].GetInt32(), item[1].GetString()!)),
        ];
        return read;
    }

    private static bool? OptionalFlag(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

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
