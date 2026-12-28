using System.Diagnostics;
using System.Globalization;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host team --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt; [--ruleset campaign|guildmaster] [--budget-ms &lt;n&gt;] [--scenario &lt;n&gt;]</c>:
/// prints how the party played together in each scenario of a recorded journal, with the code the host's Team synergy tile uses
/// (docs/phase-4-play-plan.md §4p): the party's and each character's teamwork, the selfish turns, and what the journal shows. It is how the
/// recorded journals are read without the game, and how the time per turn is measured.
/// </summary>
public static class TeamCommand
{
    private const string Usage = "Usage: GhCoach.Host team --journal <file> --rules <ModdingExport folder> [--ruleset campaign|guildmaster] [--budget-ms <n>] [--scenario <n>]";
    private const int DefaultBudgetMs = 2000;
    private const double Percent = 100;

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
            error.WriteLine($"team failed: {ex.Message}");
            return 1;
        }
    }

    /// <summary>Judges every turn that is over in each scenario of the journal and prints the scenario's tile.</summary>
    /// <param name="only">The one scenario to print (as the segmenter numbers them, from 1); all of them when null.</param>
    internal static void Report(TextWriter output, IReadOnlyList<JournalEvent> events, RulesDatabase rules, TimeSpan budget, int? only = null)
    {
        foreach (var segment in Scenarios(events))
        {
            if (only is { } wanted && wanted != segment.Index)
                continue;
            var due = TeamMoments.Due(segment.Lines, rules);
            if (due.IsEmpty)
                continue;

            var judged = new List<TeamJudgement>();
            var times = new List<double>();
            var searches = new List<double>();
            var playouts = new List<double>();
            var why = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var turn in due)
            {
                var timer = Stopwatch.StartNew();
                var outcome = turn.Judge(budget);
                times.Add(timer.Elapsed.TotalMilliseconds);
                searches.Add(outcome.Search.TotalMilliseconds);
                if (outcome.Playout > TimeSpan.Zero)
                    playouts.Add(outcome.Playout.TotalMilliseconds);
                if (outcome.Judgement is { } judgement)
                    judged.Add(judgement);
                else
                    why[outcome.Why ?? "not judged"] = why.GetValueOrDefault(outcome.Why ?? "not judged") + 1;
            }

            var tile = OverlayStateBuilder.Build(segment, rules, RulesState.Loaded, team: new TeamSnapshot([.. judged], 0)).Tiles.Team;
            output.WriteLine();
            output.WriteLine($"== scenario {segment.Index}: {due.Length} turns due, {judged.Count} judged");
            foreach (var (reason, count) in why)
                output.WriteLine($"   {count} not judged: {reason}");
            output.WriteLine($"   party teamwork {Percentage(tile.Party)} over {tile.Judged} turns");
            foreach (var row in tile.Rows)
                output.WriteLine($"   {row.Name}: teamwork {Percentage(row.Teamwork)}, {row.JudgedTurns} turns judged, {row.SelfishTurns} selfish, held back {row.HeldBack}");
            foreach (var turn in tile.Turns)
                output.WriteLine(TurnText(turn));
            foreach (var line in tile.Evidence)
                output.WriteLine($"   round {line.Round}: {line.Text}");
            if (times.Count > 0)
                output.WriteLine($"   time per turn: {TimeText(times)}");
            if (playouts.Count > 0)
                output.WriteLine($"   of which the advisor's search: {TimeText(searches)}; the playouts judging adds: {TimeText(playouts)}");
        }
    }

    /// <summary>The journal's lines split into the scenarios the host's pipeline would see, each with all of its lines.</summary>
    private static IEnumerable<ScenarioSegment> Scenarios(IReadOnlyList<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in events)
            if (segmenter.Add(entry) is { } closed)
                yield return closed;
        if (segmenter.StartNewJournal() is { } last)
            yield return last;
    }

    private static string TurnText(TeamTurn turn)
    {
        var verdict = turn.Selfish ? "selfish" : turn.Cost > 0 ? "could have done more for the team" : "best for the team";
        var aim = turn.AimMatched ? "" : " (aim not matched)";
        var best = turn.Cost > 0 ? $"; best for the team: {turn.BestForTeam}" : "";
        return $"   round {turn.Round} {turn.Name}: {verdict}{aim}: played {turn.Played}{best} (gain {Figure(turn.Gain)}, cost {Figure(turn.Cost)}, for itself {Figure(turn.OwnGain)})";
    }

    private static string TimeText(List<double> times)
    {
        times.Sort();
        return $"median {times[times.Count / 2]:0} ms, p95 {times[(int)(times.Count * 0.95)]:0} ms, longest {times[^1]:0} ms over {times.Count}";
    }

    private static string Percentage(double? share) => share is { } value ? $"{Math.Round(value * Percent)}%" : "-";

    private static string Figure(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);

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
