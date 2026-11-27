using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor;

/// <summary>How a figure on the board stands to the one whose turn it is.</summary>
public enum Side
{
    Self,
    Friend,
    Foe,

    /// <summary>Neither side's: it blocks a move and can't be targeted (a <c>neutral</c> monster).</summary>
    Neutral,
}

/// <summary>
/// The board at one moment of a party figure's turn (a character, or a summon it commands): the revealed map, who stands where, and the
/// hex the acting figure is on, which moves as its abilities are played (docs/phase-3-plan.md, P3-M3). Immutable: a move gives a new state.
/// </summary>
public sealed class TurnState
{
    private readonly ImmutableArray<int> _figureHexes;
    private readonly ImmutableDictionary<int, int> _figureAtHex;
    private readonly Carried _carried;

    /// <summary>What a turn carries besides who stands where: it changes with what is played, not with the figures' places.</summary>
    private sealed record Carried(
        LiveBoard Start,
        ImmutableDictionary<string, Casualty> Casualties,
        SongBoard Songs,
        RoundAhead Ahead,
        ImmutableDictionary<string, ImmutableArray<string>> Applied,
        ImmutableHashSet<string> Acted,
        ConditionRules Rules,
        MonsterDefences Defences,
        AttackOdds Odds,
        Func<BoardFigure, string> Names,
        ImmutableDictionary<int, SummonWear> Wear,
        Func<BoardFigure, int> Initiative,
        ImmutableArray<CommandedPlay> Openings,
        ImmutableDictionary<string, double> OpeningShields,
        ImmutableArray<OtherKill> OtherKills);

    private TurnState(
        BoardGrid board,
        HexGrid grid,
        LiveBoard live,
        int actorIndex,
        int actorHex,
        bool vertexSight,
        ImmutableArray<int> figureHexes,
        Carried carried)
    {
        Board = board;
        Grid = grid;
        Live = live;
        ActorIndex = actorIndex;
        ActorHex = actorHex;
        VertexSight = vertexSight;
        _carried = carried;
        _figureHexes = figureHexes;
        _figureAtHex = figureHexes
            .Select((hex, index) => (Hex: index == actorIndex ? actorHex : hex, Index: index))
            .GroupBy(pair => pair.Hex)
            .ToImmutableDictionary(group => group.Key, group => group.Any(pair => pair.Index == actorIndex) ? actorIndex : group.First().Index);
    }

    public BoardGrid Board { get; }

    public LiveBoard Live { get; }

    /// <summary>Index into <see cref="Live"/>'s figures of the figure whose turn it is.</summary>
    public int ActorIndex { get; }

    public BoardFigure Actor => Live.Figures[ActorIndex];

    /// <summary>Where the acting figure is now: its tile in the live line, or where an earlier ability of the turn moved it.</summary>
    public int ActorHex { get; }

    /// <summary>Line of sight is corner to corner (Gloomhaven's rule) rather than full hex (the <c>FrosthavenLOS</c> house rule).</summary>
    public bool VertexSight { get; }

    internal HexGrid Grid { get; }

    /// <summary>The board the turn is planned from, before any of its plays.</summary>
    internal LiveBoard Start => _carried.Start;

    /// <summary>The monsters the plays so far may have killed, by <see cref="MonsterReply.KeyOf"/>: the board shows the likelier outcome of each.</summary>
    internal ImmutableDictionary<string, Casualty> Casualties => _carried.Casualties;

    /// <summary>The songs on the board, everyone's, as the plays so far left them (docs/phase-3-plan.md §3g); none until <see cref="WithSongs"/> says otherwise.</summary>
    public SongBoard Songs => _carried.Songs;

    /// <summary>What the round after this one holds for the question (docs/phase-3-plan.md §3g, Step 2): the same for every play; <see cref="RoundAhead.None"/> until <see cref="WithAhead"/> says otherwise.</summary>
    internal RoundAhead Ahead => _carried.Ahead;

