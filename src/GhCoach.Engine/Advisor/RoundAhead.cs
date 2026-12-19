using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the round after this one holds for a question (docs/phase-3-plan.md §3g, Step 2). The monsters' reply for next round is made once,
/// on the board as it stands and with every monster acting, and a turn is worth what it does against that reply:
/// <list type="bullet">
/// <item>the damage a monster it kills would have done, counted for the chance it killed it;</item>
/// <item>what the songs it leaves up take off, deal and heal, less what the songs it replaced would have (a song stays until it is replaced);</item>
/// <item>the song slot it takes, when the slot saves a song she holds from being lost.</item>
/// </list>
/// Where the party stands next round, and what the monsters do about it, is not weighed: the reply is for the board as it is now.
/// </summary>
internal sealed class RoundAhead
{
    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;
    private static readonly ImmutableDictionary<string, double> NoRatios = ImmutableDictionary<string, double>.Empty;

    private readonly Lazy<MonsterReply>? _reply;

    /// <summary>What the monsters do next round on any board, for a forecast to be made again without a summon (docs/phase-3-plan.md §3k).</summary>
    private readonly Func<LiveBoard, MonsterReply>? _replyOn;

    private readonly Lazy<Coming>? _before;
    private readonly Lazy<ImmutableDictionary<string, double>>? _ratios;

    // Next round's reply with conditions on monsters that have had their turn, by what is on them; pairs on several threads share it.
    private readonly ConcurrentDictionary<string, Coming> _conditioned = new(StringComparer.Ordinal);

    // A state never changes, so what is left after it doesn't either; an entry goes with its state. Pairs on several threads share it.
    private readonly ConditionalWeakTable<TurnState, Coming> _nextAfter = [];

    /// <summary>The board the question was asked about, which says who was poisoned then.</summary>
    private readonly LiveBoard? _board;

    /// <summary>The monsters that had had their turn when the question was asked.</summary>
    private readonly ImmutableHashSet<string> _acted = ImmutableHashSet<string>.Empty;

    /// <summary>The monsters a Wound already on the board takes before their next turn.</summary>
    private readonly ImmutableHashSet<string> _dying = ImmutableHashSet<string>.Empty;

    /// <summary>The monsters asleep when the question was asked, which a turn can wake (§3n).</summary>
    private readonly ImmutableHashSet<string> _asleep = ImmutableHashSet<string>.Empty;

    /// <summary>The board with an enemy last seen, in a room that has none now; a song slot is judged by it (§3s).</summary>
    private readonly LiveBoard? _fought;

    private readonly Lazy<Coming>? _atFought;

    private RoundAhead() => HandSongs = [];

