using System;

namespace GhCoach.Contracts;

/// <summary>
/// Whose cards the journal lists (docs/phase-4-plan.md §4c, decision 1). It is the plugin's <c>[Honesty] CardSharing</c> setting, which the
/// overlay can override while the game runs with <c>BepInEx\GhCoach\sharing.json</c> (<see cref="SharingFile"/>).
/// </summary>
public enum CardSharing
{
    /// <summary>The characters you control (offline, everyone's). The behaviour before 0.4.0, and the default.</summary>
    Yours,

    /// <summary>Every character's cards, online too: the allies' hands the game has copied to this PC. You choose this on purpose.</summary>
    All,

    /// <summary>Counts only: nobody's cards.</summary>
    None,
}

/// <summary>The three modes by their names in the settings file and the journal.</summary>
public static class CardSharingNames
{
    /// <summary>The name written to the journal's <c>sharing</c> field and to <c>sharing.json</c>: <c>yours</c>, <c>all</c> or <c>none</c>.</summary>
    public static string Of(CardSharing sharing)
    {
        switch (sharing)
        {
            case CardSharing.All:
                return "all";
            case CardSharing.None:
                return "none";
            default:
                return "yours";
        }
    }

    /// <summary>
    /// Reads a mode name in any case. Anything else, numbers included, is not a mode: an unknown word must never turn sharing on,
    /// and <c>Enum.TryParse</c> would accept "1" as <see cref="CardSharing.All"/>.
    /// </summary>
    public static bool TryParse(string? text, out CardSharing sharing)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "yours":
                sharing = CardSharing.Yours;
                return true;
            case "all":
                sharing = CardSharing.All;
                return true;
            case "none":
                sharing = CardSharing.None;
                return true;
            default:
                sharing = CardSharing.Yours;
                return false;
        }
    }
}
