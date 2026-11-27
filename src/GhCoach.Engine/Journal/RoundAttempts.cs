namespace GhCoach.Engine.Journal;

/// <summary>What a journal line says about the try at its round.</summary>
internal enum RoundLine
{
    Other,

    /// <summary>The first card selection of a round: what comes after it is the try at that round.</summary>
    Opens,

    /// <summary>The round's card selection again, after its turns had begun: the round is being played again.</summary>
    PlayedAgain,
}

/// <summary>
/// Notices a round played again. The game reloads the save it made at the round's start, and the journal shows the round's card selection once
/// more after its turns had begun. Only phase and live lines say which phase the game is in; the selection phase repeated while the cards are
/// being chosen is not a replay.
/// </summary>
internal sealed class RoundAttempts
{
    private int _round;
    private bool _movedOn;

    public RoundLine See(JournalEvent entry)
    {
        if (entry.Kind is not (JournalKind.Phase or JournalKind.Live) || entry.Round < 1 || entry.Phase is not { } phase)
            return RoundLine.Other;
        if (phase != ScenarioSegmenter.CardSelection)
        {
            _movedOn |= entry.Round == _round;
            return RoundLine.Other;
        }

        var again = entry.Round == _round;
        var movedOn = _movedOn;
        _round = entry.Round;
        _movedOn = false;
        if (!again)
            return RoundLine.Opens;
        return movedOn ? RoundLine.PlayedAgain : RoundLine.Other;
    }
}
