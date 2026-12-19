using System.Collections.Immutable;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor;

/// <summary>One commanded summon's play, with the board it is made from and the shields then up.</summary>
internal sealed record CommandedMove(TurnState From, Play Play, PlayValue Value, ImmutableDictionary<string, double> Shields);

/// <summary>One way a half's commands can go: each commanded summon's play in order, and the board and shields they leave.</summary>
/// <param name="State">The board after them, with the character who commands acting again.</param>
/// <param name="CommandsOthers">A command could have picked a figure whose play is not priced: a monster, or another character.</param>
internal sealed record CommandWay(ImmutableArray<CommandedMove> Moves, TurnState State, ImmutableDictionary<string, double> Shields, bool CommandsOthers);

/// <summary>
/// The ways a half's commands can go, which the turn search weighs so that one that sets up the other half is not lost for doing less at the
/// moment (docs/phase-3-plan.md §3j, B3). For each command, each summon it may pick offers its best plays that differ, and after each
/// summon the best ways are kept: the best of every choice of summons first, so none is left out, then the most worth. The ways that push
/// and those that don't are each kept so (§3j, C6): a push's many end hexes never take the places of the ways without one.
/// </summary>
/// <remarks>
/// Plays worth the same are told apart by the help they give, then by how many enemies the summon ends next to where its pushes leave
/// them, which is what a command after this one can use, and then by whether it stays put.
/// </remarks>
internal static class CommandChoices
{
    /// <summary>The most ways kept after each summon of each command, of those that push and of those that don't; the greedy way is weighed besides.</summary>
    internal const int Kept = 8;

    /// <summary>The decimals two worths must agree to for what else tells the plays apart to count.</summary>
    private const int WorthDigits = 9;

    /// <summary>A way part of the way through the commands: its moves so far, the board and shields they leave, and what they are worth.</summary>
    private sealed record Partial(ImmutableArray<CommandedMove> Moves, TurnState State, ImmutableDictionary<string, double> Shields, double Worth, bool Others)
    {
        /// <summary>Which summons were commanded, in order: ways that differ in this are different choices.</summary>
        public string Picked => string.Join(',', Moves.Select(move => move.From.ActorIndex));
    }

    /// <summary>The ways the commands of <paramref name="effects"/> can go on <paramref name="after"/>, the greedy one first.</summary>
    /// <param name="after">The board after the half's own abilities, with the character who commands acting.</param>
    /// <param name="shields">The shields up when the commands are made.</param>
    /// <param name="expected">What the monsters are expected to do, for pricing plays whose worth rests on it.</param>
    /// <param name="greedy">The way the greedy baseline takes, which is always among them.</param>
    internal static ImmutableArray<CommandWay> Of(
        TurnState after,
        ImmutableArray<CardEffect> effects,
        CommandRules commands,
        ImmutableArray<DeckGroup> deck,
        ImmutableDictionary<string, double> shields,
        Lazy<Expected> expected,
        CommandWay greedy)
    {
        var character = after.ActorIndex;
        List<Partial> ways = [new([], after, shields, 0, false)];
        foreach (var command in LegalPlays.PlayedBy(effects).Where(effect => effect.Type == Command.Type))
        {
            ways = Best([.. ways.SelectMany(way => Commanding(way, command, character, commands, deck, expected))], way => way);
        }

        var greedyBoard = BoardOf(greedy.State, greedy.Shields);
        return
        [
            greedy,
            .. ways
                .Where(way => BoardOf(way.State, way.Shields) != greedyBoard)
                .Select(way => new CommandWay(way.Moves, way.State.WithLive(way.State.Live, character), way.Shields, way.Others)),
        ];
    }

    /// <summary>What a way's plays are worth, each priced on the board it is made from.</summary>
    internal static double Worth(CommandWay way, Lazy<Expected> expected) =>
        way.Moves.Sum(move => WorthOf(move.From, move.Value, move.Shields, expected));

    /// <summary>The ways one command can go from <paramref name="start"/>, with as many of the summons it reaches as it takes.</summary>
    private static List<Partial> Commanding(
        Partial start,
        CardEffect command,
        int character,
        CommandRules commands,
        ImmutableArray<DeckGroup> deck,
        Lazy<Expected> expected)
    {
        var pick = commands.PickedBy(command, start.State.WithLive(start.State.Live, character));
        List<(Partial Way, ImmutableList<int> Waiting)> partial = [(start with { Others = start.Others || pick.CanPickOthers }, [.. pick.Figures])];
        for (var taken = 0; taken < pick.Most && partial.Any(one => !one.Waiting.IsEmpty); taken++)
        {
            var expanded = new List<(Partial Way, ImmutableList<int> Waiting)>();
            foreach (var (way, waiting) in partial)
            {
                if (waiting.IsEmpty)
                {
                    expanded.Add((way, waiting));
                    continue;
                }
                // When it takes every summon left, they act in the live line's order, as the greedy way has them.
                IEnumerable<int> choices = waiting.Count <= pick.Most - taken ? [waiting[0]] : waiting;
                foreach (var summon in choices)
                    expanded.AddRange(Plays(way, summon, character, command, commands, deck, expected).Select(next => (next, waiting.Remove(summon))));
            }

            partial = Best(expanded, one => one.Way);
        }
        return [.. partial.Select(one => one.Way)];
    }

