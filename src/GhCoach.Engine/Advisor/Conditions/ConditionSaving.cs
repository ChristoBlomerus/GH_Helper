using System.Collections.Immutable;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>What the conditions a turn put on one monster save the party (docs/phase-3-plan.md §3h, Step 2).</summary>
/// <param name="Monster">The monster's class id in a <see cref="TurnOption"/>; the name the player knows it by in a <see cref="Live.LivePlay"/>.</param>
/// <param name="Conditions">The Stun, Disarm, Immobilize and Muddle the turn put on it.</param>
/// <param name="Damage">The damage it keeps off the party, shields taken into account, over leaving the monster as it was.</param>
/// <param name="NextRound">The monster has had its turn this round, so the damage kept off is next round's.</param>
public sealed record ConditionSaving(string Monster, ImmutableArray<string> Conditions, double Damage, bool NextRound);
