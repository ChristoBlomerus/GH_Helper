using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;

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
        ImmutableArray<OtherKill> OtherKills,
        GroundRules Ground,
        ImmutableDictionary<int, BoardTrap> Traps,
        StaminaPrice Stamina,
        bool IgnoresHazards,
        ImmutableDictionary<string, int> Horizons,
        ElementWorth Elements,
        Func<string, ImmutableArray<DeckGroup>> Decks,
        CommandRules? Summoning,
        Func<BoardFigure, AttackProfile> Attacks,
        ImmutableArray<RoundGuard> Guards,
        SummonPlacements? Placements,
        ImmutableArray<TurnItem> Items,
        ImmutableArray<AbilityCard> Hand,
        ProgressGoals? Goals,
        ProgressMade Made);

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
            [],
            GroundRules.None,
            TrapsByHex(map, board),
            StaminaPrice.Free,
            IgnoresHazards: false,
            ImmutableDictionary<string, int>.Empty,
            ElementWorth.None,
            _ => [],
            null,
            _ => default,
            [],
            null,
            [],
            [],
            null,
            ProgressMade.None);
        return new TurnState(board, board.ToHexGrid(), live, actor, hexes[actor], !map.UsesFrosthavenSight, hexes, carried);
    }

    /// <summary>What the map line says each trap does, by its hex.</summary>
    private static ImmutableDictionary<int, BoardTrap> TrapsByHex(BoardMap map, BoardGrid board) =>
        map.Traps
            .Where(trap => trap.X >= 0 && trap.X < board.Rows && trap.Y >= 0 && trap.Y < board.Columns)
            .GroupBy(trap => board.HexOf(trap.X, trap.Y))
            .ToImmutableDictionary(group => group.Key, group => group.Last());

    /// <summary>What traps and hazardous terrain do; <see cref="GroundRules.None"/> until <see cref="WithGround"/> says otherwise.</summary>
    public GroundRules Ground => _carried.Ground;

    /// <summary>The same moment, with <paramref name="ground"/> as what traps and hazardous terrain do.</summary>
    public TurnState WithGround(GroundRules ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return With(_carried with { Ground = ground });
    }

    /// <summary>
    /// The rounds from the next one a Wound or Poison on <paramref name="figure"/> is priced for (docs/phase-3-plan.md §3i, item 15): until
    /// a character's next long rest, which <see cref="WithHorizons"/> says, and 1 until it does; a summon and any other figure of the party,
    /// <see cref="Horizon.Cap"/>.
    /// </summary>
    internal int RoundsKept(BoardFigure figure) =>
        figure.Role == FigureRole.Player ? _carried.Horizons.GetValueOrDefault(figure.ClassId, 1) : Horizon.Cap;

    /// <summary>The same moment, with <paramref name="horizons"/> as the rounds each character keeps a condition, by class id.</summary>
    internal TurnState WithHorizons(ImmutableDictionary<string, int> horizons)
    {
        ArgumentNullException.ThrowIfNull(horizons);
        return With(_carried with { Horizons = horizons });
    }

    /// <summary>What a card sent to the lost pile costs the acting character (docs/phase-3-plan.md §3i, item 16); <see cref="StaminaPrice.Free"/> until <see cref="WithStamina"/> says otherwise.</summary>
    public StaminaPrice Stamina => _carried.Stamina;

    /// <summary>The same moment, with <paramref name="stamina"/> as what a lost card costs the acting character.</summary>
    public TurnState WithStamina(StaminaPrice stamina)
    {
        ArgumentNullException.ThrowIfNull(stamina);
        return With(_carried with { Stamina = stamina });
    }

    /// <summary>
    /// Whether the acting figure takes nothing from hazardous terrain (a move bonus on an item: docs/phase-3-completion-plan.md §3y, decision 8).
    /// False until §3p reads the items.
    /// </summary>
    public bool IgnoresHazards => _carried.IgnoresHazards;

    /// <summary>The same moment, with the acting figure ignoring hazardous terrain or not.</summary>
    public TurnState WithIgnoresHazards(bool ignores) => With(_carried with { IgnoresHazards = ignores });

    /// <summary>What the elements left on the board are worth to your other characters (§3o); nothing until <see cref="WithElementWorth"/> says otherwise.</summary>
    internal ElementWorth ElementWorth => _carried.Elements;

    /// <summary>The same moment, with <paramref name="worth"/> as what an element is worth to the others.</summary>
    internal TurnState WithElementWorth(ElementWorth worth)
    {
        ArgumentNullException.ThrowIfNull(worth);
        return With(_carried with { Elements = worth });
    }

    /// <summary>
    /// The modifier deck a character draws from, as the live line lists it, for the actions another character gives it (§3q); empty when
    /// unknown, and until <see cref="WithDecks"/> says otherwise.
    /// </summary>
    internal ImmutableArray<DeckGroup> DeckOf(string classId) => _carried.Decks(classId);

    /// <summary>The same moment, with <paramref name="decks"/> as each character's modifier deck, by class id.</summary>
    internal TurnState WithDecks(Func<string, ImmutableArray<DeckGroup>> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        return With(_carried with { Decks = decks });
    }

    /// <summary>Each summon's stats and owner, for a summon a card places (§3q); null until <see cref="WithSummonRules"/> says otherwise.</summary>
    internal CommandRules? Summoning => _carried.Summoning;

    /// <summary>The same moment, with <paramref name="rules"/> as each summon's stats and owner.</summary>
    internal TurnState WithSummonRules(CommandRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return With(_carried with { Summoning = rules, Placements = new SummonPlacements() });
    }

    /// <summary>The summon placements worked out for this question; null without <see cref="WithSummonRules"/>.</summary>
    internal SummonPlacements? Placements => _carried.Placements;

    /// <summary>
    /// The same moment with no placement worked out yet, for plays weighed against a forecast that is not the question's: what they work
    /// out must not be kept.
    /// </summary>
    internal TurnState WithOwnPlacements() => With(_carried with { Placements = _carried.Placements is null ? null : new SummonPlacements() });

    /// <summary>The state the question started from: its board, its songs, and nothing the plays so far did.</summary>
    internal TurnState AsAtStart() =>
        With(_carried with
        {
            Casualties = ImmutableDictionary<string, Casualty>.Empty,
            Applied = ImmutableDictionary<string, ImmutableArray<string>>.Empty,
            Songs = Songs.AtStart(),
            Guards = [],
            Wear = ImmutableDictionary<int, SummonWear>.Empty,
        }).WithLive(Start, Math.Min(ActorIndex, Start.Figures.Length - 1));

    /// <summary>Where the acting character is heading (§3s); null when nothing calls for moving.</summary>
    internal ProgressGoals? Goals => _carried.Goals;

    /// <summary>How far the plays so far have brought the character, and what that is worth (§3s).</summary>
    internal ProgressMade Made => _carried.Made;

    internal TurnState WithGoals(ProgressGoals? goals) => With(_carried with { Goals = goals });

    /// <summary>What the acting character's move to <paramref name="end"/> is worth towards where it is heading; 0 for anyone else.</summary>
    internal double ProgressOf(int end) => Heading(end) is { } goals ? goals.Worth(ActorHex, end, Board) : 0;

    /// <summary>The state with the acting character's move to <paramref name="end"/> counted.</summary>
    internal TurnState WithProgress(int end) =>
        Heading(end) is { } goals ? With(_carried with { Made = _carried.Made.Moved(goals, ActorHex, end, Board) }) : this;

    /// <summary>The goals a move to <paramref name="end"/> counts towards: the acting character's own.</summary>
    private ProgressGoals? Heading(int end) =>
        end != ActorHex && _carried.Goals is { } goals && Actor.Role == FigureRole.Player && Actor.ClassId == goals.ClassId ? goals : null;

    /// <summary>The items the acting character can still use this turn (§3p); none until <see cref="WithItems"/> says otherwise.</summary>
    internal ImmutableArray<TurnItem> Items => _carried.Items;

    /// <summary>The cards in the acting character's hand, which Ring of Haste plays the bottom of one of (§3p).</summary>
    internal ImmutableArray<AbilityCard> Hand => _carried.Hand;

    /// <summary>The same moment, with <paramref name="items"/> still to use and <paramref name="hand"/> in hand.</summary>
    internal TurnState WithItems(ImmutableArray<TurnItem> items, ImmutableArray<AbilityCard> hand) => With(_carried with { Items = items, Hand = hand });

    /// <summary>The same moment with the items of <paramref name="used"/> used: none is used twice in a turn.</summary>
    internal TurnState WithoutItems(ImmutableArray<ItemUse> used) =>
        used.IsEmpty ? this : With(_carried with { Items = [.. _carried.Items.Where(item => used.All(use => use.Id != item.Kit.Id))] });

    /// <summary>What items are left, written out: two states that differ only in it are worth different second halves.</summary>
    internal string ItemsKey() => string.Join(',', Items.Select(item => item.Kit.Id));

    /// <summary>A party figure's usual attack (§3q); none until <see cref="WithAttacks"/> says otherwise.</summary>
    internal AttackProfile AttackOf(BoardFigure figure) => _carried.Attacks(figure);

    /// <summary>The same moment, with <paramref name="attacks"/> as each party figure's usual attack.</summary>
    internal TurnState WithAttacks(Func<BoardFigure, AttackProfile> attacks)
    {
        ArgumentNullException.ThrowIfNull(attacks);
        return With(_carried with { Attacks = attacks });
    }

    /// <summary>What the plays so far put on the party against attacks until the round ends (§3q).</summary>
    internal ImmutableArray<RoundGuard> Guards => _carried.Guards;

    /// <summary>The same moment with <paramref name="guards"/> as what is up against attacks this round.</summary>
    internal TurnState WithGuards(ImmutableArray<RoundGuard> guards) => With(_carried with { Guards = guards });

    /// <summary>
    /// The same moment with the summons a card placed listed after the party and before the monsters, so that every figure of the party
    /// keeps its place (§3q).
    /// </summary>
    internal TurnState WithSummoned(ImmutableArray<BoardFigure> summoned)
    {
        var party = Live.Figures.TakeWhile(figure => figure.Role != FigureRole.Monster).Count();
        var live = Live with { Figures = Live.Figures.InsertRange(party, summoned) };
        var hexes = live.Figures.Select(figure => Board.HexOf(figure.X, figure.Y)).ToImmutableArray();
        return new TurnState(Board, Grid, live, ActorIndex >= party ? ActorIndex + summoned.Length : ActorIndex, ActorHex, VertexSight, hexes, _carried);
    }

    /// <summary>The same moment with the traps on <paramref name="hexes"/> gone off; a hex without a trap changes nothing.</summary>
    internal TurnState WithSprung(IEnumerable<int> hexes) => WithBoard(Live.WithSprung(hexes.Select(Board.TileOf)), _figureHexes);

    /// <summary>
    /// The same moment with the figure at <paramref name="figure"/>, not the acting one, moved to <paramref name="hex"/>, as a push or a pull
    /// leaves it, and the traps on <paramref name="sprung"/> gone off (docs/phase-3-plan.md §3j, C6).
    /// </summary>
    internal TurnState Pushed(int figure, int hex, IEnumerable<int> sprung)
    {
        var (x, y) = Board.TileOf(hex);
        var live = Live with { Figures = Live.Figures.SetItem(figure, Live.Figures[figure] with { X = x, Y = y }) };
        return WithBoard(live.WithSprung(sprung.Select(Board.TileOf)), _figureHexes.SetItem(figure, hex));
    }

    /// <summary>The same moment on <paramref name="live"/>, with its figures on <paramref name="figureHexes"/>; the acting figure stays where it is.</summary>
    private TurnState WithBoard(LiveBoard live, ImmutableArray<int> figureHexes) => new(Board, Grid, live, ActorIndex, ActorHex, VertexSight, figureHexes, _carried);

    /// <summary>
    /// What entering <paramref name="hex"/> does to the figure at <paramref name="figure"/> (§3j, C3): a trap not used up, with what the map
    /// line says it does or else the level's damage, or hazardous terrain; null for any other hex, and for a figure that flies.
    /// </summary>
    internal GroundHit? GroundAt(int figure, int hex)
    {
        var content = Board.ContentAt(hex);
        var isTrap = content == BoardGrid.Trap && !Live.SprungTraps.Contains(Board.TileOf(hex));
        if ((!isTrap && content != BoardGrid.Hazard) || Ground.Flies(Live.Figures[figure]))
            return null;
        if (!isTrap)
            return figure == ActorIndex && IgnoresHazards ? null : new GroundHit(Ground.HazardDamage, [], false, 0);
        return _carried.Traps.TryGetValue(hex, out var trap)
            ? new GroundHit(trap.Damage, trap.Conditions, true, trap.AdjacentRange)
            : new GroundHit(Ground.TrapDamage, [], true, 0);
    }

    /// <summary>
    /// The same moment with the acting figure standing where a move of its own ended (docs/phase-3-completion-plan.md §3y, O2): the traps
    /// of its way are used up, what they put on it stays, and the damage the way did comes off a character's health, unless that would take
    /// all of it: the character pays a card for that and keeps its health. A summon's health is not lowered here, since what is taken
    /// from it is its <see cref="WearOf"/>.
    /// </summary>
    internal TurnState Walked(MoveEnd end)
    {
        if (end.Way is not { } way)
            return MovedTo(end.Hex);

        var actor = Actor;
        var lowered = actor.Role == FigureRole.Player && actor.Health > 0 && way.Damage < actor.Health ? actor.Health - way.Damage : actor.Health;
        var put = way.Entered.SelectMany(one => one.Hit.Conditions).Where(condition => !actor.Has(condition));
        var walker = actor with { Health = lowered, Conditions = actor.Conditions.AddRange(put.Distinct(StringComparer.OrdinalIgnoreCase)) };
        var live = (Live with { Figures = Live.Figures.SetItem(ActorIndex, walker) })
            .WithSprung(way.Entered.Where(one => one.Hit.IsTrap).Select(one => Board.TileOf(one.Hex)));
        return new TurnState(Board, Grid, live, ActorIndex, end.Hex, VertexSight, _figureHexes, _carried);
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

    /// <summary>The same moment with <paramref name="shields"/> as the shields up so far this round, by class id: what an earlier half of the turn gave (§3t, T2).</summary>
    internal TurnState WithOpeningShields(ImmutableDictionary<string, double> shields) => With(_carried with { OpeningShields = shields });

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

    /// <summary>The figure on a hex, or -1 when it is empty; on a hex the acting figure shares, the acting figure.</summary>
    public int FigureAt(int hex)
    {
        if (hex == ActorHex)
            return ActorIndex;
        // A scan rather than a map: a turn has few figures, and a state is made for every move and push the search tries.
        for (var figure = 0; figure < _figureHexes.Length; figure++)
        {
            if (figure != ActorIndex && _figureHexes[figure] == hex)
                return figure;
        }
        return -1;
    }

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
