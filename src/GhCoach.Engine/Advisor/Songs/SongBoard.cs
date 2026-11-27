using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Songs;

/// <summary>A song up on the board, and the character who sang it: a song covers whom it does judged from her.</summary>
/// <param name="Singer">The class id of the character who sang it.</param>
public sealed record BoardSong(string Singer, Song Song);

/// <summary>
/// The songs on the board at one moment of a question (docs/phase-3-plan.md §3g): every character's, since they lower what the monsters do
/// to everyone, and how many songs a character may have up. A play that sings gives a new board and leaves this one as it was; the songs the
/// question started with are kept, to say what the turn changed.
/// </summary>
public sealed class SongBoard
{
    /// <summary>Every character has one slot; each <c>AddSong</c> card on the board gives one more.</summary>
    private const int SlotEveryoneHas = 1;

    private static readonly Lazy<ImmutableDictionary<string, double>> NoRatios = new(ImmutableDictionary<string, double>.Empty);

    private readonly ImmutableDictionary<string, int> _slots;
    private readonly ImmutableDictionary<string, int> _startSlots;
    private readonly Lazy<ImmutableDictionary<string, double>> _ratios;

    private SongBoard(
        ImmutableArray<BoardSong> started,
        ImmutableArray<BoardSong> up,
        ImmutableDictionary<string, int> slots,
        ImmutableDictionary<string, int> startSlots,
        Lazy<ImmutableDictionary<string, double>> ratios,
        IReadOnlyDictionary<string, string> owners)
    {
        Started = started;
        Up = up;
        _slots = slots;
        _startSlots = startSlots;
        _ratios = ratios;
        SummonOwners = owners;
    }

    /// <summary>No songs on the board: what a board has when nothing says otherwise.</summary>
    public static SongBoard None { get; } = new([], [], ImmutableDictionary<string, int>.Empty, ImmutableDictionary<string, int>.Empty, NoRatios, ImmutableDictionary<string, string>.Empty);

    /// <summary>The songs up when the question was asked.</summary>
    public ImmutableArray<BoardSong> Started { get; }

    /// <summary>The songs up now: those of the board the question started with, as the plays so far changed them.</summary>
    public ImmutableArray<BoardSong> Up { get; }

    /// <summary>Hero summon class id to the class id of the character who owns it, which says whose turn a summon plays in.</summary>
    public IReadOnlyDictionary<string, string> SummonOwners { get; }

    /// <summary>Nothing was up when the question was asked and nothing is now: there is no song to price.</summary>
    public bool IsEmpty => Started.IsEmpty && Up.IsEmpty;

    /// <summary>
    /// How much less each party class takes than the monsters would do to it, with every enemy muddled: the damage with them muddled over the
    /// damage without, by class id, never above 1. A class it does not name is as it was. Worked out when a disadvantage song first needs it.
    /// </summary>
    public ImmutableDictionary<string, double> Ratios => _ratios.Value;

    /// <summary>The songs on the board, for the question about this board: songs up, how many a character may have, and the muddled ratios.</summary>
    /// <param name="slots">The most songs each character may have up, by class id; a character not named has one.</param>
    /// <param name="ratios">The damage with the enemies muddled over the damage without, by class id, when it is wanted; none when left out.</param>
    public static SongBoard Of(
        IEnumerable<BoardSong> up,
        IReadOnlyDictionary<string, int>? slots = null,
        Func<ImmutableDictionary<string, double>>? ratios = null,
        IReadOnlyDictionary<string, string>? summonOwners = null)
    {
        ArgumentNullException.ThrowIfNull(up);
        var songs = up.ToImmutableArray();
        var given = slots?.ToImmutableDictionary() ?? ImmutableDictionary<string, int>.Empty;
        return new SongBoard(
            songs,
            songs,
            given,
            given,
            ratios is null ? NoRatios : new Lazy<ImmutableDictionary<string, double>>(ratios),
            summonOwners ?? ImmutableDictionary<string, string>.Empty);
    }

