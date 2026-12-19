namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the player's seeing the draw before the second half of a turn is worth (docs/phase-3-completion-plan.md §3t, T1). The first half
/// leaves the board as its likelier outcome has it, and the second half is weighed on that board alone, though a monster it may have killed
/// is dead some of the time and alive the rest, and the second half chosen is not the same on both. When the chance the monster is dead is
/// from a fifth to four fifths, the second half is also weighed on the other board, and the turn is worth the two halves' difference
/// for the chance of that board.
/// </summary>
/// <remarks>
/// Only the one monster nearest an even chance is settled both ways, so that two outcomes are weighed and not four (damage on a monster
/// that lives stays at its expected value, as in <see cref="HypotheticalBoard"/>).
/// </remarks>
internal static class SecondHalfOutcomes
{
    /// <summary>The least chance a monster is dead for the first half to leave it in doubt.</summary>
    internal const double LeastInDoubt = 0.2;

    /// <summary>The most chance a monster is dead for the first half to leave it in doubt.</summary>
    internal const double MostInDoubt = 0.8;

    /// <summary>
    /// How many of a plan's first halves, the best by what they do, are weighed for both outcomes. Each costs the second half's search on
    /// another board.
    /// </summary>
    internal const int FirstHalves = 4;

    private const double Even = 0.5;

    /// <summary>
    /// What the turn is worth more than the likelier board says: the other board's chance times how much more the second half does there.
    /// Less than nothing when the second half does less on it. Nothing when no monster is in doubt.
    /// </summary>
    /// <param name="after">The board the first half leaves, which shows the likelier outcome.</param>
    /// <param name="best">What the best second half does on a board.</param>
    public static double Worth(TurnState after, Func<TurnState, double> best)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(best);
        if (InDoubt(after) is not { } doubt)
            return 0.0;

        // The board shows the monster dead when it is off it, whatever the chance says, so the other board is the one that settles it the other way.
        var shownDead = doubt.Casualty.OffBoard;
        var otherChance = shownDead ? 1 - doubt.Casualty.Chance : doubt.Casualty.Chance;
        return otherChance * (best(HypotheticalBoard.Settled(after, doubt.Monster, dead: !shownDead)) - best(after));
    }

    /// <summary>The monster the first half leaves most in doubt: its chance of being dead is in the range and nearest an even chance.</summary>
    internal static (string Monster, Casualty Casualty)? InDoubt(TurnState after)
    {
        ArgumentNullException.ThrowIfNull(after);
        return after.Casualties
            .Where(pair => pair.Value.Chance is >= LeastInDoubt and <= MostInDoubt)
            .OrderBy(pair => Math.Abs(pair.Value.Chance - Even))
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => ((string, Casualty)?)(pair.Key, pair.Value))
            .FirstOrDefault();
    }
}