    /// <summary>
    /// The conditions the plays so far put on monsters, by <see cref="MonsterReply.KeyOf"/>; a curse is listed once for each time. They are
    /// kept apart from the board, so that no board is forecast again for them: a monster a condition changes is forecast again on its own
    /// (<see cref="Conditions.Disables"/>, docs/phase-3-plan.md §3h).
    /// </summary>
    internal ImmutableDictionary<string, ImmutableArray<string>> Applied => _carried.Applied;

    /// <summary>
    /// The monsters that have had their turn this round, by <see cref="MonsterReply.KeyOf"/> (<see cref="Conditions.MonsterTiming"/>): a
    /// condition put on one of them waits for next round. None until <see cref="WithActed"/> says otherwise, as while the cards are chosen.
    /// </summary>
    internal ImmutableHashSet<string> Acted => _carried.Acted;

    /// <summary>What the rules say about conditions on monsters; <see cref="Conditions.ConditionRules.None"/> until <see cref="WithConditionRules"/> says otherwise.</summary>
    public ConditionRules ConditionRules => _carried.Rules;

    /// <summary>What each monster has against an attack; no monster has anything until <see cref="WithDefences"/> says otherwise.</summary>
    public MonsterDefences Defences => _carried.Defences;

    /// <summary>The damage distributions the question's attacks are priced with, worked out once and shared by every state it comes to.</summary>
    internal AttackOdds Odds => _carried.Odds;

    /// <summary>The chance summons' turns before yours killed the figure (docs/phase-3-plan.md §3j, A4); 0 for all but a monster they may have.</summary>
    internal double TakenBefore(int figure)
    {
        var standing = Live.Figures[figure];
        return standing.Role == FigureRole.Monster && Casualties.TryGetValue(MonsterReply.KeyOf(standing), out var casualty) ? casualty.TakenBefore : 0;
    }

    /// <summary>
    /// The board with the monsters that were taken off it as probably dead put back, for the damage still to come to be worked out with every
    /// monster the plays did not surely kill: each is then counted for the chance it is alive.
    /// </summary>
    internal LiveBoard LiveWithCasualties() =>
        Casualties.Values.Any(casualty => casualty.OffBoard)
            ? Live with { Figures = [.. Live.Figures, .. Casualties.Values.Where(casualty => casualty.OffBoard).Select(casualty => casualty.Standing)] }
            : Live;

    /// <param name="actor">Index into <paramref name="live"/>'s figures of the acting figure: a player, a hero summon or an allied monster.</param>
    /// <exception cref="ArgumentException">The figure is an enemy, whose turns are the monster AI's.</exception>
    public static TurnState For(BoardMap map, LiveBoard live, int actor)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(live);
        if (actor < 0 || actor >= live.Figures.Length)
            throw new ArgumentOutOfRangeException(nameof(actor));
        if (!SituationBuilder.IsTarget(live.Figures[actor]))
            throw new ArgumentException("Only the party's figures are planned for; an enemy's turn is the monster AI's.", nameof(actor));

