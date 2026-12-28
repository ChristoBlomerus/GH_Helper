using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Live;

namespace GhCoach.Engine.Advisor.Review;

/// <summary>One side of a reviewed moment: what the advisor said to do, or what was done, as a play with its cards (docs/phase-4-plan.md §4f).</summary>
/// <param name="Cards">The halves in the order played, as a play carries them; empty for a long rest.</param>
/// <param name="Lead">The card the character acts at, for a choice of cards; null for a turn.</param>
/// <param name="Rest"><c>long</c> or <c>short</c> for a rest, otherwise null.</param>
/// <param name="Score">The advisor's score for it, in health.</param>
public sealed record ReviewSide(string Title, ImmutableArray<PlayCard> Cards, PlayLead? Lead, string? Rest, double Score);

/// <summary>What a moment's verdict can be.</summary>
public static class ReviewVerdict
{
    /// <summary>The play scores the same as the best, within <see cref="ReviewMoments.Tie"/>.</summary>
    public const string Same = "same";

    /// <summary>The advice scored higher.</summary>
    public const string Advice = "advice";

    /// <summary>The play scored higher than the advice: the advisor ran out of time before it found it.</summary>
    public const string Yours = "yours";

    /// <summary>The advisor did not weigh what was played (it ran out of time first, or the play is not one it can read).</summary>
    public const string Unweighed = "unweighed";
}

/// <summary>Which kind of moment it is.</summary>
public static class ReviewKind
{
    /// <summary>The cards taken into the round, or a rest.</summary>
    public const string Choice = "choice";

    /// <summary>One character's turn: its two halves.</summary>
    public const string Turn = "turn";
}

/// <summary>Where a moment is, which is also what the host keeps it by.</summary>
public sealed record MomentKey(int Round, string ClassId, string Kind);

/// <summary>
/// One decision of yours set against the advisor's: the same board, the same model, expected values. The gap is the advice's score less the
/// score of what was played, so it is not negative unless the advisor missed something it could have found.
/// </summary>
/// <param name="Played">What was done; null only when it could not be read.</param>
/// <param name="Rank">Where the advisor ranked what was played, 1 being the best; 0 when it was not weighed.</param>
/// <param name="Of">How many choices or turns the advisor ranked.</param>
/// <param name="Gap">The advice's score less what was played's, in health; 0 when it was not weighed.</param>
public sealed record ReviewMoment(MomentKey Key, ReviewSide Advised, ReviewSide? Played, int Rank, int Of, double Gap, string Verdict)
{
    public int Round => Key.Round;

    public string ClassId => Key.ClassId;

    /// <summary>What the play was expected to do, from the advisor's own figures for it; null when it was not weighed, or is a rest with no turn.</summary>
    public ReviewFigures? Predicted { get; init; }

    /// <summary>What the character actually did from its turn to the end of the round; null when it had no turn (a long rest, or the character fell first).</summary>
    public ReviewFigures? Actual { get; init; }
}

/// <summary>A scenario's moments in one line (docs/phase-4-plan.md §4f decision 5): not a grade, since the score is in health, not win chance.</summary>
/// <param name="AsAdvised">Moments where the play scored the same as the best.</param>
/// <param name="Gap">What the advice was ahead by in all, summed over the moments it was ahead.</param>
/// <param name="LargestGap">The biggest gap, and <paramref name="LargestRound"/> its round.</param>
public sealed record ReviewSummary(int Moments, int AsAdvised, int AdviceBetter, int YoursBetter, int Unweighed, double Gap, double LargestGap, int LargestRound)
{
    /// <summary>What your turns were expected to do, summed over the turns that have both figures; null when none has.</summary>
    public ReviewFigures? PlayedPredicted { get; init; }

    /// <summary>What your turns actually did, over the same turns.</summary>
    public ReviewFigures? PlayedActual { get; init; }
}
