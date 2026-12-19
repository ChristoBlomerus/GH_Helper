using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Advisor.Timing;

/// <summary>The side of a lead a split deck is on in one case: whether its monsters came first.</summary>
public sealed record DeckSide(string Deck, bool First);

/// <summary>One way the split decks may fall at a lead, and the board the turn starts on then.</summary>
/// <param name="Splits">Each split deck's side, in deck name order; none when nothing is split.</param>
/// <param name="Weight">The case's chance: the product of each split deck's chance of being on its side, as each draws its own card.</param>
/// <param name="Opening">The board with the monsters of the decks that come first in this case moved.</param>
public sealed record LeadCase(ImmutableArray<DeckSide> Splits, double Weight, OpeningBoard Opening);

/// <summary>
/// The cases a lead's turn is searched in (docs/phase-3-plan.md §3l, L3). A deck with a chance of coming first from a quarter to three
/// quarters is split when its monsters would stand somewhere else if it did: the turn then has a board for each way. At most two decks are
/// split, those closest to even chance. Every other deck comes first when that is likelier than not, as on <see cref="OpeningBoard"/>'s
/// one board.
/// </summary>
public static class LeadCases
{
    private const int MostDecks = 2;

    // Splitting every unsure deck that would move took the card choice past its 3 s (gate 2), so the design's narrower range is used.
    private const double LowestSplitChance = 0.25;
    private const double HighestSplitChance = 0.75;

    /// <summary>
    /// The cases of <paramref name="lead"/>, likeliest first, with weights that add up to 1; of two as likely, the one with fewer decks on
    /// their less likely side comes first, and a deck at even chance counts as likelier to come later.
    /// </summary>
    /// <param name="forecast">The forecast of <paramref name="board"/>, as <see cref="OpeningBoard.For"/> takes it.</param>
    /// <param name="solve">A monster's cards solved again on a board, as <see cref="OpeningBoard.For"/> takes it.</param>
    public static ImmutableArray<LeadCase> Of(LiveBoard board, MonsterReply forecast, Lead lead, Func<LiveBoard, int, MonsterByCard?>? solve = null)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(forecast);
        ArgumentNullException.ThrowIfNull(lead);

        var likelier = lead.Decks.Keys.Where(deck => OpeningBoard.IsLikelierFirst(lead, deck)).ToImmutableHashSet(StringComparer.Ordinal);
        var openings = new Dictionary<string, OpeningBoard>(StringComparer.Ordinal);
        OpeningBoard OpeningWith(ImmutableHashSet<string> first)
        {
            var key = string.Join(';', first.Order(StringComparer.Ordinal));
            if (!openings.TryGetValue(key, out var opening))
                openings[key] = opening = OpeningBoard.For(board, forecast, lead, solve, first.Contains);
            return opening;
        }

        bool Moves(string deck) => !StandAlike(OpeningWith(likelier.Add(deck)), OpeningWith(likelier.Remove(deck)));

        // Ordered before they are tried, so that no board is worked out for a deck two others come ahead of.
        string[] split =
        [
            .. lead.Decks
                .Where(deck => deck.Value.Chance is >= LowestSplitChance and <= HighestSplitChance)
                .OrderBy(deck => FromEven(deck.Value))
                .ThenBy(deck => deck.Key, StringComparer.Ordinal)
                .Select(deck => deck.Key)
                .Where(Moves)
                .Take(MostDecks)
                .Order(StringComparer.Ordinal),
        ];

        return
        [
            .. EverySides(split)
                .Select(sides => (
                    Sides: sides,
                    Weight: sides.Aggregate(1.0, (weight, side) => weight * (side.First ? lead.ChanceOf(side.Deck) : 1 - lead.ChanceOf(side.Deck))),
                    Unlikely: sides.Count(side => side.First != likelier.Contains(side.Deck))))
                .OrderByDescending(entry => entry.Weight)
                .ThenBy(entry => entry.Unlikely)
                .Select(entry => new LeadCase(
                    entry.Sides,
                    entry.Weight,
                    OpeningWith(entry.Sides.Aggregate(likelier, (first, side) => side.First ? first.Add(side.Deck) : first.Remove(side.Deck))))),
        ];
    }

    /// <summary>How far a deck is from even chance, from its whole numbers so that two decks as far from it as each other compare equal.</summary>
    private static double FromEven(DeckSplit split) => Math.Abs((2.0 * split.Below) - split.Left) / split.Left;

    private static bool StandAlike(OpeningBoard one, OpeningBoard other) =>
        one.Board.Figures.Select(figure => (figure.X, figure.Y)).SequenceEqual(other.Board.Figures.Select(figure => (figure.X, figure.Y)));

    /// <summary>Every way the decks can fall; one with no sides when there are none.</summary>
    private static IEnumerable<ImmutableArray<DeckSide>> EverySides(IEnumerable<string> decks) =>
        decks.Aggregate(
            (IEnumerable<ImmutableArray<DeckSide>>)[[]],
            (ways, deck) => ways.SelectMany(way => new[] { way.Add(new DeckSide(deck, true)), way.Add(new DeckSide(deck, false)) }));
}
