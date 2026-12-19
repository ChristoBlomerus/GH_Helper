using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>One way the AI may play a summon's turn. Ties are the game's to break, so every such way counts the same.</summary>
/// <param name="AttackFrom">The hex it attacks from; -1 when it has nobody to focus on.</param>
/// <param name="Ends">The hexes it may end its move on.</param>
/// <param name="Targets">The monsters it attacks, as indices into the live line's figures; none when it can't reach one.</param>
internal sealed record SummonOption(int AttackFrom, ImmutableArray<int> Ends, ImmutableArray<int> Targets)
{
    /// <summary>It has nobody to focus on, and the house rule takes it back toward its owner.</summary>
    public bool Returns { get; init; }
}

/// <summary>
/// A hero summon's turn, moved by the monsters' AI with the sides swapped (docs/phase-3-plan.md §3j, A2): the game moves it with the same code
/// (<c>CHeroSummonActor.cs:247-250</c>). With nobody to focus on it stays, unless the map is played with the house rule that brings it back to
/// its owner. The game asks the player first (<c>CAbilityMove.cs:645-694</c>); the rule is played as accepted, as the player may refuse it.
/// </summary>
internal static class SummonAi
{
    /// <summary>The plays the AI allows the summon that is acting on <paramref name="state"/>.</summary>
    /// <param name="move">How far it may move.</param>
    /// <param name="attack">The attack it makes; null when it makes none, and then it moves to its focus as for a melee attack.</param>
    /// <param name="initiativeOf">The initiative of a monster, which breaks ties between two as good to focus on: lower first.</param>
    /// <param name="owner">Index of its owner among the live line's figures; null when the owner is not among them.</param>
    public static ImmutableArray<SummonOption> Options(TurnState state, int move, bool flying, CardEffect? attack, Func<BoardFigure, int> initiativeOf, int? owner = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (built, plays, returns) = Turn(state.Board, state.Live, state.ActorIndex, ActionOf(state.Actor, move, flying, attack), initiativeOf, owner);

        var targetAt = new Dictionary<int, int>();
        for (var figure = 0; figure < state.Live.Figures.Length; figure++)
        {
            if (state.SideOf(figure) == Side.Foe)
                targetAt.TryAdd(built.HexOf(state.Live.Figures[figure].X, state.Live.Figures[figure].Y), figure);
        }

        return
        [
            .. plays.Select(play => returns
                ? new SummonOption(-1, [.. play.Destinations], []) { Returns = true }
                : new SummonOption(play.AttackLocation, [.. play.Destinations], attack is null ? [] : [.. play.Targets.Where(targetAt.ContainsKey).Select(hex => targetAt[hex])])),
        ];
    }

    /// <summary>
    /// What the game gives a summon on a board: the plays of its action, or, with nobody to focus on, a move left and the house rule, the way
    /// back to its owner.
    /// </summary>
    internal static (BuiltSituation Built, IReadOnlyList<MonsterMove> Plays, bool Returns) Turn(
        BoardGrid board,
        LiveBoard live,
        int summon,
        MonsterAction action,
        Func<BoardFigure, int> initiativeOf,
        int? owner)
    {
        var (built, plays) = Solve(board, live, summon, action, initiativeOf);
        if (!board.SummonsReturnToOwner || owner is not { } home || action.Move <= 0 || plays.Any(play => play.Focus >= 0))
            return (built, plays, false);

        var (back, toOwner) = Solve(board, WithOnlyTheOwner(live, home), summon, action with { Range = 0, Targets = 0 }, initiativeOf);
        return (back, toOwner, true);
    }

    /// <summary>
    /// The board the game moves a returning summon on: its owner is the only one to go to, and it makes no attack there. The monsters only
    /// stand in the way.
    /// </summary>
    private static LiveBoard WithOnlyTheOwner(LiveBoard live, int owner) => live with
    {
        Figures =
        [
            .. live.Figures.Select((figure, index) =>
                index == owner ? figure with { Role = FigureRole.Monster, Faction = "enemy", Conditions = [] }
                : figure.Role == FigureRole.Monster ? figure with { Faction = "neutral" }
                : figure),
        ],
    };

    /// <summary>The solver's situation for a summon on a board, and the plays it allows there.</summary>
    internal static (BuiltSituation Built, IReadOnlyList<MonsterMove> Plays) Solve(BoardGrid board, LiveBoard live, int summon, MonsterAction action, Func<BoardFigure, int> initiativeOf)
    {
        // The AI the game's monsters were found to follow, which the forecast uses too.
        var built = SituationBuilder.Build(new PreparedBoard(board), live, summon, action, MonsterRules.Observed, initiativeOf, ActingSide.Party);
        return (built, MonsterSolver.Solve(built.Situation));
    }

    /// <summary>The move and attack of a summon as the solver takes them. Muddle makes it attack with disadvantage, which the AI weighs.</summary>
    internal static MonsterAction ActionOf(BoardFigure summon, int move, bool flying, CardEffect? attack) =>
        new(move, attack?.Range ?? 0, attack is null ? 0 : 1, flying, Jumping: false, summon.Has("Muddle"), Teleport: false, new bool[MonsterAction.AoeSize]);

    /// <summary>
    /// The initiative of each monster, for the AI's tie-break: that of the card its class has drawn this round or shows face up (§3n), or the
    /// median of those its deck may still draw (the lower of two middle ones). A class with no known deck comes last. The figures asked
    /// about are of the round <paramref name="decks"/> are as of.
    /// </summary>
    public static Func<BoardFigure, int> MonsterInitiative(RulesDatabase rules, MonsterDeckTracker decks)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(decks);

        int? Of(int card) => rules.MonsterCards.TryGetValue(card, out var known) ? known.Initiative : null;

        return monster =>
        {
            if (decks.StateOf(monster.ClassId) is not { } deck)
                return FigureInitiative.Last;
            if (decks.CardOf(monster, decks.Round) is { } drawn && Of(drawn) is { } initiative)
                return initiative;
            var remaining = deck.Remaining.Select(Of).OfType<int>().Order().ToList();
            return remaining.Count == 0 ? FigureInitiative.Last : remaining[(remaining.Count - 1) / 2];
        };
    }
}
