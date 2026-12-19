using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host outlook --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt;</c>: prints the win chance at the start of every round of
/// every scenario in a recorded journal, with what each number rests on, and the result when the journal has one (docs/phase-2-m5-plan.md §3.5).
/// It is how the damage race is checked against how scenarios actually went.
/// </summary>
public static class OutlookCommand
{
    private const string Usage = "Usage: GhCoach.Host outlook --journal <file> --rules <ModdingExport folder> [--ruleset campaign|guildmaster]";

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
            foreach (var segment in Segments(journal.Events))
                Print(output, segment, rules);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RulesDataException)
        {
            error.WriteLine($"outlook failed: {ex.Message}");
            return 1;
        }
    }

    private static List<ScenarioSegment> Segments(IEnumerable<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        var segments = new List<ScenarioSegment>();
        foreach (var entry in events)
        {
            if (segmenter.Add(entry) is { } closed)
                segments.Add(closed);
        }
        if (segmenter.Current is { } last)
            segments.Add(last);
        return segments;
    }

    private static void Print(TextWriter output, ScenarioSegment segment, RulesDatabase rules)
    {
        output.WriteLine();
        output.WriteLine($"== scenario {segment.Index}: rounds {segment.StartRound}-{segment.Round}, {segment.Events.Count} events, result: {segment.Result ?? (segment.Finished ? "finished, not recorded" : "none")}");
        var points = ScenarioOutlook.RoundPoints(segment, rules);
        RoundPoint? previous = null;
        foreach (var start in points)
        {
            output.WriteLine($"   round {start.Round,2}  {Chance(start.Point.Outlook.Chance),6}  {Drivers(start.Point)}");
            Reasons(output, start.Point, previous, rules);
            previous = start;
        }
        if (ScenarioOutlook.Now(segment, rules) is { } now)
        {
            output.WriteLine($"   latest    {Chance(now.Outlook.Chance),6}  {Drivers(now)}");
            Reasons(output, now, points.LastOrDefault(start => start.Round < segment.Round), rules);
        }
    }

    /// <summary>Why the chance is what it is and what would raise it (docs/phase-4-review-plan.md §4h), as the Win tile shows them.</summary>
    private static void Reasons(TextWriter output, OutlookPoint point, RoundPoint? earlier, RulesDatabase rules)
    {
        string Character(string classId) => ActorNames.OfCharacter(rules, classId);
        if (WinReasons.Of(point, earlier, OutlookSettings.Default, Character) is { } why)
        {
            output.WriteLine($"             why: {why.Need}");
            output.WriteLine($"                  {why.Ends}");
            if (why.Change is { } change)
                output.WriteLine($"                  {change}");
        }
        foreach (var lever in WinLevers.Of(point, OutlookSettings.Default, Character, classId => ActorNames.OfMonster(rules, classId)))
            output.WriteLine($"             +{lever.Gain.ToString("P0", CultureInfo.InvariantCulture)}  {lever.Text}");
    }

    private static string Chance(double? chance) => chance is { } value ? value.ToString("P1", CultureInfo.InvariantCulture) : "-";

    private static string Drivers(OutlookPoint point)
    {
        var o = point.Outlook;
        var need = o.DamageNeeded is { } damage
            ? $"needs {damage:0.#} damage" + (o.RoundsNeeded is { } rounds ? $" (~{rounds:0.#} rounds)" : " (not in time)")
            : o.RoundsToSurvive is { } survive ? $"needs {survive:0.#} rounds" : "no estimate";
        var objectives = point.ObjectivesKnown ? "" : "  [objectives assumed]";
        var by = o.LimitedBy is { } id ? $" ({id})" : "";
        return $"{need}; party deals {o.DamagePerRound:0.#}/round; race lasts {o.RoundsLeft:0.#} rounds, set by {o.LimitKind}{by}{objectives}";
    }

    private sealed record Options(string Journal, string Rules, string Ruleset);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < args.Count; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
                return null;
            values[args[i]] = args[i + 1];
        }
        if (values.Keys.Any(key => key is not ("--journal" or "--rules" or "--ruleset")))
            return null;
        if (!values.TryGetValue("--journal", out var journal) || !values.TryGetValue("--rules", out var rules))
            return null;
        var ruleset = values.GetValueOrDefault("--ruleset", "campaign");
        return ruleset is "campaign" or "guildmaster" ? new Options(journal, rules, ruleset) : null;
    }
}
