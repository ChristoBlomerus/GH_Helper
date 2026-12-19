using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi.Agreement;

/// <summary>
/// The initiative the monster AI's focus tie-break sees for a player or a hero summon (lower acts first).
/// A player acts at the initiative of the first card chosen this round, or at the one shown when its cards are hidden, and last when long
/// resting or not yet chosen.
/// A hero summon acts right beside its owner's turn, so it takes the owner's initiative: on a real journal the Bear's turn came next to
/// its owner's every round, and giving it the last place made the solver pick the wrong target in 7 of 26 turns.
/// </summary>
public static class FigureInitiative
{
    /// <summary>Acts after everyone: long resting, no card chosen yet, an owner that cannot be found, or a monster.</summary>
    public const int Last = 99;

    private const string ClassIdSuffix = "ID";

    public static int Of(RulesDatabase rules, IReadOnlyList<BoardFigure> board, BoardFigure figure)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(figure);

        return figure.Role switch
        {
            FigureRole.Player => OfPlayer(rules, figure),
            FigureRole.HeroSummon => OwnerOf(rules, board, figure) is { } owner ? OfPlayer(rules, owner) : Last,
            _ => Last,
        };
    }

    private static int OfPlayer(RulesDatabase rules, BoardFigure player)
    {
        if (player.LongResting)
            return Last;
        if (player.CardsPlayed.Length > 0)
            return rules.AbilityCards.TryGetValue(player.CardsPlayed[0], out var card) ? card.Initiative : Last;
        // A character whose cards are hidden (an ally, in co-op) shows its initiative once the cards are revealed.
        return player.ShownInitiative ?? Last;
    }

    /// <summary>
    /// The live line does not say who owns a summon, so the rules do: the class whose card makes it (<see cref="SummonOwners"/>; the Nail
    /// Sphere comes from the Summoner's Endless Spikes). Failing that, a summon's class id often starts with its owner's
    /// (<c>BeastTyrantBearID</c> belongs to <c>BeastTyrantID</c>); with several matches the longest class name wins.
    /// </summary>
    private static BoardFigure? OwnerOf(RulesDatabase rules, IReadOnlyList<BoardFigure> board, BoardFigure summon)
    {
        if (SummonOwners.Of(rules).TryGetValue(summon.ClassId, out var ownerClass)
            && board.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == ownerClass) is { } owner)
            return owner;

        var summonStem = Stem(summon.ClassId);
        return board
            .Where(figure => figure.Role == FigureRole.Player && summonStem.StartsWith(Stem(figure.ClassId), StringComparison.Ordinal))
            .OrderByDescending(figure => figure.ClassId.Length)
            .FirstOrDefault();
    }

    private static string Stem(string classId) =>
        classId.EndsWith(ClassIdSuffix, StringComparison.Ordinal) ? classId[..^ClassIdSuffix.Length] : classId;
}
