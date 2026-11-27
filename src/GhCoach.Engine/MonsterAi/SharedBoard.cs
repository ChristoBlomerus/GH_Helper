using System.Collections.Concurrent;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// What the solver works out about one board that does not depend on which monster is acting, kept for the next monster on the same board:
/// the hex grid (with the distances and lines of sight it has worked out) and the travel graphs. A forecast solves a monster for each card
/// its deck may draw, all on one board, so without this every solve starts from nothing. Safe to use from several threads at once (the advisor
/// forecasts the boards of different pairs side by side): what is kept is only read once it is built, and a thread that builds an answer
/// another built a moment before has worked it out twice and no more.
/// </summary>
internal sealed class SharedBoard(HexGrid grid)
{
    private const char Character = 'C';
    private const char Ice = 'I';

    private readonly ConcurrentDictionary<TravelKey, List<(int Neighbor, int Traps, int Distance)>[]> _travelGraphs = new();
    private readonly ConcurrentDictionary<(TravelKey Travel, int Start), (int Traps, int Distance)[]> _travelScores = new();
    private readonly bool _hasIce = grid.Contents.Contains(Ice);

    public HexGrid Grid { get; } = grid;

    /// <summary>The travel graph for a monster that moves this way among these figures: built by <paramref name="build"/> the first time it is asked for.</summary>
    public List<(int Neighbor, int Traps, int Distance)>[] TravelGraph(
        bool flying,
        bool jumping,
        bool teleport,
        bool reversed,
        char[] figures,
        Func<List<(int Neighbor, int Traps, int Distance)>[]> build)
    {
        var key = new TravelKey(flying, jumping, teleport, reversed, FiguresThatMatter(figures));
        if (!_travelGraphs.TryGetValue(key, out var graph))
            _travelGraphs[key] = graph = build();
        return graph;
    }

    /// <summary>
    /// The cheapest travel from <paramref name="start"/> to every hex (to it, when <paramref name="reversed"/>) for a monster that moves this way
    /// among these figures, before any adjustment for where a jump ends: <paramref name="build"/> works it out the first time. Read only.
    /// </summary>
    public (int Traps, int Distance)[] TravelScores(
        bool flying,
        bool jumping,
        bool teleport,
        bool reversed,
        char[] figures,
        int start,
        Func<(int Traps, int Distance)[]> build)
    {
        var key = (new TravelKey(flying, jumping, teleport, reversed, FiguresThatMatter(figures)), start);
        if (!_travelScores.TryGetValue(key, out var scores))
            _travelScores[key] = scores = build();
        return scores;
    }

    /// <summary>Characters block the way, and that is all the figures do, except to a slide on ice, which stops at another monster (but not at the acting one's own hex).</summary>
    private string FiguresThatMatter(char[] figures) =>
        _hasIce ? new string(figures) : new string([.. figures.Select(figure => figure == Character ? Character : ' ')]);

    private readonly record struct TravelKey(bool Flying, bool Jumping, bool Teleport, bool Reversed, string Figures);
}
