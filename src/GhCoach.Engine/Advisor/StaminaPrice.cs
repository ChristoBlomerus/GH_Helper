using GhCoach.Engine.Metrics;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What cards sent to the lost pile cost the acting character (docs/phase-3-plan.md §3i, item 16 and decision 12): the rounds they take
/// away that the scenario would have used, at what one round of the character is worth. A card costs nothing while the cards last for more
/// rounds than the scenario needs, and the rounds it shortens them by when they do not.
/// </summary>
/// <remarks>
/// The design set turns left (<c>TurnsLeft</c>) against the rounds the scenario needs. A long rest is a round and not a turn, so that would
/// count 8 cards as 16 rounds when they last 22, and charge a lost card for a shortfall the scenario never has. This sets
/// <see cref="StaminaMath.RoundsLeft"/> against it: rounds against rounds, as the win outlook does.
/// </remarks>
/// <param name="Hand">Cards in hand once the turn's cards are played, which is the pile the turns after it are paid from.</param>
/// <param name="Discard">Cards in the discard pile once they are played; a lost card is read from here first, as it was played.</param>
/// <param name="TurnValue">What one round of the character is worth, in health (<c>v</c>); 0 prices nothing.</param>
/// <param name="RoundsNeeded">The rounds the scenario still needs after this one (<c>R</c>).</param>
public sealed record StaminaPrice(int Hand, int Discard, double TurnValue, int RoundsNeeded)
{
    /// <summary>No price: what a state is made with until an entry point says otherwise.</summary>
    public static StaminaPrice Free { get; } = new(0, 0, 0, 0);

    /// <summary>The worth of <paramref name="lost"/> cards sent to the lost pile one after another: <c>v × (min(H, R) − min(H_after, R))</c>.</summary>
    public double Of(int lost)
    {
        if (lost <= 0 || TurnValue <= 0)
            return 0;

        var rounds = StaminaMath.RoundsLeft(Hand, Discard);
        var fromDiscard = Math.Min(lost, Discard);
        var fromHand = Math.Min(lost - fromDiscard, Hand);
        var after = StaminaMath.RoundsLeft(Hand - fromHand, Discard - fromDiscard);
        return TurnValue * (Math.Min(rounds, RoundsNeeded) - Math.Min(after, RoundsNeeded));
    }

    /// <summary>The cards in the lost pile, which a recovery can bring back (§3q).</summary>
    public int Lost { get; init; }

    /// <summary>What bringing up to <paramref name="cards"/> lost cards back to the hand is worth: the rounds they add that the scenario will use.</summary>
    public double Recovered(int cards)
    {
        var back = Math.Min(cards, Lost);
        if (back <= 0 || TurnValue <= 0)
            return 0;

        return TurnValue * (Math.Min(StaminaMath.RoundsLeft(Hand + back, Discard), RoundsNeeded) - Math.Min(StaminaMath.RoundsLeft(Hand, Discard), RoundsNeeded));
    }

    /// <summary>
    /// What bringing up to <paramref name="cards"/> discarded cards back to the hand is worth: the rounds they add before the next rest,
    /// those of them the scenario will use (§3p, a stamina potion).
    /// </summary>
    public double RecoveredFromDiscard(int cards)
    {
        var back = Math.Min(cards, Discard);
        if (back <= 0 || TurnValue <= 0)
            return 0;

        var rounds = Math.Min(StaminaMath.RoundsLeft(Hand + back, Discard - back), RoundsNeeded);
        return TurnValue * (rounds - Math.Min(StaminaMath.RoundsLeft(Hand, Discard), RoundsNeeded));
    }

    /// <summary>
    /// What a rest costs (§3r): the rounds the scenario would have used that playing on would leave the character and the rest does not.
    /// </summary>
    /// <param name="playingOn">The rounds left after this one when the character does not rest.</param>
    /// <param name="resting">The rounds left after this one when it rests.</param>
    public double Shortened(int playingOn, int resting) =>
        TurnValue <= 0 ? 0 : TurnValue * Math.Max(0, Math.Min(playingOn, RoundsNeeded) - Math.Min(resting, RoundsNeeded));

    /// <summary>The worth of one lost card, which a turn that would exhaust the character pays for (§3j, D1).</summary>
    public double OfOne => Of(1);
}
