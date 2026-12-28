using GhCoach.Engine.Advisor.Review;

namespace GhCoach.Engine.Advisor.Team;

/// <summary>
/// A turn the judge weighed (docs/phase-4-play-plan.md §4p, part A): what the round came to for the party with it played, and the part of
/// that which is the character's own.
/// </summary>
/// <param name="Title">The turn's cards and halves in a few words, as the Review names a play.</param>
/// <param name="Own">The character's own part, in health: the damage its turn deals and the health it heals on itself.</param>
/// <param name="Value">What the round comes to for the party from this turn on, in health, with the allies still to act taking theirs.</param>
/// <param name="Played">This is the turn that was played.</param>
public sealed record TeamCandidate(string Title, double Own, double Value, bool Played)
{
    /// <summary>
    /// Everything the turn did for the others: the round's value less the character's own part. A shield or heal on an ally, the damage the
    /// party is spared, and what the allies' turns after it come to are in it; a kill an ally was lined up for lowers their turn, so it lowers this.
    /// </summary>
    public double Team => Value - Own;
}

/// <summary>One turn that has been judged for the team.</summary>
/// <param name="Played">The turn that was played, in a few words.</param>
/// <param name="BestForTeam">The turn that was best for the team of those weighed; the played turn itself when it was as good.</param>
/// <param name="Gain">What the turn gave the team above the worst turn weighed, in health; all of <paramref name="Possible"/> when it was as good as the best.</param>
/// <param name="Possible">The best turn's team part less the worst's: what the turn could have gained.</param>
/// <param name="OwnGain">What the turn gave the character against the team's best turn, in health; below 0 when it gave less.</param>
/// <param name="Cost">What the turn gave up against the best one for the team; 0 within the tie.</param>
/// <param name="Selfish">It gained for the character and cost the team: the other turn was better for the team by more than <see cref="TeamScoring.SelfishCost"/>.</param>
/// <param name="AimMatched">The played turn is the one that hit the monsters the journal shows; false when the best turn with its halves was used instead.</param>
public sealed record TeamJudgement(MomentKey Key, string Played, string BestForTeam, double Gain, double Possible, double OwnGain, double Cost, bool Selfish, bool AimMatched = true)
{
    public int Round => Key.Round;

    public string ClassId => Key.ClassId;
}

/// <summary>
/// The sums behind the team percentages (docs/phase-4-play-plan.md §4p, part A, item 5). A character's teamwork is its own score: how much of
/// the team value that its turns could have given it did give. It is the sum of the gains over the sum of the ranges, never the average of
/// the turns' percentages, so one turn with a small range cannot count as much as one with a large one.
/// </summary>
public static class TeamScoring
{
    /// <summary>What a difference must exceed to count, in health: the review's own tolerance.</summary>
    public const double Tie = ReviewMoments.Tie;

    /// <summary>
    /// What a turn must cost the team, in health, before it is called selfish. A tie is enough to say two turns differ, but not to say a
    /// character is at fault: on the saved journals three of the first eight selfish turns cost the team 0.1 to 0.2.
    /// </summary>
    public const double SelfishCost = 1;

    /// <summary>
    /// Scores the played turn among the turns weighed. Null when there was nothing to score: fewer than two turns, no played turn among them,
    /// or no turn that differs from another for the team by more than <see cref="Tie"/>, so the turn had no team choice in it.
    /// </summary>
    public static TeamJudgement? Judge(MomentKey key, IReadOnlyList<TeamCandidate> candidates, bool aimMatched = true)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count < 2 || candidates.FirstOrDefault(candidate => candidate.Played) is not { } played)
            return null;

        var best = candidates.MaxBy(candidate => candidate.Team)!;
        var worst = candidates.MinBy(candidate => candidate.Team)!;
        var possible = best.Team - worst.Team;
        if (possible <= Tie)
            return null;

        var cost = Math.Max(0, best.Team - played.Team);
        var asGoodAsBest = cost <= Tie;
        var gain = asGoodAsBest ? possible : Math.Clamp(played.Team - worst.Team, 0, possible);
        var teamBest = asGoodAsBest ? played : best;
        return new TeamJudgement(
            key,
            played.Title,
            teamBest.Title,
            gain,
            possible,
            played.Own - teamBest.Own,
            asGoodAsBest ? 0 : cost,
            Selfish: cost > SelfishCost && played.Own > best.Own + Tie,
            aimMatched);
    }

    /// <summary>The share of the team value the judged turns delivered, from 0 to 1; null when none of them could have given any.</summary>
    public static double? Share(IEnumerable<TeamJudgement> judgements)
    {
        ArgumentNullException.ThrowIfNull(judgements);
        double gain = 0, possible = 0;
        foreach (var judgement in judgements)
        {
            gain += judgement.Gain;
            possible += judgement.Possible;
        }
        return possible <= 0 ? null : Math.Clamp(gain / possible, 0, 1);
    }
}
