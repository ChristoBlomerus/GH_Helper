namespace GhCoach.Engine.Journal;

/// <summary>
/// The lines of a journal that stand at a moment: those of the scenario it is in, without a try at a round that was then played again
/// (<see cref="RoundAttempts"/>). A journal holds every scenario of one game launch and everything a reload undid, and a monster's cards or a
/// summon's turn taken from either would be wrong.
/// </summary>
public static class PlayedHistory
{
    /// <summary>
    /// The lines before <paramref name="index"/> that stand when the line at it comes. That line is read too, so that a card selection played
    /// again ends the first try, but it is not part of the answer. Lines after it are not read.
    /// </summary>
    public static IReadOnlyList<JournalEvent> Before(IReadOnlyList<JournalEvent> journal, int index)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        var segmenter = new ScenarioSegmenter();
        var attempts = new RoundAttempts();
        var kept = new List<JournalEvent>();
        var roundOpened = 0;
        for (var at = 0; at < journal.Count && at <= index; at++)
        {
            var entry = journal[at];
            if (segmenter.Add(entry) is not null)
            {
                kept.Clear();
                attempts = new RoundAttempts();
                roundOpened = 0;
            }

            switch (attempts.See(entry))
            {
                case RoundLine.Opens:
                    roundOpened = kept.Count;
                    break;
                case RoundLine.PlayedAgain:
                    kept.RemoveRange(roundOpened, kept.Count - roundOpened);
                    break;
            }

            if (at < index)
                kept.Add(entry);
        }
        return kept;
    }
}
