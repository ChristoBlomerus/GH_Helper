using System.Globalization;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host review --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt; [--ruleset campaign|guildmaster] [--budget-ms &lt;n&gt;] [--scenario &lt;n&gt;]</c>:
/// prints the review of each scenario in a recorded journal, what the advisor would have said at each of your choices and turns set against
/// what was played, with the code the host's Review tile uses (docs/phase-4-plan.md §4f). It is how the 12 recorded journals are read
/// without the game.
/// </summary>
public static class ReviewCommand
{
    private const string Usage = "Usage: GhCoach.Host review --journal <file> --rules <ModdingExport folder> [--ruleset campaign|guildmaster] [--budget-ms <n>] [--scenario <n>]";
    private const int DefaultBudgetMs = 2000;

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (Parse(args) is not { } options)
        {
            error.WriteLine(Usage);
            return 2;
        }

        try
        {
            var journal = JournalReader.Read(File.ReadLines(options.Journal));
            if (!Directory.Exists(options.Rules))
                throw new DirectoryNotFoundException($"The rules folder doesn't exist: {options.Rules}"); // the export source reads a missing folder as an empty one
            var rules = RulesHolder.DefaultLoad(options.Ruleset)(new DirectoryExportSource(options.Rules));

            output.WriteLine($"{options.Journal}: {journal.Events.Length} lines ({journal.BadLines.Length} damaged)");
            Report(output, journal.Events, rules, TimeSpan.FromMilliseconds(options.BudgetMs), options.Scenario);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RulesDataException)
        {
            error.WriteLine($"review failed: {ex.Message}");
            return 1;
        }
    }

    /// <summary>Judges every moment that is over in each scenario of the journal and prints them, the earliest round first.</summary>
    /// <param name="only">The one scenario to print (1-based, in the journal); all of them when null.</param>
    internal static void Report(TextWriter output, IReadOnlyList<JournalEvent> events, RulesDatabase rules, TimeSpan budget, int? only = null)
    {
        foreach (var (index, lines) in Scenarios(events))
        {
            if (only is { } wanted && wanted != index)
                continue;
            var due = ReviewMoments.Due(lines, rules);
            if (due.IsEmpty)
                continue;

            var judged = new List<ReviewMoment>();
            var notJudged = 0;
            foreach (var moment in due)
            {
                if (moment.Compute(budget) is { } result)
                    judged.Add(result);
                else
                    notJudged++;
            }

            output.WriteLine();
            output.WriteLine($"== scenario {index}: {due.Length} moments, {judged.Count} judged{(notJudged > 0 ? $", {notJudged} with no advice (no map line, no hand listed, or the cards are not in the rules)" : "")}");
            var tile = ReviewTileBuilder.Build(rules, RulesState.Loaded, new ReviewSnapshot([.. judged], 0));
            foreach (var row in tile.Rows.Reverse())
                PrintRow(output, row);
            if (tile.Line is { } line)
            {
                output.WriteLine($"   {LineText(line)}");
                if (TurnsText(line) is { } turns)
                    output.WriteLine($"   {turns}");
            }
        }
    }

    /// <summary>The journal's lines split into the scenarios the host's pipeline would see, each with all of its lines.</summary>
    private static IEnumerable<(int Index, List<JournalEvent> Lines)> Scenarios(IReadOnlyList<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        var lines = new List<JournalEvent>();
        foreach (var entry in events)
        {
            if (segmenter.Add(entry) is { } closed)
            {
                yield return (closed.Index, lines);
                lines = [];
            }
            lines.Add(entry);
        }
        if (segmenter.Current is { } current && lines.Count > 0)
            yield return (current.Index, lines);
    }

    private static void PrintRow(TextWriter output, ReviewRow row)
    {
        var rank = row.Rank > 0 ? $", played {row.Rank} of {row.Of}" : "";
        output.WriteLine($"   round {row.Round}  {row.Name}  {row.Kind}: {Verdict(row)}{rank}");
        output.WriteLine($"        advice: {row.Advised.Title} (score {Number(row.Advised.Score)})");
        output.WriteLine(row.Played is { } played
            ? $"        played: {played.Title} (score {Number(played.Score)})"
            : "        played: not one the advisor ranked (it ran out of time, or the play is not one it can read)");
        if (row.Actual is { } actual)
            output.WriteLine($"        did: {FiguresText(actual, row.Predicted)}");
    }

    /// <summary>What a turn did, with what was expected of it beside each figure when that is known: luck and the model's error, not a verdict.</summary>
    internal static string FiguresText(ReviewResults actual, ReviewResults? expected)
    {
        ArgumentNullException.ThrowIfNull(actual);

        // The first figure says what the figure in brackets is; the others follow it.
        string Pair(string label, double did, double? was, string say = "") =>
            was is { } value ? $"{label} {Figure(did)} ({say}{Figure(value)})" : $"{label} {Figure(did)}";
        return string.Join(
            "; ",
            Pair("dealt", actual.Damage, expected?.Damage, "expected "),
            Pair("kills", actual.Kills, expected?.Kills),
            Pair("healed", actual.Healing, expected?.Healing),
            Pair("party took", actual.Taken, expected?.Taken));
    }

    /// <summary>The scenario's turns in one line, after <see cref="LineText"/>; null when no turn has both figures.</summary>
    internal static string? TurnsText(ReviewLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Actual is { } actual ? $"Your turns: {FiguresText(actual, line.Predicted)}" : null;
    }

    private static string Figure(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Verdict(ReviewRow row) => row.Verdict switch
    {
        ReviewVerdict.Same => "same",
        ReviewVerdict.Advice => $"advice better by {Number(row.Gap)}",
        ReviewVerdict.Yours => $"yours better by {Number(-row.Gap)}",
        _ => "not weighed",
    };

    /// <summary>The scenario in one line, not a grade: the same words as the overlay's, with ASCII separators.</summary>
    internal static string LineText(ReviewLine line)
    {
        var parts = new List<string> { $"As advised {line.AsAdvised} of {line.Moments}" };
        if (line.AdviceBetter > 0)
            parts.Add($"advice ahead by {Number(line.Gap)} in all");
        if (line.AdviceBetter > 1)
            parts.Add($"most in round {line.LargestRound} ({Number(line.LargestGap)})");
        if (line.YoursBetter > 0)
            parts.Add($"your plays ahead {Times(line.YoursBetter)}");
        if (line.Unweighed > 0)
            parts.Add($"{line.Unweighed} not weighed");
        return string.Join("; ", parts);
    }

    private static string Times(int count) => count switch
    {
        1 => "once",
        2 => "twice",
        _ => $"{count} times",
    };

    private static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

    private sealed record Options(string Journal, string Rules, string Ruleset, int BudgetMs, int? Scenario);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
                return null;
            values[args[i]] = args[i + 1];
        }
        if (values.Keys.Any(key => key is not ("--journal" or "--rules" or "--ruleset" or "--budget-ms" or "--scenario")))
            return null;
        if (!values.TryGetValue("--journal", out var journal) || !values.TryGetValue("--rules", out var rules))
            return null;
        var budget = DefaultBudgetMs;
        if (values.TryGetValue("--budget-ms", out var budgetText) && (!int.TryParse(budgetText, NumberStyles.None, CultureInfo.InvariantCulture, out budget) || budget < 1))
            return null;
        int? scenario = null;
        if (values.TryGetValue("--scenario", out var scenarioText))
        {
            if (!int.TryParse(scenarioText, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < 1)
                return null;
            scenario = number;
        }
        var ruleset = values.GetValueOrDefault("--ruleset", "campaign");
        return ruleset is "campaign" or "guildmaster" ? new Options(journal, rules, ruleset, budget, scenario) : null;
    }
}
