using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>What another character's summon may kill on its turn: the chance for each monster it may, by <see cref="MonsterReply.KeyOf"/>.</summary>
internal sealed record OtherTurn(string OwnerClassId, BoardFigure Summon, ImmutableDictionary<string, double> Kills);

/// <summary>That another character's summon may kill a monster before you act, and the chance that it does: it acts first and kills.</summary>
internal sealed record OtherKill(BoardFigure Summon, string Monster, double Chance);

/// <summary>
/// Other characters' summons that may act before you (docs/phase-3-plan.md §3j, A7). They only take targets away: each monster one may kill
/// counts on your attacks for the chance it is still there. They give no figures, take no retaliate and nothing moves for them, and the
/// monsters' reply is worked out as though they weren't there (<see cref="Casualty.Elsewhere"/>).
/// </summary>
internal static class OtherSummons
{
    /// <summary>The chance of acting first when nothing says: a hand that is not listed.</summary>
    private const double Unlisted = 0.5;

    /// <summary>While the cards are chosen, every summon of another character has its turn to come.</summary>
    public static ImmutableArray<int> AtChoice(TurnState state, CommandRules commands) =>
        [.. Theirs(state, commands).Select(summon => summon.Index)];

    /// <summary>In a turn, those with a turn still to come: not made this round, and neither it nor its owner has started anything.</summary>
    public static ImmutableArray<int> InTurn(TurnState state, CommandRules commands, IReadOnlyList<JournalEvent> before, int round) =>
    [
        .. Theirs(state, commands)
            .Select(summon => summon.Owner)
            .Distinct(StringComparer.Ordinal)
            .SelectMany(owner => OpeningSummons.Waiting(state, commands, owner, before, round))
            .Order(),
    ];

    /// <summary>
    /// The chance each monster is still there for a card of its deck at an initiative, after the turns of <paramref name="turns"/>
    /// (docs/phase-3-plan.md §3i, item 12a): a summon that may kill it, for the chance <c>byThen</c> gives its owner of acting at or before
    /// that card, and the chances of living multiply.
    /// </summary>
    /// <param name="byThen">The chance the owner has acted by a monster at an initiative; a player goes first on a tie.</param>
    public static Func<string, int, double> Survives(ImmutableArray<OtherTurn> turns, Func<string, int, double> byThen) =>
        (monster, initiative) => turns.Aggregate(
            1.0,
            (alive, turn) => turn.Kills.TryGetValue(monster, out var kill) ? alive * (1 - (kill * byThen(turn.OwnerClassId, initiative))) : alive);

    /// <summary>While the cards are chosen, the share of the owner's hand at or below an initiative: 0.5 when the hand is not listed.</summary>
    public static double ChanceByAtChoice(IReadOnlyCollection<int> hand, int initiative) =>
        hand.Count == 0 ? Unlisted : (double)hand.Count(card => card <= initiative) / hand.Count;

    /// <summary>The share of the owner's hand with an initiative below your lead, an equal one counting half.</summary>
    /// <param name="hand">The initiatives of the cards the owner chooses from; empty when they are not listed.</param>
    public static double ChanceFirstAtChoice(IReadOnlyCollection<int> hand, int lead) =>
        hand.Count == 0 ? Unlisted : (hand.Count(card => card < lead) + (0.5 * hand.Count(card => card == lead))) / hand.Count;

    /// <summary>
    /// The turn of each of these summons on the board as it stands, each on its own, with its owner's modifier deck: what it may kill. It is
    /// played as your own summons' turns are (<see cref="OpeningSummons.TurnOf"/>), and only its kills are kept.
    /// </summary>
    public static ImmutableArray<OtherTurn> Played(
        TurnState start,
        ImmutableArray<int> summons,
        CommandRules commands,
        Func<string, ImmutableArray<DeckGroup>> deckOf,
        GreedyTurn.ExposureCache exposure) =>
    [
        .. summons.Select(index =>
        {
            var summon = start.Live.Figures[index];
            var owner = commands.Owners[summon.ClassId];
            var after = OpeningSummons.TurnOf(start.WithLive(start.Live, index), commands, deckOf(owner), exposure);
            return new OtherTurn(owner, summon, KillsBetween(start, after));
        }),
    ];

    /// <summary>
    /// The start with what their turns may have killed: each turn's kills counted for the chance <paramref name="chanceFirst"/> gives its
    /// owner of acting before you. On one monster the chances that it lives multiply.
    /// </summary>
    public static TurnState Before(TurnState start, ImmutableArray<OtherTurn> turns, Func<string, double> chanceFirst)
    {
        var kills = turns
            .SelectMany(turn =>
            {
                var first = chanceFirst(turn.OwnerClassId);
                return turn.Kills.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new OtherKill(turn.Summon, pair.Key, first * pair.Value));
            })
            .Where(kill => kill.Chance > 0)
            .ToImmutableArray();
        if (kills.IsEmpty)
            return start;

        var living = kills
            .GroupBy(kill => kill.Monster, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Aggregate(1.0, (alive, kill) => alive * (1 - kill.Chance)), StringComparer.Ordinal);

        var casualties = start.Casualties.ToBuilder();
        foreach (var (monster, alive) in living)
        {
            var standing = Monsters(start).First(figure => MonsterReply.KeyOf(figure) == monster);
            casualties[monster] = new Casualty(standing, 1 - alive, false) { TakenBefore = 1 - alive, Elsewhere = 1 - alive };
        }
        return start.WithCasualties(casualties.ToImmutable()).WithOtherKills(kills);
    }

    /// <summary>The chance a turn that took the board from <paramref name="start"/> to <paramref name="after"/> killed each monster it may have.</summary>
    private static ImmutableDictionary<string, double> KillsBetween(TurnState start, TurnState after)
    {
        var standing = Monsters(after).Select(MonsterReply.KeyOf).ToHashSet(StringComparer.Ordinal);
        return Monsters(start)
            .Select(MonsterReply.KeyOf)
            .Distinct(StringComparer.Ordinal)
            .Select(monster => (
                Monster: monster,
                Chance: after.Casualties.TryGetValue(monster, out var casualty) ? casualty.TakenBefore : standing.Contains(monster) ? 0.0 : 1.0))
            .Where(pair => pair.Chance > 0)
            .ToImmutableDictionary(pair => pair.Monster, pair => pair.Chance, StringComparer.Ordinal);
    }

    private static IEnumerable<BoardFigure> Monsters(TurnState state) => state.Live.Figures.Where(figure => figure.Role == FigureRole.Monster);

    private static IEnumerable<(int Index, string Owner)> Theirs(TurnState state, CommandRules commands)
    {
        for (var index = 0; index < state.Live.Figures.Length; index++)
        {
            var figure = state.Live.Figures[index];
            if (figure.Role == FigureRole.HeroSummon
                && commands.Summons.ContainsKey(figure.ClassId)
                && commands.Owners.TryGetValue(figure.ClassId, out var owner)
                && owner != state.Actor.ClassId)
                yield return (index, owner);
        }
    }
}
