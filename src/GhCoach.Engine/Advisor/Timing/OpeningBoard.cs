using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor.Timing;

/// <summary>
/// The board a character that leads at an initiative starts its turn on (docs/phase-3-plan.md §3i, decision 8): one board, by the likelier
/// case. A kind more likely than not to act first has had its turn, and its monsters stand where its cards below the lead most often take
/// them; a kind at even chance or below stays where it is. The damage expected before the turn comes off the party's health.
/// </summary>
/// <param name="Board">The figures as the turn finds them, in the same order as before.</param>
/// <param name="Acted">
/// The keys (<see cref="MonsterReply.KeyOf"/>, which a monster keeps when it moves) of every monster of a kind that comes first, moved or
/// not: they count as having had their turn.
/// </param>
public sealed record OpeningBoard(LiveBoard Board, ImmutableHashSet<string> Acted)
{
    private const double EvenChance = 0.5;

    /// <param name="reply">The forecast of <paramref name="board"/>, with each monster's cards and where they take it (<see cref="CardPart.Ends"/>).</param>
    /// <param name="solve">
    /// A monster's cards solved again on a board, by its place among the figures, with their ends: each monster moves as the board stands
    /// when its turn comes, past the ones that moved before it. Null, or nothing for a monster, goes by <paramref name="reply"/>.
    /// </param>
    /// <param name="comesFirst">
    /// Whether the kind whose deck it is comes first (§3l, L2); by default, when it is likelier than not. A kind with no card below the lead
    /// never does.
    /// </param>
    public static OpeningBoard For(
        LiveBoard board, MonsterReply reply, Lead lead, Func<LiveBoard, int, MonsterByCard?>? solve = null, Func<string, bool>? comesFirst = null)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(reply);
        ArgumentNullException.ThrowIfNull(lead);

        var first = comesFirst ?? (deck => IsLikelierFirst(lead, deck));
        var figures = board.Figures;
        var acted = ImmutableHashSet.CreateBuilder<string>(StringComparer.Ordinal);
        foreach (var (index, key, forecast) in ComingFirst(board, reply, lead, first))
        {
            var standing = figures[index];
            var cards = solve?.Invoke(board with { Figures = figures }, index) ?? forecast;
            var (x, y) = EndsBelow(cards, lead).FirstOrDefault(tile => !IsTaken(figures, tile, index), (standing.X, standing.Y));
            figures = figures.SetItem(index, standing with { X = x, Y = y });
            acted.Add(key);
        }
        return new OpeningBoard(board with { Figures = figures }, acted.ToImmutable());
    }

    /// <summary>Whether the kind whose deck it is comes first on the one board a lead starts from: when that is likelier than not.</summary>
    internal static bool IsLikelierFirst(Lead lead, string deck) => lead.ChanceOf(deck) > EvenChance;

    /// <summary>
    /// The board with the damage expected before the turn taken off the party's health, rounded and never below 1, so that a heal has room.
    /// The forecast tells figures apart by class alone, so figures of one class share their class's damage evenly.
    /// </summary>
    public OpeningBoard Hurt(IReadOnlyDictionary<string, double> takenByClass)
    {
        ArgumentNullException.ThrowIfNull(takenByClass);
        var ofClass = Board.Figures.Where(SituationBuilder.IsTarget).CountBy(figure => figure.ClassId).ToDictionary(StringComparer.Ordinal);

        BoardFigure Hurt(BoardFigure figure)
        {
            if (!SituationBuilder.IsTarget(figure) || figure.Health <= 0)
                return figure;
            var share = (int)Math.Round(takenByClass.GetValueOrDefault(figure.ClassId) / ofClass[figure.ClassId], MidpointRounding.AwayFromZero);
            return share <= 0 ? figure : figure with { Health = Math.Max(1, figure.Health - share) };
        }

        return this with { Board = Board with { Figures = [.. Board.Figures.Select(Hurt)] } };
    }

    /// <summary>
    /// The monsters of the kinds that come first, in the order they move: the kind with the lowest card below the lead first, elites before
    /// normals, then in the order the board lists them.
    /// </summary>
    private static IEnumerable<(int Index, string Key, MonsterByCard Cards)> ComingFirst(LiveBoard board, MonsterReply reply, Lead lead, Func<string, bool> comesFirst)
    {
        if (reply.Cards is not { } cards)
            return [];

        return board.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(entry => entry.Figure.Role == FigureRole.Monster)
            .Select(entry => (entry.Index, Key: MonsterReply.KeyOf(entry.Figure)))
            .Where(entry => cards.TryGetValue(entry.Key, out var own) && comesFirst(own.Deck) && own.Parts.Any(part => part.Initiative < lead.Initiative))
            .Select(entry => (entry.Index, entry.Key, Cards: cards[entry.Key]))
            .OrderBy(entry => entry.Cards.Parts.Where(part => part.Initiative < lead.Initiative).Min(part => part.Initiative))
            .ThenBy(entry => entry.Cards.Deck, StringComparer.Ordinal)
            .ThenBy(entry => MonsterReply.ClassOf(entry.Key) == entry.Cards.Deck ? 1 : 0)
            .ThenBy(entry => entry.Index);
    }

    /// <summary>The tiles the cards below the lead take the monster to, likeliest first; each card is as likely as the others.</summary>
    private static IEnumerable<(int X, int Y)> EndsBelow(MonsterByCard cards, Lead lead) =>
        cards.Parts
            .Where(part => part.Initiative < lead.Initiative)
            .SelectMany(part => part.Ends)
            .GroupBy(end => (end.X, end.Y))
            .OrderByDescending(tile => tile.Sum(end => end.Share))
            .ThenBy(tile => tile.Key.Y)
            .ThenBy(tile => tile.Key.X)
            .Select(tile => tile.Key);

    private static bool IsTaken(ImmutableArray<BoardFigure> figures, (int X, int Y) tile, int mover) =>
        figures.Where((other, index) => index != mover && other.X == tile.X && other.Y == tile.Y).Any();
}
