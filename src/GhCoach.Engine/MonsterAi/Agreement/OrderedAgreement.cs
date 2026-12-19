using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>How often the likeliest tile given each monster still to act at a character's turn was where its own turn left it.</summary>
/// <param name="Moments">The character turns counted.</param>
/// <param name="Compared">The monsters whose end was followed, over those turns; one that waited through several is counted at each.</param>
/// <param name="Today">Hits with no card known: each monster on its own, over the cards its deck may draw.</param>
/// <param name="Alone">Hits with each monster's card known, each monster on its own.</param>
/// <param name="Ordered">Hits with the cards known and the monsters played in turn (<see cref="OrderedForecast"/>).</param>
public sealed record OrderedTally(int Moments, int Compared, int Today, int Alone, int Ordered)
{
    public static OrderedTally None { get; } = new(0, 0, 0, 0, 0);

    public OrderedTally Add(OrderedTally other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new(Moments + other.Moments, Compared + other.Compared, Today + other.Today, Alone + other.Alone, Ordered + other.Ordered);
    }
}

/// <summary>
/// Measures the ordered forecast against a journal (docs/phase-3-completion-plan.md §3n, N5). A journal written before the plugin gave each
/// monster's card has none at a character's turn, so each is read from the rest of the round, as the plugin now says it then. Only this
/// measurement looks ahead; the advice never does.
/// </summary>
public static class OrderedAgreement
{
    public static OrderedTally Run(IReadOnlyList<JournalEvent> entries, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(rules);

        var tally = OrderedTally.None;
        foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(entries)))
        {
            if (turn.Start.Map is not { } map)
                continue;

            var before = PlayedHistory.Before(entries, turn.Start.EntriesBefore);
            var rest = entries.Skip(turn.Start.EntriesBefore).TakeWhile(entry => entry.Round < 1 || entry.Round == turn.Round).ToList();
            var decks = MonsterDeckTracker.From(rules, before, turn.Round);
            var later = MonsterDeckTracker.From(rules, [.. before, .. rest], turn.Round);
            var board = WithCardsOfTheRound(turn.Start.Before with { Round = turn.Round }, decks, later);
            tally = tally.Add(Moment(rules, map, board, decks, MonsterTurnExtractor.Extract(rest)));
        }
        return tally;
    }

    /// <summary>One character's turn: the monsters of <paramref name="board"/> still to act against the turns they then took.</summary>
    internal static OrderedTally Moment(RulesDatabase rules, BoardMap map, LiveBoard board, MonsterDeckTracker decks, IReadOnlyList<RecordedMonsterTurn> later)
    {
        if (!OrderedForecast.Applies(rules, board, decks))
            return OrderedTally.None;

        var ai = MonsterRules.Observed;
        var hidden = board with { Figures = [.. board.Figures.Select(figure => figure with { Card = null })] };
        var ordered = LikeliestTiles(OrderedForecast.Forecast(rules, map, WithStandeesOfTheRound(board, later), decks, ai));
        var alone = LikeliestTiles(ThreatForecaster.Forecast(rules, map, board, decks, ai, ends: true));
        var today = LikeliestTiles(ThreatForecaster.Forecast(rules, map, hidden, decks, ai, ends: true));

        var tally = OrderedTally.None with { Moments = 1 };
        foreach (var (monster, tile) in ordered)
        {
            if (Ended(board.Figures[monster], later)?.Tile is not { } ended)
                continue;

            tally = tally.Add(new OrderedTally(0, 1, today.GetValueOrDefault(monster) == ended ? 1 : 0, alone.GetValueOrDefault(monster) == ended ? 1 : 0, tile == ended ? 1 : 0));
        }
        return tally;
    }

    /// <summary>
    /// The game orders the monsters of a kind by their standee numbers, which a journal written before the plugin gave them (§3m) lacks, so
    /// the order they then acted in stands for the numbers.
    /// </summary>
    private static LiveBoard WithStandeesOfTheRound(LiveBoard board, IReadOnlyList<RecordedMonsterTurn> later) =>
        board with
        {
            Figures =
            [
                .. board.Figures.Select(figure => figure.Role == FigureRole.Monster && figure.Standee is null && Ended(figure, later) is { } end
                    ? figure with { Standee = end.Turn }
                    : figure),
            ],
        };

    /// <summary>
    /// The board with each monster still to act showing the card its class plays later in the round. One whose class plays none, killed
    /// before its turn or past the end of the journal, is taken off.
    /// </summary>
    private static LiveBoard WithCardsOfTheRound(LiveBoard board, MonsterDeckTracker decks, MonsterDeckTracker later) =>
        board with
        {
            Figures =
            [
                .. board.Figures
                    .Select(figure => figure.Role == FigureRole.Monster && decks.StateOf(figure.ClassId) is { DrawnThisRound: null }
                        ? figure with { Card = later.StateOf(figure.ClassId)?.DrawnThisRound }
                        : figure with { Card = null })
                    .Where(figure => figure.Card is not null || figure.Role != FigureRole.Monster || figure.Faction != "enemy" || decks.StateOf(figure.ClassId) is not { DrawnThisRound: null }),
            ],
        };

    /// <summary>The tile each monster's cards most often take it to, the lowest hex of equally likely ones, by its place among the figures.</summary>
    private static Dictionary<int, (int X, int Y)> LikeliestTiles(ThreatForecast forecast) =>
        forecast.ByCard.ToDictionary(
            monster => monster.Figure,
            monster => monster.Parts
                .SelectMany(part => part.Ends)
                .GroupBy(end => (end.X, end.Y))
                .OrderByDescending(tile => Math.Round(tile.Sum(end => end.Share), 9))
                .ThenBy(tile => tile.Key.Y)
                .ThenBy(tile => tile.Key.X)
                .Select(tile => (tile.Key.X, tile.Key.Y))
                .First());

    /// <summary>
    /// Where the monster's turn left it and which of <paramref name="turns"/> it was; null when its turn is not found, as when it was moved
    /// or killed first. A live line gives no ids, so a monster is known by its tile: the turn that moved a monster of its class off it, or
    /// else one in which none of its class moved.
    /// </summary>
    private static ((int X, int Y) Tile, int Turn)? Ended(BoardFigure monster, IReadOnlyList<RecordedMonsterTurn> turns)
    {
        var tile = (monster.X, monster.Y);
        int? stayed = null;
        for (var index = 0; index < turns.Count; index++)
        {
            var turn = turns[index];
            if (turn.ClassId != monster.ClassId || turn.After is null)
                continue;

            var candidates = turn.Before.Figures
                .Select((figure, place) => (Figure: figure, Index: place))
                .Where(pair => pair.Figure.Role == FigureRole.Monster && pair.Figure.ClassId == turn.ClassId && pair.Figure.Faction == "enemy")
                .ToList();
            var actors = AgreementHarness.Resolve(turn, candidates, out var end, out _);
            if (monster.Guid.Length > 0 && turn.Guid == monster.Guid && actors.Count == 1)
                return (end ?? (actors[0].Figure.X, actors[0].Figure.Y), index);
            if (!actors.Any(actor => (actor.Figure.X, actor.Figure.Y) == tile))
                continue;
            if (end is { } moved)
                return (moved, index);
            stayed ??= index;
        }
        return stayed is { } stood ? (tile, stood) : null;
    }
}
