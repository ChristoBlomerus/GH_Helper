using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>
/// The turns a character's cards pay for if one of them is played to bring lost cards back (docs/phase-4-play-plan.md §4m M4). Pace's plain
/// figure assumes no lost card ever returns; this is the same count with the best such card played at the best moment, shown only when it
/// is higher. It needs the card where the live line lists it (in hand, among this round's cards or in the discard pile) and at least one
/// card in the lost pile that can come back.
/// </summary>
internal static class PaceRecoveryBuilder
{
    public static PaceRecovery? Of(RulesDatabase? rules, LivePlayer player, int hand, int discard, int turnsLeft)
    {
        if (rules is null)
            return null;
        var lost = RecoverableLost(rules, player);
        if (lost == 0)
            return null;

        var places = new (ImmutableArray<int> Cards, RecoveryCardAt At, int Count)[]
        {
            (player.HandCards, RecoveryCardAt.InHand, player.HandCount),
            (player.RoundCards, RecoveryCardAt.ThisRound, player.RoundCount),
            (player.DiscardCards, RecoveryCardAt.InDiscard, player.DiscardCount),
        };

        PaceRecovery? best = null;
        foreach (var (cards, at, count) in places)
        {
            // A pile the live line doesn't list (a hidden hand) can't be searched for the card.
            if (cards.Length != count)
                continue;
            foreach (var id in cards)
            {
                if (!rules.AbilityCards.TryGetValue(id, out var card) || RecoveryCards.Of(card) is not { } recovery || recovery is { Amount: > 0, Pile: CardPile.Discard })
                    continue;
                var turns = StaminaRecovery.TurnsWithRecovery(hand, discard, lost, at, recovery, player.LongResting);
                if (turns > turnsLeft && turns > (best?.Turns ?? 0))
                    best = new PaceRecovery(CardNames.Of(rules, card), turns);
            }
        }
        return best;
    }

    /// <summary>The lost pile the live line writes holds the permanently lost cards too; those can't come back, nor can a card that only ever goes there.</summary>
    private static int RecoverableLost(RulesDatabase rules, LivePlayer player) =>
        player.LostCards.Count(id => !rules.AbilityCards.TryGetValue(id, out var card) || !IsLostForGood(card));

    private static bool IsLostForGood(AbilityCard card)
    {
        var lostHalves = new[] { card.TopPile, card.BottomPile }.Where(pile => pile != CardPile.Discard).ToList();
        return lostHalves.Count > 0 && lostHalves.All(pile => pile == CardPile.PermanentlyLost);
    }
}
