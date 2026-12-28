using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>The Review tile: what the advisor would have said at each of your choices and turns, set against what you did (docs/phase-4-plan.md §4f).</summary>
internal static class ReviewTileBuilder
{
    private const int ScoreDigits = 2;

    /// <summary>Damage, kills, healing and damage taken are shown to a tenth: an expected figure of 5.43 is not worth more.</summary>
    private const int FigureDigits = 1;

    public static ReviewTile Build(RulesDatabase? rules, RulesState rulesState, ReviewSnapshot review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if (rules is null)
            return ReviewTile.None(rulesState.ToUnavailableWire());

        // The latest round first; within it the characters as they were listed, which is the order the journal gave them.
        var rows = review.Moments
            .OrderByDescending(moment => moment.Round)
            .ThenBy(moment => moment.ClassId, StringComparer.Ordinal)
            .ThenBy(moment => moment.Key.Kind == ReviewKind.Choice ? 0 : 1)
            .Select(moment => Row(rules, moment))
            .ToImmutableArray();
        var line = review.Moments.IsEmpty ? null : Line(ReviewMoments.Summarize(review.Moments));
        return new ReviewTile("ok", rows, line, review.Pending);
    }

    private static ReviewRow Row(RulesDatabase rules, ReviewMoment moment) => new(
        moment.Round,
        moment.ClassId,
        ActorNames.Of(rules, moment.ClassId, summon: false),
        moment.Key.Kind,
        moment.Verdict,
        Math.Round(moment.Gap, ScoreDigits),
        moment.Rank,
        moment.Of,
        Play(moment.Advised),
        moment.Played is { } played ? Play(played) : null,
        Results(moment.Predicted),
        Results(moment.Actual));

    private static ReviewResults? Results(ReviewFigures? figures) => figures is null
        ? null
        : new ReviewResults(
            Math.Round(figures.Damage, FigureDigits),
            Math.Round(figures.Kills, FigureDigits),
            Math.Round(figures.Healing, FigureDigits),
            Math.Round(figures.Taken, FigureDigits));

    private static ReviewPlay Play(ReviewSide side) => new(
        side.Title,
        [.. side.Cards.Select(card => new AdviceCard(card.CardId, card.Slot, card.Order, card.IsDefault, card.Loses, card.Item))],
        side.Lead is { } lead ? new AdviceLead(lead.CardId, lead.Initiative) : null,
        side.Rest,
        Math.Round(side.Score, ScoreDigits));

    private static ReviewLine Line(ReviewSummary summary) => new(
        summary.Moments,
        summary.AsAdvised,
        summary.AdviceBetter,
        summary.YoursBetter,
        summary.Unweighed,
        Math.Round(summary.Gap, ScoreDigits),
        Math.Round(summary.LargestGap, ScoreDigits),
        summary.LargestRound,
        Results(summary.PlayedPredicted),
        Results(summary.PlayedActual));
}
