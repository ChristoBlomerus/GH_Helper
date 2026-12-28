using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Metrics;

/// <summary>Where the card that brings lost cards back is now.</summary>
public enum RecoveryCardAt
{
    /// <summary>In hand (and counted in the hand).</summary>
    InHand,

    /// <summary>Among this round's cards, which Pace counts as discarded: its recovery half is taken to be the one played.</summary>
    ThisRound,

    /// <summary>In the discard pile (and counted there). A long rest brings it back to the hand.</summary>
    InDiscard,
}

/// <summary>
/// How long a character's cards last when one of them brings lost cards back (docs/phase-4-play-plan.md §4m M4). <see cref="StaminaMath.TurnsLeft"/>
/// assumes no card ever comes back from the lost pile, so this is the same count with the card played for its recovery at the best moment: the
/// turn it is played in, with one other hand card, takes the card out of the cycle (or discards it) and puts the recovered cards in the hand.
/// A long rest loses one more card to recover, so playing the card late can bring more back.
/// </summary>
public static class StaminaRecovery
{
    private enum Place
    {
        Hand,
        Discard,
        Gone,
    }

    private readonly record struct Pile(int Hand, int Discard, int Lost, Place Card);

    /// <summary>
    /// The most turns the cards can pay for if <paramref name="recovery"/> is played for its recovery at the best time.
    /// <paramref name="hand"/> and <paramref name="discard"/> count the card itself where <paramref name="at"/> says it is, and
    /// <paramref name="discard"/> includes this round's cards, as for <see cref="StaminaMath.TurnsLeft"/>. A card that recovers lost cards and
    /// then returns to the discard pile would last for ever (rest, recover, play it again), so it is refused: no card the owner plays on itself
    /// does that (<see cref="RecoveryCards"/>).
    /// </summary>
    public static int TurnsWithRecovery(int hand, int discard, int lost, RecoveryCardAt at, CardRecovery recovery, bool longResting = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hand);
        ArgumentOutOfRangeException.ThrowIfNegative(discard);
        ArgumentOutOfRangeException.ThrowIfNegative(lost);
        if (recovery is { Amount: > 0, Pile: CardPile.Discard })
            throw new ArgumentException("A card that brings lost cards back and returns to the discard pile can be played for ever.", nameof(recovery));
        var start = at switch
        {
            RecoveryCardAt.InHand => new Pile(hand, discard, lost, Place.Hand),
            RecoveryCardAt.InDiscard => new Pile(hand, discard, lost, Place.Discard),
            _ => Played(new Pile(hand, discard, lost, Place.Discard), recovery),
        };
        if (longResting)
        {
            // As TurnsLeft: a character resting now with fewer than two cards has nothing left to play.
            if (start.Hand + start.Discard < 2)
                return 0;
            start = Rested(start);
        }

        return Best(start, recovery, otherHalfDiscards: recovery.OtherHalfPile == CardPile.Discard, new Dictionary<Pile, int>());
    }

    /// <summary>The card played for its recovery from the discard pile: it leaves the pile, or stays in it when its half discards the card.</summary>
    private static Pile Played(Pile now, CardRecovery recovery)
    {
        var back = Math.Min(recovery.Amount, now.Lost);
        var discards = recovery.Pile == CardPile.Discard;
        return new Pile(now.Hand + back, now.Discard - (discards ? 0 : 1), now.Lost - back, discards ? Place.Discard : Place.Gone);
    }

    /// <summary>A long rest: one discarded card is lost (never the recovery card while another is there), the rest return to the hand.</summary>
    private static Pile Rested(Pile now)
    {
        var onlyTheCard = now.Card == Place.Discard && now.Discard == 1;
        return new Pile(now.Hand + now.Discard - 1, 0, now.Lost + 1, onlyTheCard ? Place.Gone : now.Card == Place.Discard ? Place.Hand : now.Card);
    }

    private static int Best(Pile now, CardRecovery recovery, bool otherHalfDiscards, Dictionary<Pile, int> seen)
    {
        if (seen.TryGetValue(now, out var known))
            return known;

        var best = 0;
        var ordinary = now.Hand - (now.Card == Place.Hand ? 1 : 0);
        if (ordinary >= 2)
            best = Math.Max(best, 1 + Best(now with { Hand = now.Hand - 2, Discard = now.Discard + 2 }, recovery, otherHalfDiscards, seen));

        if (now.Card == Place.Hand && now.Hand >= 2)
        {
            // The card played for its other half, with one other card.
            var next = otherHalfDiscards ? Place.Discard : Place.Gone;
            best = Math.Max(best, 1 + Best(now with { Hand = now.Hand - 2, Discard = now.Discard + 1 + (otherHalfDiscards ? 1 : 0), Card = next }, recovery, otherHalfDiscards, seen));

            // The card played for its recovery, with one other card: the turn's two cards are discarded at the end of the round, and the recovered ones join the hand.
            var back = Math.Min(recovery.Amount, now.Lost);
            var discards = recovery.Pile == CardPile.Discard;
            var recovered = new Pile(now.Hand - 2 + back, now.Discard + 1 + (discards ? 1 : 0), now.Lost - back, discards ? Place.Discard : Place.Gone);
            best = Math.Max(best, 1 + Best(recovered, recovery, otherHalfDiscards, seen));
        }

        if (now.Discard >= 2)
            best = Math.Max(best, Best(Rested(now), recovery, otherHalfDiscards, seen));

        seen[now] = best;
        return best;
    }
}
