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
            [.. answer.Characters.Select(character => Character(character, nameOf))]);
    }

    private static AdviceCharacter Character(LiveCharacter character, Func<string, string> nameOf) =>
        new(
            character.ClassId,
            nameOf(character.ClassId),
            character.Mode == AdviceMode.Selection ? "selection" : "turn",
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
            play.Why);
}
