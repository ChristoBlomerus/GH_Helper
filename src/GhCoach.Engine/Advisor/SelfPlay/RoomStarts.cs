using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>A room of a recorded scenario at its first card choice, which a self-play episode starts from.</summary>
/// <param name="Name">The journal and the round, which the report names it by.</param>
/// <param name="Map">The board as it was revealed then; what is behind a closed door stays unknown.</param>
/// <param name="Players">The characters' cards and modifier decks, as the selection line lists them.</param>
/// <param name="Before">The journal's lines before the card choice, which the monsters' decks are rebuilt from.</param>
public sealed record RoomStart(
    string Name,
    int Round,
    BoardMap Map,
    LiveBoard Board,
    ImmutableArray<LivePlayer> Players,
    IReadOnlyList<JournalEvent> Before)
{
    internal static bool IsEnemy(BoardFigure figure) => figure.Role == FigureRole.Monster && figure.Faction is "enemy" or "enemy2";
}

/// <summary>
/// Finds the room starts of recorded journals (docs/phase-3-party-plan.md §3x, decision 1): each scenario's first card choice, and the first
/// card choice after each door opening, where the board has an enemy and every character's cards are listed.
/// </summary>
public static class RoomStarts
{
    /// <summary>The room starts of several journals; a room two of them recorded alike is counted once, under the first.</summary>
    public static ImmutableArray<RoomStart> Of(IEnumerable<(string Journal, IReadOnlyList<JournalEvent> Events)> journals)
    {
        ArgumentNullException.ThrowIfNull(journals);
        return [.. journals.SelectMany(journal => Of(journal.Journal, journal.Events)).DistinctBy(KeyOf, StringComparer.Ordinal)];
    }

    /// <summary>The room starts of one journal, in the order they were played.</summary>
    public static ImmutableArray<RoomStart> Of(string journal, IReadOnlyList<JournalEvent> events)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(events);

        // The scenario each line belongs to: one journal holds every scenario of a launch of the game.
        var segmenter = new ScenarioSegmenter();
        var scenario = new int[events.Count];
        for (var index = 0; index < events.Count; index++)
        {
            segmenter.Add(events[index]);
            scenario[index] = segmenter.Current!.Index;
        }

        var rooms = ImmutableArray.CreateBuilder<RoomStart>();
        var revealed = new Dictionary<int, int>();
        foreach (var selection in RecordedSelections.Of(events))
        {
            var at = selection.EntriesBefore;
            if (MapAt(events, scenario, at) is not { } map)
                continue;
            // A scenario's first card choice, and after that each one the board has grown at: a door was opened.
            if (revealed.TryGetValue(scenario[at], out var hexes) && map.Hexes.Length <= hexes)
                continue;
            revealed[scenario[at]] = map.Hexes.Length;

            var players = LiveState.From(selection.Line).Players;
            if (!selection.Board.Figures.Any(RoomStart.IsEnemy) || players.Any(player => player.HandCards.Length < player.HandCount))
                continue;
            rooms.Add(new RoomStart($"{journal} round {selection.Round}", selection.Round, map, selection.Board, players, PlayedHistory.Before(events, at)));
        }
        return rooms.ToImmutable();
    }

    /// <summary>
    /// The board at the line: the last map line before it in its scenario, else the first after it, which is where a scenario's first one
    /// comes. A map of the scenario before is not it.
    /// </summary>
    private static BoardMap? MapAt(IReadOnlyList<JournalEvent> events, int[] scenario, int at)
    {
        for (var index = at - 1; index >= 0 && scenario[index] == scenario[at]; index--)
        {
            if (events[index].Kind == JournalKind.Map)
                return BoardMap.From(events[index]);
        }
        for (var index = at + 1; index < events.Count && scenario[index] == scenario[at]; index++)
        {
            if (events[index].Kind == JournalKind.Map)
                return BoardMap.From(events[index]);
        }
        return null;
    }

    /// <summary>What tells one room start from another: the figures, their health and the cards in hand.</summary>
    private static string KeyOf(RoomStart room) =>
        string.Join(
            '|',
            room.Board.Figures.Select(figure => $"{figure.ClassId}:{figure.X},{figure.Y}:{figure.Health}")
                .Concat(room.Players.Select(player => $"{player.ClassId}:{string.Join(',', player.HandCards)}"))
                .Append($"{room.Map.Hexes.Length}"));
}
