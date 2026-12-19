using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.SelfPlay;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host selfplay --rules &lt;ModdingExport folder&gt; --journals &lt;folder&gt;</c>: finds the room starts of the journals in the
/// folder and plays each with every player, once for each seed (docs/phase-3-party-plan.md §3x). The report goes to stdout and one line for
/// each episode, as it ends, to stderr. It is the phase's exit gate and is run by hand; nothing in play uses it.
/// </summary>
public static class SelfPlayCommand
{
    private const string Usage =
        "Usage: GhCoach.Host selfplay --rules <ModdingExport folder> --journals <folder> [--list] [--seeds <n>] [--parallel <n>] "
        + "[--players advisor,greedy,greedy-search,advisor-in-full] [--room <part of a name>,...] [--ruleset campaign|guildmaster]";

    private const string ListFlag = "--list";
    private const int DefaultSeeds = 20;

    private static readonly ImmutableDictionary<string, SelfPlayKind> Players = new Dictionary<string, SelfPlayKind>(StringComparer.Ordinal)
    {
        ["advisor"] = SelfPlayKind.Advisor,
        ["greedy"] = SelfPlayKind.Greedy,
        ["greedy-search"] = SelfPlayKind.GreedySearch,
        ["advisor-in-full"] = SelfPlayKind.AdvisorInFull,
    }.ToImmutableDictionary(StringComparer.Ordinal);

    public static int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancel = default)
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
            if (!Directory.Exists(options.Rules))
                throw new DirectoryNotFoundException($"The rules folder doesn't exist: {options.Rules}");
            var rules = RulesHolder.DefaultLoad(options.Ruleset)(new DirectoryExportSource(options.Rules));
            var journals = Directory.EnumerateFiles(options.Journals, "*.ndjson")
                .Order(StringComparer.Ordinal)
                .Select(path => (Path.GetFileNameWithoutExtension(path), (IReadOnlyList<JournalEvent>)JournalReader.Read(File.ReadLines(path)).Events));
            var rooms = RoomStarts.Of(journals)
                .Where(room => options.Rooms.IsEmpty || options.Rooms.Any(part => room.Name.Contains(part, StringComparison.Ordinal)))
                .ToImmutableArray();

            output.WriteLine($"{rooms.Length} room starts");
            if (options.List)
            {
                foreach (var room in rooms)
                    Describe(output, room, rules);
                return 0;
            }

            var clock = Stopwatch.StartNew();
            var gate = new Lock();
            var played = 0;
            var total = rooms.Length * options.Kinds.Length * options.Seeds;
            var records = SelfPlayRun.Run(rooms, rules, options.Kinds, options.Seeds, options.Parallel, record =>
            {
                lock (gate)
                    error.WriteLine(Progress(record, ++played, total, clock.Elapsed));
            }, cancel);
            output.Write(SelfPlayReport.Text(records));
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{records.Length} episodes in {clock.Elapsed.TotalMinutes:0.0} minutes, {options.Parallel} at once"));
            return records.Any(record => record.Error is not null) ? 1 : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RulesDataException)
        {
            error.WriteLine($"selfplay failed: {ex.Message}");
            return 1;
        }
    }

    private static string Progress(EpisodeRecord record, int played, int total, TimeSpan elapsed)
    {
        var came = record.Result is { } result
            ? string.Create(CultureInfo.InvariantCulture, $"{(result.Won ? "won" : "lost")} in {result.Rounds} rounds, {result.Exhausted} exhausted, {result.Time.TotalSeconds:0} s")
            : $"broke: {record.Error!.Split('\n')[0]}";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"[{played}/{total} at {elapsed.TotalMinutes:0.0} min] {record.Room}, seed {record.Seed}, {SelfPlayReport.Name(record.Player)}: {came}");
    }

    private static void Describe(TextWriter output, RoomStart room, RulesDatabase rules)
    {
        output.WriteLine();
        output.WriteLine($"{room.Name}: {room.Map.Hexes.Length} hexes revealed");
        foreach (var figure in room.Board.Figures)
            output.WriteLine($"  {ActorNames.OfFigure(rules, figure)} at ({figure.X},{figure.Y}), {figure.Health} health");
        foreach (var player in room.Players)
            output.WriteLine($"  {ActorNames.OfCharacter(rules, player.ClassId)}: {player.HandCount} cards in hand, {player.DiscardCount} discarded, {player.LostCount} lost");
    }

    private sealed record Options(string Rules, string Journals, bool List, int Seeds, int Parallel, ImmutableArray<SelfPlayKind> Kinds, ImmutableArray<string> Rooms, string Ruleset);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var list = false;
        for (var index = 0; index < args.Count; index++)
        {
            if (args[index] == ListFlag)
            {
                list = true;
                continue;
            }
            if (args[index] is not ("--rules" or "--journals" or "--seeds" or "--parallel" or "--players" or "--room" or "--ruleset") || index + 1 >= args.Count)
                return null;
            values[args[index]] = args[++index];
        }

        if (!values.TryGetValue("--rules", out var rules) || !values.TryGetValue("--journals", out var journals))
            return null;
        if (!Positive(values, "--seeds", DefaultSeeds, out var seeds) || !Positive(values, "--parallel", Math.Max(1, Environment.ProcessorCount / 2), out var parallel))
            return null;
        var names = values.GetValueOrDefault("--players", "advisor,greedy,greedy-search").Split(',');
        if (names.Any(name => !Players.ContainsKey(name)))
            return null;
        var ruleset = values.GetValueOrDefault("--ruleset", "campaign");
        if (ruleset is not ("campaign" or "guildmaster"))
            return null;
        ImmutableArray<string> rooms = values.TryGetValue("--room", out var part) ? [.. part.Split(',')] : [];
        return new Options(rules, journals, list, seeds, parallel, [.. names.Select(name => Players[name]).Distinct()], rooms, ruleset);
    }

    private static bool Positive(Dictionary<string, string> values, string name, int otherwise, out int number)
    {
        number = otherwise;
        return !values.TryGetValue(name, out var text)
            || (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number > 0);
    }
}
