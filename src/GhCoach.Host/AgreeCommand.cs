using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host agree --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt; [--list &lt;n&gt;]</c>: replays the enemy turns of a recorded journal
/// through the monster-AI port and prints how often the solver's plays contain what the game's monsters did (docs/phase-2-plan.md, P2-M3).
/// It runs the rule-set variants side by side so the one that matches the game shows up. After them it does the same for the summons' own
/// turns, with the AI the advisor plays them with (docs/phase-3-plan.md §3j, A3).
/// </summary>
public static class AgreeCommand
{
    private const int DefaultListed = 15;

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var options = Parse(args);
        if (options is null)
        {
            error.WriteLine("Usage: GhCoach.Host agree --journal <file> --rules <ModdingExport folder> [--ruleset campaign|guildmaster] [--list <n>] [--boards] [--ordered]");
            return 2;
        }

        try
        {
            var lines = new List<string>();
            using (var stream = new FileStream(options.Journal, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new StreamReader(stream))
            {
                while (reader.ReadLine() is { } line)
                    lines.Add(line);
            }

            var journal = JournalReader.Read(lines);
            var rules = HostRules(options);
            if (options.Ordered)
            {
                PrintOrdered(output, options.Journal, OrderedAgreement.Run(journal.Events, rules));
                return 0;
            }
            var turns = MonsterTurnExtractor.Extract(journal.Events);

            output.WriteLine($"{options.Journal}: {journal.Events.Length} lines ({journal.BadLines.Length} damaged), {turns.Count} enemy turns");
            var first = true;
            foreach (var (name, ai) in Variants(turns))
            {
                // The variants differ in the AI's rules; how the game places an area is the same under all of them.
                Print(output, name, AgreementHarness.Run(turns, rules, ai with { AreaRangeFromObstacles = true }), options.Listed, options.Boards && first);
                first = false;
            }
            var summonTurns = SummonTurnExtractor.Extract(journal.Events);
            Print(output, $"summon turns ({summonTurns.Count}), the advisor's AI", SummonAgreement.Run(summonTurns, journal.Events, rules), options.Listed, options.Boards);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RulesDataException)
        {
            error.WriteLine($"agree failed: {ex.Message}");
            return 1;
        }
    }

    private static RulesDatabase HostRules(Options options) =>
        RulesHolder.DefaultLoad(options.Ruleset)(new DirectoryExportSource(options.Rules));

    /// <summary>The game runs Gloomhaven's AI; a house rule may swap its line-of-sight rule, so both are tried, then Frosthaven's whole set.</summary>
    private static IEnumerable<(string Name, MonsterRules Rules)> Variants(IReadOnlyList<RecordedMonsterTurn> turns)
    {
        var frostSight = turns.Select(t => t.Map).FirstOrDefault(m => m is not null)?.UsesFrosthavenSight ?? false;
        yield return ("Gloomhaven rules, full-hex sight" + (frostSight ? " (the game's setting)" : ""), MonsterRules.Gloomhaven.WithSight(false));
        yield return ("Gloomhaven rules, corner-to-corner sight" + (frostSight ? "" : " (the game's setting)"), MonsterRules.Gloomhaven);
        yield return ("Gloomhaven rules, full-hex sight, disadvantage ignored", MonsterRules.Gloomhaven.WithSight(false) with { ConsidersDisadvantage = false });
        yield return ("Frosthaven rules", MonsterRules.Frosthaven);
        yield return ("Jaws of the Lion rules", MonsterRules.JawsOfTheLion);
    }

    private static void Print(TextWriter output, string name, AgreementReport report, int listed, bool showBoards)
    {
        output.WriteLine();
        output.WriteLine($"== {name}");
        output.WriteLine($"   {report.Agreed} of {report.Compared} compared turns agree ({report.Agreement:P1}); {report.AgreedAmbiguously} of those had an uncertain actor, so {report.StrictAgreement:P1} agree for certain");
        foreach (var group in report.Turns.Where(t => t.Outcome == TurnOutcome.Skipped).GroupBy(t => t.Detail).OrderByDescending(g => g.Count()))
            output.WriteLine($"   skipped {group.Count(),4}  {group.Key}");
        foreach (var group in report.Turns.Where(t => t.Outcome is not (TurnOutcome.Agree or TurnOutcome.Skipped)).GroupBy(t => t.Outcome))
            output.WriteLine($"   {group.Key,-22} {group.Count(),4}");

        foreach (var turn in report.Turns.Where(t => t.Outcome is not (TurnOutcome.Agree or TurnOutcome.Skipped)).Take(listed))
        {
            var card = turn.CardId == 0 ? "" : $" card {turn.CardId}";
            output.WriteLine($"   round {turn.Round,2} {turn.ClassId}{card}: {turn.Outcome}{(turn.Ambiguous ? " (uncertain actor)" : "")}: {turn.Detail}");
            if (showBoards && turn.Board is not null)
                output.WriteLine(turn.Board);
        }
    }

    private static void PrintOrdered(TextWriter output, string journal, OrderedTally tally)
    {
        output.WriteLine($"{journal}: end tiles of the monsters still to act at {tally.Moments} character turns, {tally.Compared} followed to the end of their own");
        output.WriteLine($"   cards not known, each on its own  {tally.Today,5}");
        output.WriteLine($"   cards known, each on its own      {tally.Alone,5}");
        output.WriteLine($"   cards known, in turn order        {tally.Ordered,5}");
    }

    private sealed record Options(string Journal, string Rules, string Ruleset, int Listed, bool Boards, bool Ordered);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var boards = false;
        var ordered = false;
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] == "--boards")
            {
                boards = true;
                continue;
            }
            if (args[i] == "--ordered")
            {
                ordered = true;
                continue;
            }
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
                return null;
            values[args[i]] = args[++i];
        }
        if (values.Keys.Any(key => key is not ("--journal" or "--rules" or "--ruleset" or "--list")))
            return null;
        if (!values.TryGetValue("--journal", out var journal) || !values.TryGetValue("--rules", out var rules))
            return null;
        var ruleset = values.GetValueOrDefault("--ruleset", "campaign");
        if (ruleset is not ("campaign" or "guildmaster"))
            return null;
        var listed = DefaultListed;
        if (values.TryGetValue("--list", out var count) && (!int.TryParse(count, out listed) || listed < 0))
            return null;
        return new Options(journal, rules, ruleset, listed, boards, ordered);
    }
}