        var board = BoardGrid.From(map, live.Figures.Select(f => (f.X, f.Y)));
        var hexes = live.Figures.Select(f => board.HexOf(f.X, f.Y)).ToImmutableArray();
        var carried = new Carried(
            live,
            ImmutableDictionary<string, Casualty>.Empty,
            SongBoard.None,
            RoundAhead.None,
            ImmutableDictionary<string, ImmutableArray<string>>.Empty,
            ImmutableHashSet<string>.Empty,
            ConditionRules.None,
            MonsterDefences.None,
            new AttackOdds(),
            figure => figure.ClassId,
            ImmutableDictionary<int, SummonWear>.Empty,
            _ => FigureInitiative.Last,
            [],
            ImmutableDictionary<string, double>.Empty,
            []);
        return new TurnState(board, board.ToHexGrid(), live, actor, hexes[actor], !map.UsesFrosthavenSight, hexes, carried);
    }

    /// <summary>The same moment with the acting figure standing on <paramref name="hex"/>.</summary>
    public TurnState MovedTo(int hex) =>
        hex == ActorHex ? this : new TurnState(Board, Grid, Live, ActorIndex, hex, VertexSight, _figureHexes, _carried);

    /// <summary>The same board with the figures as <paramref name="live"/> shows them; the acting figure is the one at <paramref name="actorIndex"/>, on its tile there.</summary>
    internal TurnState WithLive(LiveBoard live, int actorIndex)
    {
        var hexes = live.Figures.Select(f => Board.HexOf(f.X, f.Y)).ToImmutableArray();
        return new TurnState(Board, Grid, live, actorIndex, hexes[actorIndex], VertexSight, hexes, _carried);
    }

    /// <summary>The same moment, with <paramref name="casualties"/> as the monsters the plays so far may have killed.</summary>
    internal TurnState WithCasualties(ImmutableDictionary<string, Casualty> casualties) => With(_carried with { Casualties = casualties });

    /// <summary>The same moment with <paramref name="songs"/> on the board: what a live line shows, or what the plays so far sang.</summary>
    public TurnState WithSongs(SongBoard songs)
    {
        ArgumentNullException.ThrowIfNull(songs);
        return With(_carried with { Songs = songs });
    }

    /// <summary>The same moment with <paramref name="ahead"/> as what the round after this one holds: made once per question, on the board as it stands.</summary>
    internal TurnState WithAhead(RoundAhead ahead)
    {
        ArgumentNullException.ThrowIfNull(ahead);
        return With(_carried with { Ahead = ahead });
    }

    /// <summary>The same moment, with <paramref name="applied"/> as the conditions the plays so far put on monsters.</summary>
    internal TurnState WithApplied(ImmutableDictionary<string, ImmutableArray<string>> applied) => With(_carried with { Applied = applied });

    /// <summary>The same moment, with <paramref name="acted"/> as the monsters that have had their turn this round.</summary>
    internal TurnState WithActed(ImmutableHashSet<string> acted)
    {
        ArgumentNullException.ThrowIfNull(acted);
        return With(_carried with { Acted = acted });
    }

    /// <summary>The same moment, with <paramref name="rules"/> as what the rules say about conditions on monsters.</summary>
    public TurnState WithConditionRules(ConditionRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return With(_carried with { Rules = rules });
    }

    /// <summary>The same moment, with <paramref name="defences"/> as the Shield and Retaliate each monster has against an attack.</summary>
    public TurnState WithDefences(MonsterDefences defences)
    {
        ArgumentNullException.ThrowIfNull(defences);
        return With(_carried with { Defences = defences });
    }

    /// <summary>The same moment, with <paramref name="names"/> as how a figure is named in the words of a play.</summary>
    internal TurnState WithNames(Func<BoardFigure, string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return With(_carried with { Names = names });
    }

    /// <summary>How a figure of <see cref="Live"/> is named in the words of a play: by its class id until <see cref="WithNames"/> says otherwise.</summary>
    internal string NameOf(int figure) => _carried.Names(Live.Figures[figure]);

    /// <summary>How a figure is named in the words of a play, wherever it stands.</summary>
    internal string NameOf(BoardFigure figure) => _carried.Names(figure);

    private TurnState With(Carried carried) => new(Board, Grid, Live, ActorIndex, ActorHex, VertexSight, _figureHexes, carried);

    /// <summary>What your summons did on their turns before this one (§3j, A6), in the order they played; the turn's figures include it.</summary>
    internal ImmutableArray<CommandedPlay> Openings => _carried.Openings;

    /// <summary>The shields your summons' turns before this one gave, by class id; they last the round.</summary>
    internal ImmutableDictionary<string, double> OpeningShields => _carried.OpeningShields;

    /// <summary>The same moment with <paramref name="play"/> as one more turn of a summon before yours, and <paramref name="shields"/> as the shields so far.</summary>
    internal TurnState WithOpening(CommandedPlay play, ImmutableDictionary<string, double> shields) =>
        With(_carried with { Openings = _carried.Openings.Add(play), OpeningShields = shields });

    /// <summary>The monsters other characters' summons may kill before you act (§3j, A7), which the words of your attacks on them say.</summary>
    internal ImmutableArray<OtherKill> OtherKills => _carried.OtherKills;

    /// <summary>The same moment, with <paramref name="kills"/> as what other characters' summons may kill before you act.</summary>
    internal TurnState WithOtherKills(ImmutableArray<OtherKill> kills) => With(_carried with { OtherKills = kills });

    /// <summary>Each monster's initiative this round, as far as it is known (<see cref="WithInitiatives"/>).</summary>
    internal Func<BoardFigure, int> Initiative => _carried.Initiative;

    /// <summary>What retaliate may have done to your summons by now, by index in <see cref="Live"/> (§3j, A5); one not listed is unhurt.</summary>
    internal ImmutableDictionary<int, SummonWear> Wear => _carried.Wear;

    internal SummonWear WearOf(int figure) => _carried.Wear.GetValueOrDefault(figure, SummonWear.Unhurt);

    /// <summary>The chance the figure is still there: below 1 only for a summon that retaliate may have killed (§3j, A5).</summary>
    internal double ShareAlive(int figure) => _carried.Wear.TryGetValue(figure, out var wear) ? wear.Alive : 1;

    /// <summary>The same moment with <paramref name="wear"/> as what retaliate may have done to the summon at <paramref name="figure"/>.</summary>
    internal TurnState WithWear(int figure, SummonWear wear) => With(_carried with { Wear = _carried.Wear.SetItem(figure, wear) });

    /// <summary>The same moment with <paramref name="wear"/> as what retaliate may have done to your summons.</summary>
    internal TurnState WithWear(ImmutableDictionary<int, SummonWear> wear) => With(_carried with { Wear = wear });

    /// <summary>What retaliate may have done to the summons, written out: two states that differ only in it are worth different second halves.</summary>
    internal string WearKey() => string.Join(';', Wear.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value.Key()}"));

    /// <summary>The same moment, with <paramref name="initiativeOf"/> as each monster's initiative, which orders an attack on all.</summary>
    internal TurnState WithInitiatives(Func<BoardFigure, int> initiativeOf)
    {
        ArgumentNullException.ThrowIfNull(initiativeOf);
        return With(_carried with { Initiative = initiativeOf });
    }

    /// <summary>A figure's initiative this round, as far as it is known: the last of all until <see cref="WithInitiatives"/> says otherwise.</summary>
    internal int InitiativeOf(int figure) => _carried.Initiative(Live.Figures[figure]);

    /// <summary>Whether the plays so far put <paramref name="condition"/> on the monster keyed <paramref name="monster"/> (<see cref="MonsterReply.KeyOf"/>).</summary>
    public bool HasApplied(string monster, string condition) =>
        Applied.TryGetValue(monster, out var conditions) && conditions.Contains(condition);

    /// <summary>Whether a figure has a condition: on the board, or, for a monster, put on it by a play of this turn.</summary>
    internal bool HasCondition(int figure, string condition)
    {
        var standing = Live.Figures[figure];
        return standing.Has(condition) || (standing.Role == FigureRole.Monster && HasApplied(MonsterReply.KeyOf(standing), condition));
    }

    /// <summary>Whether a figure is poisoned: on the board, or, for a monster, by a play of this turn.</summary>
    public bool IsPoisoned(int figure) => HasCondition(figure, CardConditions.Poison);

    /// <summary>What was put on monsters, written out: two states that differ only in it are worth different second halves.</summary>
    internal string AppliedKey() =>
        string.Join(';', Applied.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={string.Join('+', pair.Value.Order(StringComparer.Ordinal))}"));

    /// <summary>Where a figure stands: the acting figure's current hex, everyone else's tile in the live line.</summary>
    public int HexOf(int figure) => figure == ActorIndex ? ActorHex : _figureHexes[figure];

    /// <summary>The figure on a hex, or -1 when it is empty.</summary>
    public int FigureAt(int hex) => _figureAtHex.TryGetValue(hex, out var figure) ? figure : -1;

    public Side SideOf(int figure)
    {
        if (figure == ActorIndex)
            return Side.Self;
        var other = Live.Figures[figure];
        if (SituationBuilder.IsTarget(other))
            return Side.Friend;
        return other.Faction is "enemy" or "enemy2" ? Side.Foe : Side.Neutral;
    }
}
