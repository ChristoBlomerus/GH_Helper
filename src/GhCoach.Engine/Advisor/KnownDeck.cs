using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// The cards a character may be playing from, estimated one way everywhere (docs/phase-4-plan.md §4d D3). A character whose cards the line
/// lists has them: its hand and the cards chosen for the round. One whose cards are hidden has the cards of its class up to its level, less
/// those seen face up in its discard, lost and board piles, and the cards it chose already. Its hand is some of those, as many as the line
/// counts (<see cref="ChanceInHand"/>).
/// </summary>
internal static class KnownDeck
{
    /// <summary>The level of the cards every character starts with, and of those it may swap in from the start.</summary>
    private const string FirstLevel = "1";

    private const string Spare = "X";

    /// <summary>A character's level on the board; 0 when it is not there, which reaches only the level 1 and spare cards.</summary>
    public static int LevelOf(LiveBoard? board, string classId) =>
        board?.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == classId)?.Level ?? 0;

    /// <summary>The cards the character may play from now: its hand and chosen cards, or, with its cards hidden, <see cref="Candidates"/>.</summary>
    public static ImmutableArray<AbilityCard> Held(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, int level) =>
        player.CardsHidden ? Candidates(cards, player, level) : Known(cards, player.HandCards.Concat(player.RoundCards));

    /// <summary>The cards in the character's hand, for what it may play after this round's cards: its hand, or, with its cards hidden, <see cref="Candidates"/>.</summary>
    public static ImmutableArray<AbilityCard> InHand(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, int level) =>
        player.CardsHidden ? Candidates(cards, player, level) : Known(cards, player.HandCards);

    /// <summary>The cards of the character's class that its hand may hold: those up to its level that no face-up pile shows.</summary>
    public static ImmutableArray<AbilityCard> Candidates(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, int level)
    {
        var seen = Seen(player).ToHashSet();
        return
        [
            .. cards.Values
                .Where(card => card.ClassId == player.ClassId && IsInReach(card.Level, level) && !seen.Contains(card.Id))
                .OrderBy(card => card.Id),
        ];
    }

    /// <summary>
    /// Every card the character has, as far as the line says: with its cards listed, the hand, the round's cards and the three face-up piles;
    /// with them hidden, the candidates for its hand and the cards seen.
    /// </summary>
    public static ImmutableArray<AbilityCard> Everything(IReadOnlyDictionary<int, AbilityCard> cards, LivePlayer player, int level) =>
    [
        .. (player.CardsHidden ? Candidates(cards, player, level) : Known(cards, player.HandCards.Concat(player.RoundCards)))
            .Concat(Known(cards, Seen(player)))
            .DistinctBy(card => card.Id),
    ];

    /// <summary>
    /// How likely one of the <paramref name="candidates"/> is to be in a hidden character's hand: its hand's size over theirs. A character whose
    /// cards are listed has the cards it has, so 1.
    /// </summary>
    public static double ChanceInHand(LivePlayer player, int candidates) =>
        player.CardsHidden && candidates > 0 ? Math.Min(1.0, player.HandCount / (double)candidates) : 1.0;

    /// <summary>The cards any player can see: the discard, lost and board piles, and the cards chosen for the round.</summary>
    private static IEnumerable<int> Seen(LivePlayer player) => player.DiscardCards.Concat(player.LostCards).Concat(player.ActiveCards).Concat(player.RoundCards);

    private static ImmutableArray<AbilityCard> Known(IReadOnlyDictionary<int, AbilityCard> cards, IEnumerable<int> ids) =>
        [.. ids.Where(cards.ContainsKey).Select(id => cards[id])];

    private static bool IsInReach(string cardLevel, int level) =>
        cardLevel is FirstLevel or Spare
        || (int.TryParse(cardLevel, NumberStyles.None, CultureInfo.InvariantCulture, out var needed) && needed >= 1 && needed <= level);
}
