using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host advise --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt; --round &lt;n&gt; [--actor &lt;class id&gt;] [--top &lt;n&gt;] [--greedy | --select]</c>:
/// prints the best turns the search finds (the greedy baseline with <c>--greedy</c>) for each character's turn in a round of a recorded journal, next to what was played
/// (docs/phase-3-plan.md, P3-M4); with <c>--select</c> it prints the best pairs of cards each character could have taken into the round, next to the pair
/// they took (P3-M5). It is how the advisor is read against real play before it has a tile.
/// </summary>
public static class AdviseCommand
{
    private const string Usage = "Usage: GhCoach.Host advise --journal <file> --rules <ModdingExport folder> --round <n> [--actor <class id>] [--top <n>] [--ruleset campaign|guildmaster] [--greedy | --select]";
    private const string GreedyFlag = "--greedy";
    private const string SelectFlag = "--select";
    private const int DefaultTop = 3;
    private const double TieTolerance = 0.05;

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
            if (options.Select)
            {
                AdviseSelections(journal.Events, rules, options, output);
                return 0;
            }

            var turns = RecordedTurns.Of(RecordedHalfExtractor.Extract(journal.Events))
                .Where(turn => turn.Round == options.Round && (options.Actor is null || turn.Actor == options.Actor))
                .ToList();
            if (options.Greedy)
                output.WriteLine("ranked by the greedy baseline: each half is played for the most it does at that moment, without looking at what the next half can do from there");
            if (turns.Count == 0)
                output.WriteLine($"no turns recorded in round {options.Round}{(options.Actor is { } actor ? $" for {actor}" : "")}");
            foreach (var turn in turns)
            {
                var clock = Stopwatch.StartNew();
                var advice = TurnAdvisor.For(turn, rules, journal.Events, greedy: options.Greedy);
                Print(output, advice, rules, options.Top, clock.Elapsed);
            }
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RulesDataException)
        {
            error.WriteLine($"advise failed: {ex.Message}");
            return 1;
        }
    }

    private static void Print(TextWriter output, TurnAdvice advice, RulesDatabase rules, int top, TimeSpan took)
    {
        var turn = advice.Turn;
        output.WriteLine();
        output.WriteLine($"== round {turn.Round}, {turn.Actor}: played {string.Join(" then ", turn.Halves.Select(Played))}");
        if (advice.Unavailable is { } reason)
        {
            output.WriteLine($"   no advice: {reason}");
            return;
        }

        output.WriteLine($"   cards: {string.Join(", ", advice.Cards.Select(card => $"{CardsTileBuilder.CardName(rules, card)} ({card.Id})"))}; {advice.Options.Length} of {advice.Possible} turns weighed in {took.TotalMilliseconds:0} ms{(advice.Complete ? "" : " (out of time: the best turn may be one that was not weighed)")}");
        var rank = 0;
        foreach (var option in advice.Options.Take(top))
        {
            output.WriteLine($"   {++rank}. {Number(option.Score, signed: true)}  damage {Number(option.Damage)}, kills {Number(option.Kills)}, healing {Number(option.Healing)}, still to take {Number(option.Exposure)}");
            PrintOpening(output, option, rules);
            foreach (var half in option.Halves)
            {
                output.WriteLine($"        {Half(rules, advice.Cards, half)}");
                foreach (var line in PlayText.CommandedLines(rules, half))
                    output.WriteLine($"            {line}");
            }
        }

        // Across every turn weighed, not only the ones listed: a turn that gives up an effect with no price looks cheaper than it is.
        var unpriced = advice.Options.SelectMany(option => option.Unpriced).Distinct(StringComparer.Ordinal).ToList();
        if (unpriced.Count > 0)
            output.WriteLine($"   not priced, so any turn that gives these up looks better than it is: {string.Join(", ", unpriced)}");
    }

    /// <summary>The pairs of cards each character who chose in the round could have taken, best first, and where the pair they took ranks.</summary>
    private static void AdviseSelections(IReadOnlyList<JournalEvent> events, RulesDatabase rules, Options options, TextWriter output)
    {
        var selections = RecordedSelections.Of(events).Where(selection => selection.Round == options.Round).ToList();
        if (selections.Count == 0)
            output.WriteLine($"no card selection recorded in round {options.Round}");

        foreach (var selection in selections)
        {
            foreach (var rested in selection.Rested.Where(classId => options.Actor is null || classId == options.Actor))
            {
                output.WriteLine();
                output.WriteLine($"== round {selection.Round} card selection, {rested}: rested");
            }
            foreach (var (classId, chosen) in selection.Chosen.Where(pair => options.Actor is null || pair.Key == options.Actor))
            {
                var clock = Stopwatch.StartNew();
                var advice = CardSelectionAdvisor.For(selection, classId, rules, events);
                PrintSelection(output, selection.Round, advice, chosen, rules, options.Top, clock.Elapsed);
            }
        }
    }

    private static void PrintSelection(TextWriter output, int round, SelectionAdvice advice, ImmutableArray<int> chosen, RulesDatabase rules, int top, TimeSpan took)
    {
        output.WriteLine();
        output.WriteLine($"== round {round} card selection, {advice.ClassId}: took cards {string.Join(" + ", chosen)}");
        if (advice.Unavailable is { } reason)
        {
            output.WriteLine($"   no advice: {reason}");
            return;
        }

        var ranked = advice.Ranked;
        var cutNote = ranked.Weighed < ranked.Possible
            ? " (out of time: the best pair may be one that was not weighed)"
            : ranked.Cut > 0 ? $" ({ranked.Cut} of them by fewer than all their turns, so they may rank lower than they should)" : "";
        if (advice.Note is { } note)
            output.WriteLine($"   {note}");
        output.WriteLine($"   hand: {string.Join(", ", advice.Hand.Select(card => $"{CardsTileBuilder.CardName(rules, card)} ({card.Id})"))}");
        output.WriteLine($"   {ranked.Weighed} of {ranked.Possible} pairs weighed in {took.TotalMilliseconds:0} ms{cutNote}");

        var taken = ranked.Pairs.ToList().FindIndex(pair => IsPair(pair, chosen));
        var gap = taken < 0 ? 0 : ranked.Pairs[0].Score - ranked.Pairs[taken].Score;
        output.WriteLine(
            taken < 0 ? "   the pair taken was not weighed"
            : gap <= TieTolerance ? $"   the pair taken scores the same as the best (it is {taken + 1} of {ranked.Pairs.Length} only by the order that ties are put in)"
            : $"   the pair taken ranks {taken + 1} of {ranked.Pairs.Length}, {Number(gap)} below the best");

        var rank = 0;
        foreach (var pair in ranked.Pairs.Take(top))
        {
            output.WriteLine($"   {++rank}. {Number(pair.Score, signed: true)}  {PlayText.PairTitle(rules, pair)}{(IsPair(pair, chosen) ? "  <- taken" : "")}");
            if (PlayWhy.WhenItActs(PlayTiming.Of(pair, rules)) is { Length: > 0 } when)
                output.WriteLine($"        {when}");
            PrintOpening(output, pair.Best, rules);
            foreach (var half in pair.Best.Halves)
            {
                output.WriteLine($"        {Half(rules, [pair.First, pair.Second], half)}");
                foreach (var line in PlayText.CommandedLines(rules, half))
                    output.WriteLine($"            {line}");
            }
        }

        var unpriced = ranked.Pairs.SelectMany(pair => pair.Best.Unpriced).Distinct(StringComparer.Ordinal).ToList();
        if (unpriced.Count > 0)
            output.WriteLine($"   not priced, so any pair that gives these up looks better than it is: {string.Join(", ", unpriced)}");
        output.WriteLine("   not weighed: the cards a pair loses, a long rest, what the other characters do (their summons are)");
    }

    private static bool IsPair(CardPair pair, ImmutableArray<int> chosen) =>
        chosen.Length == 2 && new[] { pair.First.Id, pair.Second.Id }.Order().SequenceEqual(chosen.Order());

    private static string Half(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half) => PlayText.HalfLine(rules, cards, half);

    private static void PrintOpening(TextWriter output, TurnOption option, RulesDatabase rules)
    {
        foreach (var opening in option.Opening)
            output.WriteLine($"        {PlayText.OpeningLine(rules, opening)}");
    }

    /// <summary>What the player did with one half, as the game's ability events say it.</summary>
    private static string Played(RecordedHalf half)
    {
        var abilities = half.Abilities.Where(ability => ability.Actor == half.Actor)
            .Select(ability => ability.Strength is { } strength ? $"{ability.Type} {strength}" : ability.Type);
        var marker = half.DefaultAbility is { } defaultAbility ? $" (default: {defaultAbility})" : "";
        return $"card {half.CardId}: {string.Join(", ", abilities)}{marker}";
    }

    private static string Number(double value, bool signed = false) =>
        value.ToString(signed ? "+0.0;-0.0;0.0" : "0.0", CultureInfo.InvariantCulture);

    private sealed record Options(string Journal, string Rules, string Ruleset, int Round, string? Actor, int Top, bool Greedy, bool Select);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        bool greedy = false, select = false;
        for (var i = 0; i < args.Count;)
        {
            if (args[i] is GreedyFlag or SelectFlag)
            {
                greedy |= args[i] == GreedyFlag;
                select |= args[i] == SelectFlag;
                i++;
                continue;
            }
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Count)
                return null;
            values[args[i]] = args[i + 1];
            i += 2;
        }
        if (values.Keys.Any(key => key is not ("--journal" or "--rules" or "--round" or "--actor" or "--top" or "--ruleset")))
            return null;
        if (!values.TryGetValue("--journal", out var journal) || !values.TryGetValue("--rules", out var rules))
            return null;
        if (!values.TryGetValue("--round", out var roundText) || !int.TryParse(roundText, NumberStyles.None, CultureInfo.InvariantCulture, out var round) || round < 1)
            return null;
        var top = DefaultTop;
        if (values.TryGetValue("--top", out var topText) && (!int.TryParse(topText, NumberStyles.None, CultureInfo.InvariantCulture, out top) || top < 1))
            return null;
        var ruleset = values.GetValueOrDefault("--ruleset", "campaign");
        if (greedy && select)
            return null; // the greedy baseline plays a turn; there is no baseline to choose cards by
        return ruleset is "campaign" or "guildmaster" ? new Options(journal, rules, ruleset, round, values.GetValueOrDefault("--actor"), top, greedy, select) : null;
    }
}
