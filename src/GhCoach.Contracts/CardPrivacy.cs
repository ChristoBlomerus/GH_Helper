using System;
using System.Collections.Generic;
using System.Linq;

namespace GhCoach.Contracts;

/// <summary>
/// Whose hand, round cards and modifier deck the journal may list (docs/phase-3-completion-plan.md §3m, decision 3). Offline everyone's.
/// Online only the characters under your control (<c>CActor.IsUnderMyControl</c>), now <b>and</b> at the last card choice: while one
/// character controls another, the game marks the controlled one as yours for the moment (<c>GameState.cs:3440-3475</c>), which must not put
/// an ally's hand in the journal. With <see cref="CardSharing.None"/>, nobody's; with <see cref="CardSharing.All"/> (which you choose on
/// purpose, docs/phase-4-plan.md §4c) everyone's. Anything that can't be told counts as online and not yours (fail closed).
/// </summary>
public sealed class CardPrivacy
{
    /// <summary>The phase in which cards are chosen: no action is running, so no control is borrowed.</summary>
    public const string CardChoicePhase = "SelectAbilityCardsOrLongRest";

    private HashSet<string>? _yoursAtTheCardChoice;

    /// <inheritdoc cref="ShowCardsOf(CardSharing, bool?, string, object?, out Func{string, bool})"/>
    public Func<string, bool>? ShowCardsOf(CardSharing sharing, bool? isOnline, string phase, object? scenario) =>
        ShowCardsOf(sharing, isOnline, phase, scenario, out _);

    /// <param name="sharing">
    /// The setting (docs/phase-4-plan.md §4c): <see cref="CardSharing.None"/> hides every character's cards, <see cref="CardSharing.All"/>
    /// shows every character's, online too (you chose that), and <see cref="CardSharing.Yours"/> is the rule described on this class.
    /// </param>
    /// <param name="isOnline">The game's <c>FFSNetwork.IsOnline</c>; null when it can't be read.</param>
    /// <param name="phase">The phase just entered.</param>
    /// <param name="scenario">The game's <c>CScenario</c>, whose player actors say whose they are.</param>
    /// <param name="isYours">
    /// Whose characters are yours, by class ID, whatever is listed: every character offline; online the ones under your control now and at
    /// the last card choice. Once allies' cards are listed (<see cref="CardSharing.All"/>), "listed" no longer means "yours".
    /// </param>
    /// <returns>Null for everyone's cards, else a check by class ID.</returns>
    public Func<string, bool>? ShowCardsOf(CardSharing sharing, bool? isOnline, string phase, object? scenario, out Func<string, bool> isYours)
    {
        isYours = YoursNow(isOnline, phase, scenario);
        switch (sharing)
        {
            case CardSharing.None:
                return _ => false;
            case CardSharing.All:
                return null;
            default:
                return isOnline == false ? null : isYours;
        }
    }

    /// <summary>Tracks the characters you control at the card choices, and tells whose characters are yours right now.</summary>
    private Func<string, bool> YoursNow(bool? isOnline, string phase, object? scenario)
    {
        if (isOnline == false)
        {
            _yoursAtTheCardChoice = null;
            return _ => true;
        }

        var yours = Yours(scenario);
        if (phase == CardChoicePhase)
            _yoursAtTheCardChoice = yours;
        var atTheCardChoice = _yoursAtTheCardChoice;
        return classId => atTheCardChoice != null && atTheCardChoice.Contains(classId) && yours.Contains(classId);
    }

    private static HashSet<string> Yours(object? scenario) => new HashSet<string>(
        StateSnapshot.Items(StateSnapshot.Member(scenario, "PlayerActors"))
            .Where(player => StateSnapshot.Member(player, "IsUnderMyControl") is true)
            .Select(LiveSnapshot.ClassId),
        StringComparer.Ordinal);
}