    /// <summary>The best plays of the figure at <paramref name="summon"/> that differ, each added to <paramref name="way"/>.</summary>
    /// <param name="character">The commanding character's index, whose deck is <paramref name="deck"/>.</param>
    private static IEnumerable<Partial> Plays(
        Partial way,
        int summon,
        int character,
        CardEffect command,
        CommandRules commands,
        ImmutableArray<DeckGroup> deck,
        Lazy<Expected> expected)
    {
        var state = way.State.WithLive(way.State.Live, summon);
        var nested = commands.PlayedBy(command, state.Actor);
        var drawn = commands.DeckFor(way.State.WithLive(way.State.Live, character), summon, deck);
        var weighing = new PlayWeighing(state, way.Shields, expected);
        var ranked = PlayValues.OfEach(state, nested, drawn)
            .Select(priced => (priced.Play, priced.Value, Worth: weighing.Of(priced.Value)))
            .GroupBy(priced => TurnSearch.EffectKey(priced.Play, priced.Value))
            .Select(same => same.MaxBy(priced => priced.Worth))
            .OrderByDescending(priced => Math.Round(priced.Worth, WorthDigits))
            .ThenByDescending(priced => GreedyTurn.HelpUsed(priced.Value))
            .ThenByDescending(priced => EnemiesNextTo(state, priced.Value, priced.Play.EndHex))
            .ThenBy(priced => priced.Play.EndHex == state.ActorHex ? 0 : 1);
        return KeptOfEachKind(ranked, priced => !priced.Value.Pushed.IsEmpty)
            .Select(priced => new Partial(
                way.Moves.Add(new CommandedMove(state, priced.Play, priced.Value, way.Shields)),
                HypotheticalBoard.Next(state, priced.Value),
                GreedyTurn.Shielded(way.Shields, state, priced.Value),
                way.Worth + priced.Worth,
                way.Others));
    }

    /// <summary>The first <see cref="Kept"/> of <paramref name="ranked"/> that push nothing and the first <see cref="Kept"/> that push.</summary>
    private static IEnumerable<T> KeptOfEachKind<T>(IEnumerable<T> ranked, Func<T, bool> pushes)
    {
        var (plain, pushing) = (0, 0);
        foreach (var item in ranked)
        {
            if (pushes(item) ? ++pushing <= Kept : ++plain <= Kept)
                yield return item;
        }
    }

    /// <summary>The best ways that leave different boards, those that push nothing first: <see cref="BestOfAKind"/> of them, then of those that push.</summary>
    private static List<T> Best<T>(List<T> items, Func<T, Partial> wayOf) =>
    [
        .. items
            .GroupBy(item => $"{BoardOf(wayOf(item).State, wayOf(item).Shields)}|{wayOf(item).Picked}", StringComparer.Ordinal)
            .Select(same => same.MaxBy(item => wayOf(item).Worth)!)
            .GroupBy(item => wayOf(item).Moves.Any(move => !move.Value.Pushed.IsEmpty))
            .OrderBy(kind => kind.Key)
            .SelectMany(kind => BestOfAKind(kind, wayOf)),
    ];

    /// <summary>
    /// The best <see cref="Kept"/> of <paramref name="different"/>: first the best of each choice of summons, then the most worth, and of
    /// equals those their choice puts higher, so ties are shared among the choices.
    /// </summary>
    private static IEnumerable<T> BestOfAKind<T>(IEnumerable<T> different, Func<T, Partial> wayOf)
    {
        var ranked = different
            .GroupBy(item => wayOf(item).Picked, StringComparer.Ordinal)
            .SelectMany(choice => choice.OrderByDescending(item => Math.Round(wayOf(item).Worth, WorthDigits)).Select((item, place) => (Item: item, Place: place)));
        return ranked
            .OrderBy(one => one.Place == 0 ? 0 : 1)
            .ThenByDescending(one => Math.Round(wayOf(one.Item).Worth, WorthDigits))
            .ThenBy(one => one.Place)
            .Take(Kept)
            .Select(one => one.Item);
    }

    private static string BoardOf(TurnState state, ImmutableDictionary<string, double> shields) => TurnSearch.BoardKey(state, shields);

    private static double WorthOf(TurnState state, PlayValue value, ImmutableDictionary<string, double> shields, Lazy<Expected> expected) =>
        GreedyTurn.Benefit(state, value, GreedyTurn.AsksTheMonsters(state, value) ? expected.Value : null, shields);

    /// <summary>The enemies next to <paramref name="hex"/> where the play's pushes leave them: a push that puts one there sets up an attack on all.</summary>
    private static int EnemiesNextTo(TurnState state, PlayValue value, int hex) =>
        Enumerable.Range(0, state.Live.Figures.Length)
            .Count(figure => state.SideOf(figure) == Side.Foe
                && state.Grid.IsAdjacent(hex, value.Pushed.LastOrDefault(push => push.Figure == figure)?.To ?? state.HexOf(figure)));
}
