namespace GhCoach.Engine.Metrics;

/// <summary>
/// How long a character's cards last. A character is out of the scenario when it has no hand and can't rest, so the number of turns
/// is limited by cards: with n cards a character can play at most G(n) = floor(n/2) × ceil(n/2) turns, long-resting between them
/// (8 cards → 16 turns, 9 → 20, 10 → 25). These are maximums: they assume no more cards are lost.
/// </summary>
public static class StaminaMath
{
    /// <summary>G(n): the most card-playing turns <paramref name="cards"/> non-lost cards can pay for.</summary>
    public static int MaxTurns(int cards)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cards);
        return cards / 2 * ((cards + 1) / 2);
    }

    /// <summary>
    /// The turns left for a character with <paramref name="hand"/> cards in hand and <paramref name="discard"/> in the discard pile
    /// (cards played this round count as discarded). Every turn spends two hand cards, then a long rest costs one discarded card and
    /// returns the rest, so the hand pays for floor(h/2) turns and the cards after that for G(h+d−1). A character resting this round
    /// has already used its hand turns.
    /// </summary>
    public static int TurnsLeft(int hand, int discard, bool longResting = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hand);
        ArgumentOutOfRangeException.ThrowIfNegative(discard);
        if (hand + discard < 2)
            return 0;
        return (longResting ? 0 : hand / 2) + MaxTurns(hand + discard - 1);
    }

    /// <summary>
    /// The rounds a character stays useful for: the turns its cards pay for, plus the long rests between them, each of which takes a round
    /// without a card being played. A rest only counts when it leads to another turn, so the plan ends on the last turn. The damage race
    /// measures a character's damage per round, rest rounds included, so this is the horizon to set against it, not <see cref="TurnsLeft"/>.
    /// </summary>
    public static int RoundsLeft(int hand, int discard, bool longResting = false) => PlanFor(hand, discard, longResting).Rounds;

    /// <summary>
    /// How the cards are spent under the usual pattern: play two cards a turn while the hand allows, long-rest when it doesn't (that loses
    /// one discarded card and returns the rest), and stop when a rest would not pay for another turn. Its turns equal
    /// <see cref="TurnsLeft"/>, which is the best that any pattern can do.
    /// </summary>
    public static StaminaPlan PlanFor(int hand, int discard, bool longResting = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hand);
        ArgumentOutOfRangeException.ThrowIfNegative(discard);
        if (hand + discard < 2)
            return default;

        var inHand = hand;
        var inDiscard = discard;
        var rests = 0;
        if (longResting)
        {
            inHand = hand + discard - 1;
            inDiscard = 0;
            if (inHand < 2)
                return default;
            rests = 1;
        }

        var turns = 0;
        while (true)
        {
            var plays = inHand / 2;
            turns += plays;
            inDiscard += plays * 2;
            inHand -= plays * 2;

            var afterRest = inHand + inDiscard - 1;
            if (inDiscard < 2 || afterRest < 2)
                return new StaminaPlan(turns, rests);
            rests++;
            inHand = afterRest;
            inDiscard = 0;
        }
    }

    /// <summary>The turns one more card in the lost pile takes away: floor((h+d−1)/2). It shrinks as the hand shrinks.</summary>
    public static int LostCardCost(int hand, int discard)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hand);
        ArgumentOutOfRangeException.ThrowIfNegative(discard);
        return Math.Max(0, hand + discard - 1) / 2;
    }

    /// <summary>
    /// The turns <paramref name="lost"/> cards sent to the lost pile take away, one card after another: each leaves one card fewer to be
    /// lost after it (docs/phase-3-plan.md §3i, item 16). The discard pile is read first, as a card played this round is already in it.
    /// </summary>
    public static int TurnsLostTo(int lost, int hand, int discard)
    {
        var turns = 0;
        for (var card = 0; card < lost; card++)
        {
            var fromDiscard = Math.Max(0, discard - card);
            var fromHand = Math.Max(0, hand - Math.Max(0, card - discard));
            turns += LostCardCost(fromHand, fromDiscard);
        }
        return turns;
    }
}

/// <summary>What a character's cards pay for.</summary>
/// <param name="Turns">Turns in which two cards are played.</param>
/// <param name="Rests">Long-rest rounds between them (and the one in progress, if the character is resting now).</param>
public readonly record struct StaminaPlan(int Turns, int Rests)
{
    /// <summary>Every round the plan takes, from now to its last turn.</summary>
    public int Rounds => Turns + Rests;
}