    /// <summary>
    /// The songs on the board a live line shows: each character's cards that are on the board (<see cref="LivePlayer.ActiveCards"/>) that are
    /// songs, and a slot for each <c>AddSong</c> among them. A card the line lists twice is one song.
    /// </summary>
    /// <param name="ratios">The damage with the enemies muddled over the damage without, when a disadvantage song needs it.</param>
    public static SongBoard From(
        RulesDatabase rules,
        IEnumerable<LivePlayer> players,
        IReadOnlyDictionary<string, string>? summonOwners = null,
        Func<ImmutableDictionary<string, double>>? ratios = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(players);

        var up = new List<BoardSong>();
        var slots = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var player in players)
        {
            var given = 0;
            foreach (var id in player.ActiveCards.Distinct())
            {
                if (!rules.AbilityCards.TryGetValue(id, out var card))
                    continue;
                if (SongReader.Of(card) is { } song)
                    up.Add(new BoardSong(player.ClassId, song));
                given += SongReader.SlotsGiven(card);
            }
            slots[player.ClassId] = SlotEveryoneHas + given;
        }
        return Of(up, slots, ratios, summonOwners);
    }

    /// <summary>
    /// What the songs up add to the moves and ranged attacks of the figure of this class: a figure on the singer's side, her summons among
    /// them, gets what a song gives her allies; she gets only what a song gives herself.
    /// </summary>
    public SongBonus BonusFor(string classId)
    {
        var covering = Up.Where(up => up.Song.Covers.HasFlag(up.Singer == classId ? SongCover.Self : SongCover.Allies)).ToList();
        return new SongBonus(covering.Sum(up => up.Song.MoveBonus), covering.Sum(up => up.Song.RangeBonus));
    }

    /// <summary>How many songs the character may have up at once.</summary>
    public int SlotsOf(string singer) => _slots.TryGetValue(singer, out var slots) ? slots : SlotEveryoneHas;

    /// <summary>How many songs the character could have up when the question started, before any slot the plays so far took.</summary>
    public int SlotsAtStart(string singer) => _startSlots.TryGetValue(singer, out var slots) ? slots : SlotEveryoneHas;

    /// <summary>The songs the character has up, which are the ones a song of hers may replace.</summary>
    public ImmutableArray<BoardSong> OwnedBy(string singer) => [.. Up.Where(song => song.Singer == singer)];

    /// <summary>Whether the song on this card is up. A card the board does not name (id 0) is never up.</summary>
    public bool IsUp(int cardId) => cardId != 0 && Up.Any(song => song.Song.CardId == cardId);

    /// <summary>
    /// The songs a new song of the character's may take the place of: none while she has a slot free (it takes the free one), otherwise
    /// each she has up, since the player picks and the advice finds the one that is worth least to lose.
    /// </summary>
    public ImmutableArray<BoardSong> Replaceable(string singer)
    {
        var mine = OwnedBy(singer);
        return mine.Length < SlotsOf(singer) ? [] : mine;
    }

    /// <summary>The board after the character sings <paramref name="song"/>, in the place of the one on card <paramref name="replaces"/> (none when 0).</summary>
    public SongBoard Sung(string singer, Song song, int replaces)
    {
        ArgumentNullException.ThrowIfNull(song);
        var up = Up.Where(known => replaces == 0 || known.Song.CardId != replaces).Append(new BoardSong(singer, song));
        return new SongBoard(Started, [.. up], _slots, _startSlots, _ratios, SummonOwners);
    }

    /// <summary>The board after the character takes <paramref name="slots"/> more song slots (an <c>AddSong</c> played).</summary>
    public SongBoard WithSlots(string singer, int slots) =>
        slots <= 0 ? this : new SongBoard(Started, Up, _slots.SetItem(singer, SlotsOf(singer) + slots), _startSlots, _ratios, SummonOwners);

    /// <summary>Whether the plays so far changed which songs are up (a song sung, or one replaced).</summary>
    internal bool HasChanged =>
        Up.Length != Started.Length
        || Up.Any(song => !Started.Any(known => known.Singer == song.Singer && known.Song.CardId == song.Song.CardId));

    /// <summary>This board as the question started: the songs that were up then are the ones up now, for pricing what the plays changed.</summary>
    internal SongBoard AtStart() => new(Started, Started, _startSlots, _startSlots, _ratios, SummonOwners);

    /// <summary>The board after a play: this one, unchanged, when the play sings nothing and takes no slot.</summary>
    internal SongBoard After(PlayValue value, string singer)
    {
        var next = value.Sung is { } song ? Sung(singer, song, value.Replaced) : this;
        return next.WithSlots(singer, value.SlotsAdded);
    }

    /// <summary>What tells one set of songs from another, for a search that caches by board.</summary>
    internal string Key() => string.Join(',', Up.Select(song => $"{song.Singer}:{song.Song.CardId}").Order(StringComparer.Ordinal)) + "/" + string.Join(',', _slots.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value}"));
}