    /// <param name="reply">What the monsters are expected to do to the party on a board next round: every monster acts.</param>
    /// <param name="board">The board as it stands, which <paramref name="reply"/> is asked about, once and only when a play needs it.</param>
    /// <param name="handSongs">The songs in the acting character's hand, which a song slot would let her sing without losing one she has up.</param>
    /// <param name="acted">The monsters that have had their turn this round, by <see cref="MonsterReply.KeyOf"/>; none when left out.</param>
    /// <param name="fought">The board last seen with an enemy, when <paramref name="board"/> has none; a song slot is judged by it.</param>
    public RoundAhead(
        Func<LiveBoard, MonsterReply> reply,
        LiveBoard board,
        ImmutableArray<Song> handSongs = default,
        ImmutableHashSet<string>? acted = null,
        LiveBoard? fought = null)
    {
        ArgumentNullException.ThrowIfNull(reply);
        ArgumentNullException.ThrowIfNull(board);

        HandSongs = handSongs.IsDefault ? [] : handSongs;
        // The elements as next round finds them: each has fallen a column (§3o).
        board = board with { Elements = board.Elements.EndRound() };
        _board = board;
        _acted = acted ?? ImmutableHashSet<string>.Empty;
        _dying = Wounds.DieBeforeNextRound(board, ImmutableDictionary<string, ImmutableArray<string>>.Empty, _acted);
        _asleep = board.Figures
            .Where(figure => figure.Role == FigureRole.Monster && figure.Has("Sleep"))
            .Select(MonsterReply.KeyOf)
            .ToImmutableHashSet(StringComparer.Ordinal);
        var made = new Lazy<MonsterReply>(() => reply(board), LazyThreadSafetyMode.ExecutionAndPublication);
        _reply = made;
        _replyOn = reply;
        _before = new Lazy<Coming>(() => Made(made.Value, board, board, null, NotThere(_dying)), LazyThreadSafetyMode.ExecutionAndPublication);
        if (fought is not null)
        {
            var old = fought with { Elements = board.Elements };
            _fought = old;
            _atFought = new Lazy<Coming>(() => Made(reply(old), old, old, null, NotThere(_dying)), LazyThreadSafetyMode.ExecutionAndPublication);
        }
        _ratios = new Lazy<ImmutableDictionary<string, double>>(() => SongPricing.MuddledRatios(made.Value, reply, board), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>No reply for next round: nothing is priced beyond this round, which is how a question was answered before Step 2.</summary>
    public static RoundAhead None { get; } = new();

    /// <summary>The songs she holds that could be sung into a slot a turn takes.</summary>
    public ImmutableArray<Song> HandSongs { get; }

    /// <summary>Whether there is a reply for next round: without one nothing is priced beyond this round.</summary>
    public bool IsPriced => _before is not null;

    /// <summary>
    /// What the monsters are expected to do next round after the turn that ends on <paramref name="end"/>; null when next round is not
    /// priced. It is kept for each state, since every curse priced from one state asks for it.
    /// </summary>
    public Coming? NextAfter(TurnState end)
    {
        ArgumentNullException.ThrowIfNull(end);
        return _before is null ? null : _nextAfter.GetValue(end, After);
    }

    /// <summary>
    /// How much less each party class takes next round with every enemy muddled, which is what a disadvantage song does: next round's damage
    /// with them muddled over the damage without. One more forecast, made only when a disadvantage song is priced.
    /// </summary>
    public ImmutableDictionary<string, double> Ratios => _ratios?.Value ?? NoRatios;

    /// <summary>
    /// What the turn that ends on <paramref name="end"/> does for next round, less what it did not do: the monsters it killed are not there,
    /// and the songs it leaves up are the ones that act. 0 when there is no reply for next round.
    /// </summary>
    /// <param name="cardsPlayed">The cards the turn played: a song among them is gone from the hand, so it is not one the slot can save.</param>
    public double Worth(TurnState end, IReadOnlyCollection<int> cardsPlayed)
    {
        ArgumentNullException.ThrowIfNull(end);
        ArgumentNullException.ThrowIfNull(cardsPlayed);
        if (_before is null)
            return 0;

        var started = end.Songs.AtStart();
        return Standing(After(end), end.Songs, end, end.Live) - Standing(_before.Value, started, end, _board!) + SlotWorth(end.Songs, end, cardsPlayed);
    }

    /// <summary>
    /// What a play that changes the songs, cures someone, poisons one of the party or stops or hinders a monster does for next round, on the
    /// board as it stands (nobody killed): the songs it leaves up against the songs up before it, the slot it takes, the Poison it takes off
    /// or puts on, and what its conditions keep a monster that has had its turn from doing. This is what a half is chosen by, as it is for
    /// this round.
    /// </summary>
    /// <param name="to">The songs after the play.</param>
    /// <param name="after">The board with the play's cures made and the party's new conditions on it.</param>
    /// <param name="applied">The conditions on monsters after the play.</param>
    public double Change(TurnState state, SongBoard to, LiveBoard after, ImmutableDictionary<string, ImmutableArray<string>> applied)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(applied);
        if (_before is null)
            return 0;

        return Standing(Conditioned(state, applied), to, state, after) - Standing(Conditioned(state, state.Applied), state.Songs, state, state.Live)
            + SlotWorth(to, state, []) - SlotWorth(state.Songs, state, []);
    }

    /// <summary>
    /// The health traded next round with these songs against these monsters: what they deal and heal, less what the party takes, its Wounds
    /// included, and what its Wounds and Poison go on doing in the rounds after (§3i, item 15). Next round's reply was made with everyone as
    /// poisoned as when the question was asked, so Poison's 1 comes off those who are not poisoned on <paramref name="board"/> any more, and
    /// those a heal song up then will cure, and goes on those poisoned since. A summon takes no more than the health it had when asked,
    /// whatever the turn does to it: one health for both sides of every comparison, so that neither healing it nor losing it to retaliate
    /// changes what next round is worth.
    /// </summary>
    private double Standing(Coming coming, SongBoard songs, TurnState state, LiveBoard board)
    {
        IReadOnlyList<string> cured =
            [.. HypotheticalBoard.PoisonTakenOff(_board!, board), .. SongPricing.CuredBySongs(songs, state, board, nextRound: true)];
        var poisoned = HypotheticalBoard.PoisonPutOn(_board!, board);
        // A retaliate song answers the attacks as they land, those after a summon's death passed on (§3k).
        return SongPricing.RetaliatedAsItLands(coming, songs, state, NoShields, nextRound: true, cured, poisoned, summonsOn: _board)
            + SongPricing.Healed(songs, state, nextRound: true)
            + SongPricing.Aided(coming, songs, state, nextRound: true)
            - SongPricing.Taken(coming, songs, state, NoShields, nextRound: true, cured: cured, poisoned: poisoned, summonsOn: _board)
            - SongPricing.WoundTicks(songs, state, board)
            - SongPricing.PoisonLater(coming, songs, state, board);
    }

    /// <summary>
    /// Next round's reply with each monster counted for the chance it is still there after the turn: a monster the turn surely killed is gone
    /// from the board and is not among its casualties, so it is not there at all; one it may have killed is there for what is left of the
    /// chance; and one a Wound takes before its turn is not there either. A monster the turn woke acts in it too (§3n).
    /// </summary>
    private Coming After(TurnState end)
    {
        var board = end.LiveWithCasualties();
        var standing = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToHashSet(StringComparer.Ordinal);
        var dying = Wounds.DieBeforeNextRound(end.Live, end.Applied, end.Acted);
        var askedOn = WithWoken(board);
        // What the turn used and infused changes what a monster can take next round (§3o).
        var elements = end.Live.Elements.EndRound();
        if (elements != askedOn.Elements)
            askedOn = askedOn with { Elements = elements };
        return Made(
            ReferenceEquals(askedOn, _board) ? _reply!.Value : _replyOn!(askedOn),
            askedOn,
            board,
            reply => Disables.Applied(reply, end.Applied, end.Acted.Contains),
            monster => dying.Contains(monster) ? 0.0
                : end.Casualties.TryGetValue(monster, out var casualty) ? casualty.CountedInReply
                : standing.Contains(monster) ? 1.0 : 0.0);
    }

    /// <summary>
    /// The board next round's reply is asked about after a turn that left <paramref name="end"/>: the board as it stood, with Sleep off each
    /// monster that is awake now. The board itself when the turn woke none.
    /// </summary>
    private LiveBoard WithWoken(LiveBoard end)
    {
        if (_asleep.IsEmpty)
            return _board!;

        var awake = end.Figures
            .Where(figure => figure.Role == FigureRole.Monster && !figure.Has("Sleep"))
            .Select(MonsterReply.KeyOf)
            .Where(_asleep.Contains)
            .ToHashSet(StringComparer.Ordinal);
        return awake.Count == 0
            ? _board!
            : _board! with
            {
                Figures = [.. _board.Figures.Select(figure =>
                    figure.Role == FigureRole.Monster && awake.Contains(MonsterReply.KeyOf(figure)) ? HypotheticalBoard.Awake(figure) : figure)],
            };
    }

    /// <summary>
    /// Next round's reply on the board as it stands, with <paramref name="applied"/> on the monsters that have had their turn this round:
    /// what is put on the others is gone before next round comes, but for a Wound.
    /// </summary>
    private Coming Conditioned(TurnState state, ImmutableDictionary<string, ImmutableArray<string>> applied)
    {
        var dying = Wounds.DieBeforeNextRound(_board!, applied, _acted);
        var disables = Disables.KeyOf(applied, state.Acted.Contains);
        return disables.Length == 0 && dying.SetEquals(_dying)
            ? _before!.Value
            : _conditioned.GetOrAdd(
                disables + Wounds.KeyOf(dying),
                _ => Made(_reply!.Value, _board!, _board!, reply => Disables.Applied(reply, applied, state.Acted.Contains), NotThere(dying)));
    }

    /// <summary>The chance each monster is still there with those in <paramref name="gone"/> not; every one is when none is gone.</summary>
    private static Func<string, double>? NotThere(ImmutableHashSet<string> gone) =>
        gone.IsEmpty ? null : monster => gone.Contains(monster) ? 0.0 : 1.0;

    /// <summary>
    /// A forecast of next round from <paramref name="reply"/>, which can be made again without figures: the reply is asked about the board it
    /// was made for without them, and changed and weighed the same way.
    /// </summary>
    /// <param name="reply">What the monsters are expected to do on <paramref name="askedOn"/>.</param>
    /// <param name="askedOn">The board the reply was made for.</param>
    /// <param name="health">The board each monster's health is read from.</param>
    /// <param name="change">What the conditions on the monsters do to the reply; nothing when null.</param>
    /// <param name="alive">The chance each monster is still there; every monster is when null.</param>
    private Coming Made(
        MonsterReply reply,
        LiveBoard askedOn,
        LiveBoard health,
        Func<MonsterReply, MonsterReply>? change,
        Func<string, double>? alive) =>
        Coming.WeighedBy(change is null ? reply : change(reply), health, alive).RemadeBy(figures =>
        {
            var rest = Coming.BoardWithout(askedOn, figures);
            return Made(_replyOn!(rest), rest, Coming.BoardWithout(health, figures), change, alive);
        });

    /// <summary>
    /// What the slot a turn took is worth when the board has it: the lesser of her worst song up and her best song in hand, for next round.
    /// With her songs already as many as the slots she started with, a new song would replace one; with the slot she keeps the better of the
    /// two and sings the other. Nothing when the turn took none, when she had a slot free anyway, when the slot is in use already (it is priced
    /// in the songs left up), or when she holds no song to sing.
    /// <para>In a room with no enemy it is her best song in hand alone: the song up there is for the walk, which the fight the songs are judged
    /// by would not see, and keeping it is what the slot is for (§3s).</para>
    /// </summary>
    private double SlotWorth(SongBoard board, TurnState state, IReadOnlyCollection<int> cardsPlayed)
    {
        var singer = state.Actor.ClassId;
        var atStart = board.SlotsAtStart(singer);
        if (board.SlotsOf(singer) <= atStart)
            return 0;

        var up = board.OwnedBy(singer);
        var inHand = HandSongs.Where(song => !cardsPlayed.Contains(song.CardId)).ToList();
        if (up.IsEmpty || up.Length != atStart || inHand.Count == 0)
            return 0;

        var added = inHand.Max(song => WorthAlone(song, state));
        return _atFought is null ? Math.Min(up.Min(known => WorthAlone(known.Song, state)), added) : added;
    }

    /// <summary>What one song does next round on its own: the health it trades against the monsters, over having no song.</summary>
    private double WorthAlone(Song song, TurnState state)
    {
        // In a room with no enemy the next song is sung at monsters not yet in view: the last ones seen stand in for them (§3s).
        var (before, board) = _atFought is { } fought ? (fought.Value, _fought!) : (_before!.Value, state.Live);
        var alone = SongBoard.Of([new BoardSong(state.Actor.ClassId, song)]);
        return Standing(before, alone, state, board) - Standing(before, SongBoard.None, state, board);
    }
}
