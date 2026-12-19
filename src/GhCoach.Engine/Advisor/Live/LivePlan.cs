using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>One character of the party's plan: what to do, and whether that differs from its own best.</summary>
public sealed record LivePlanSeat(string ClassId, LivePlay Play, bool Changed)
{
    /// <summary>The cards a card choice's plan takes, by id; none for a long rest, or for a turn.</summary>
    public ImmutableArray<int> Cards { get; init; } = [];

    /// <summary>Another player's character, whose cards the line lists (docs/phase-4-plan.md §4d D2): what is said for it is a suggestion to pass on.</summary>
    public bool Ally { get; init; }

    /// <summary>An ally that has chosen its cards already: the plan takes them as they are and weighs the rest of the party around them.</summary>
    public bool Fixed { get; init; }
}

/// <summary>
/// The second answer to "what should I do next?" (docs/phase-3-party-plan.md §3v): the party's cards chosen together at a card choice, or a
/// turn weighed with your allies' turns after it.
/// </summary>
/// <param name="Characters">What each character does, in the order they act.</param>
/// <param name="Value">What the round comes to with the plan, in health.</param>
/// <param name="OwnValue">The same with each character's own best.</param>
/// <param name="Summary">What the plan changes and what that gains, in words.</param>
/// <param name="TimedOut">The time ran out before every candidate was tried.</param>
public sealed record LivePlan(
    AdviceMode Mode,
    ImmutableArray<LivePlanSeat> Characters,
    double Value,
    double OwnValue,
    string Summary,
    bool TimedOut,
    long Millis);
