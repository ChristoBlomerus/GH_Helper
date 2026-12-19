using GhCoach.Engine.Advisor.Live;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>Turns the advisor's answer into what goes on the wire (docs/phase-3-plan.md, P3-M6): characters named, figures rounded as they are shown (<see cref="Shown"/>), nothing else changed.</summary>
internal static class AdviceBuilder
{
    public static AdviceBody Build(LiveAnswer answer, Func<string, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(nameOf);

        return new AdviceBody(
            answer.Round,
            answer.Phase,
            answer.Provisional,
            answer.Note,
            answer.Millis,
            [.. answer.Characters.Select(character => Character(character, nameOf))],
            answer.FollowUp is not null);
    }

    public static PlanBody Build(LivePlan plan, Func<string, string> nameOf)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(nameOf);

        return new PlanBody(
            Mode(plan.Mode),
            plan.Summary,
            Shown.Of(plan.Value),
            Shown.Of(plan.OwnValue),
            plan.TimedOut,
            plan.Millis,
            [
                .. plan.Characters.Select(seat =>
                    new PlanCharacter(seat.ClassId, nameOf(seat.ClassId), seat.Changed, seat.Play.Title, [.. seat.Play.Steps], Cards(seat.Play), Lead(seat.Play), seat.Play.Rest, seat.Ally, seat.Fixed)),
            ]);
    }

    private static string Mode(AdviceMode mode) => mode == AdviceMode.Selection ? "selection" : "turn";

    private static AdviceCharacter Character(LiveCharacter character, Func<string, string> nameOf) =>
        new(
            character.ClassId,
            nameOf(character.ClassId),
            Mode(character.Mode),
            character.Unavailable,
            character.Weighed,
            character.Possible,
            character.Complete,
            [.. character.NotPriced],
            [.. character.Plays.Select(Play)]);

    private static AdvicePlay Play(LivePlay play) =>
        new(
            play.Title,
            [.. play.Steps],
            Shown.Of(play.Damage),
            Shown.Of(play.Kills),
            Shown.Of(play.Healing),
            Shown.Of(play.DamageTaken),
            Shown.Of(play.NextRound),
            play.StaminaTurns,
            Shown.Of(play.Score),
            play.Why,
            play.Progress,
            play.OpensDoor,
            Cards(play),
            Lead(play),
            play.Rest);

    private static IReadOnlyList<AdviceCard> Cards(LivePlay play) =>
        [.. play.Cards.Select(card => new AdviceCard(card.CardId, card.Slot, card.Order, card.IsDefault, card.Loses, card.Item))];

    private static AdviceLead? Lead(LivePlay play) => play.Lead is { } lead ? new AdviceLead(lead.CardId, lead.Initiative) : null;
}
