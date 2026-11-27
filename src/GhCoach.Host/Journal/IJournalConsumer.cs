namespace GhCoach.Host.Journal;

/// <summary>
/// Who receives what a journal source reads, whether a followed folder (<see cref="JournalFollower"/>) or a saved file being replayed.
/// Called from the source's own thread, one call at a time.
/// </summary>
public interface IJournalConsumer
{
    /// <summary>
    /// Lines from the start of this journal file follow. Anything held from a previous file, or from an earlier read of this one that
    /// had to be abandoned, is to be discarded and started again.
    /// </summary>
    void FileOpened(string fileName);

    /// <summary>Complete lines, in file order, without line endings.</summary>
    void LinesRead(IReadOnlyList<string> lines);

    /// <summary>Lines that were too long to keep and were dropped.</summary>
    void LinesDropped(int count);
}
