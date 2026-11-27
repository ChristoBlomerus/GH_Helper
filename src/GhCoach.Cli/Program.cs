using GhCoach.Engine.Journal;

// Usage: GhCoach.Cli journal <path-to-journal.ndjson>
if (args is not ["journal", var path])
{
    Console.Error.WriteLine("Usage: GhCoach.Cli journal <path-to-journal.ndjson>");
    return 2;
}

try
{
    // The game may still be writing the file, so open it shared.
    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    using var reader = new StreamReader(stream);
    var lines = new List<string>();
    while (reader.ReadLine() is { } line)
        lines.Add(line);

    var result = JournalReader.Read(lines);
    Console.Write(ScenarioReportText.Format(ScenarioStats.From(result.Events)));
    if (result.BadLines.Length > 0)
        Console.Error.WriteLine($"Skipped {result.BadLines.Length} unreadable line(s): {string.Join(", ", result.BadLines.Take(10))}");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Can't read {path}: {ex.Message}");
    return 1;
}
