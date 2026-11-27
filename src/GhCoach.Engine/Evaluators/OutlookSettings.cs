namespace GhCoach.Engine.Evaluators;

/// <summary>
/// The numbers the win chance's damage race is tuned with (docs/phase-2-m5-plan.md §3.4 and §6, docs/metrics.md). The priors were measured on
/// the saved journals in P2-M5 S3; the rest are hand-set. All of them are marked <i>(tune)</i> in metrics.md.
/// </summary>
/// <param name="PriorDamagePerRound"><c>r0</c>: effective damage per character per round, summons folded in.</param>
/// <param name="PriorVariationCoefficient"><c>cv0</c>: the party's round-to-round spread as a share of its mean damage.</param>
/// <param name="PriorDamageTaken"><c>x0</c>: enemy damage a character takes per round, used until the Threat forecast has an estimate.</param>
/// <param name="PriorWeightRounds"><c>k</c>: the prior counts as this many rounds of play when it is averaged with what was observed.</param>
/// <param name="ModelDoubt"><c>τ</c>: the share of the enemy health the model is unsure of, so an open fight is never shown as 0% or 100%.</param>
/// <param name="SurviveSpread">How much the rounds a party can last are doubted per round still to survive.</param>
/// <param name="NoLimit">A horizon this long, in rounds, means nothing limits it.</param>
public sealed record OutlookSettings(
    double PriorDamagePerRound = 5.8,
    double PriorVariationCoefficient = 0.45,
    double PriorDamageTaken = 2.7,
    double PriorWeightRounds = 2,
    double ModelDoubt = 0.15,
    double SurviveSpread = 0.25,
    double NoLimit = 99)
{
    public static OutlookSettings Default { get; } = new();
}
