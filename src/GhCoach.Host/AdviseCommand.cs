using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host;

/// <summary>
/// <c>GhCoach.Host advise --journal &lt;file&gt; --rules &lt;ModdingExport folder&gt; --round &lt;n&gt; [--actor &lt;class id&gt;] [--top &lt;n&gt;] [--greedy | --select [--plan]]</c>:
/// prints the best turns the search finds (the greedy baseline with <c>--greedy</c>) for each character's turn in a round of a recorded journal, next to what was played
/// (docs/phase-3-plan.md, P3-M4); with <c>--select</c> it prints the best pairs of cards each character could have taken into the round, next to the pair
/// they took (P3-M5), and with <c>--plan</c> besides it the party's cards chosen together (docs/phase-3-party-plan.md §3v). It is how the
/// advisor is read against real play before it has a tile.
/// </summary>
public static class AdviseCommand
{
    private const string Usage = "Usage: GhCoach.Host advise --journal <file> --rules <ModdingExport folder> --round <n> [--actor <class id>] [--top <n>] [--ruleset campaign|guildmaster] [--greedy | --select [--plan]]";
    private const string GreedyFlag = "--greedy";
    private const string SelectFlag = "--select";
    private const string PlanFlag = "--plan";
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
        PrintItems(output, advice.Items);
        if (PlayText.ElementsLine(advice.Turn.Start.Before.Elements) is { } elements)
            output.WriteLine($"   {elements}");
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
            foreach (var line in PlayText.ItemLines(option)
                         .Concat(PlayText.ElementLines(rules, option.ElementNotes))
                         .Concat(PlayText.SummonLines(rules, option.SummonNotes))
                         .Concat(PlayText.AllyLines(rules, option.AllyNotes))
                         .Concat(PlayText.BonusLines(rules, option.BonusNotes))
                         .Concat(PlayText.RedirectLines(rules, option.Redirects)))
                output.WriteLine($"        {line}");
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
            var choices = selection.Chosen.Select(pair => (ClassId: pair.Key, Chosen: pair.Value))
                .Concat(selection.Rested.Select(classId => (ClassId: classId, Chosen: ImmutableArray<int>.Empty)))
                .ToList();
            var advised = new List<SelectionAdvice>();
            foreach (var (classId, chosen) in choices.Where(choice => options.Actor is null || choice.ClassId == options.Actor))
            {
                var clock = Stopwatch.StartNew();
                var advice = CardSelectionAdvisor.For(selection, classId, rules, events);
                PrintSelection(output, selection.Round, advice, chosen, PlayText.ElementsLine(selection.Board.Elements), rules, options.Top, clock.Elapsed);
                advised.Add(advice);
            }
            if (options.Plan)
                PrintPlan(output, selection, PartyFollowUp.At(selection, advised, rules, events)?.Run(), choices.ToDictionary(choice => choice.ClassId, choice => choice.Chosen), rules);
        }
    }

    /// <summary>The party's plan for a recorded card choice, each character's cards marked when they are the ones it took.</summary>
    private static void PrintPlan(
        TextWriter output,
        RecordedSelection selection,
        LivePlan? plan,
        IReadOnlyDictionary<string, ImmutableArray<int>> chosen,
        RulesDatabase rules)
    {
        output.WriteLine();
        if (plan is null)
        {
            output.WriteLine($"== round {selection.Round}, no party plan: fewer than two characters have advice to choose between");
            return;
        }

        output.WriteLine($"== round {selection.Round}, the party's plan: {Number(plan.Value, signed: true)} against {Number(plan.OwnValue, signed: true)} for each character's own best ({plan.Millis} ms)");
        foreach (var seat in plan.Characters)
        {
            var took = chosen.TryGetValue(seat.ClassId, out var cards) && cards.Order().SequenceEqual(seat.Cards.Order());
            output.WriteLine($"   {GhCoach.Engine.Advisor.ActorNames.OfCharacter(rules, seat.ClassId)}{(seat.Changed ? " (changed)" : "")}: {seat.Play.Title}{(took ? "  <- taken" : "")}");
            foreach (var step in seat.Play.Steps)
                output.WriteLine($"        {step}");
        }
        output.WriteLine($"   {plan.Summary}");
    }

    private static void PrintSelection(TextWriter output, int round, SelectionAdvice advice, ImmutableArray<int> chosen, string? elements, RulesDatabase rules, int top, TimeSpan took)
    {
        output.WriteLine();
        // No cards chosen is a long rest.
        var rested = chosen.IsEmpty;
        output.WriteLine($"== round {round} card selection, {advice.ClassId}: {(rested ? "rested" : $"took cards {string.Join(" + ", chosen)}")}");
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
        PrintItems(output, advice.Items);
        output.WriteLine($"   {ranked.Weighed} of {ranked.Possible} pairs weighed in {took.TotalMilliseconds:0} ms{cutNote}");
        if (elements is not null)
            output.WriteLine($"   {elements}");

        var choices = ranked.Choices;
        var taken = choices.ToList().FindIndex(choice => rested
            ? choice.Rest?.Kind == RestKind.Long
            : choice.Pair is { } pair && IsPair(pair, chosen));
        var gap = taken < 0 ? 0 : choices[0].Best.Score - choices[taken].Best.Score;
        var what = rested ? "the long rest" : "the pair taken";
        output.WriteLine(
            // A short rest is listed with its best pair only.
            taken < 0 ? $"   {what} is not among the choices listed"
            : gap <= TieTolerance ? $"   {what} scores the same as the best (it is {taken + 1} of {choices.Length} only by the order that ties are put in)"
            : $"   {what} ranks {taken + 1} of {choices.Length}, {Number(gap)} below the best");

        for (var rank = 0; rank < Math.Min(top, choices.Length); rank++)
            PrintChoice(output, rank, choices[rank], rank == taken, rules);

        var unpriced = choices.SelectMany(choice => choice.Best.Unpriced).Distinct(StringComparer.Ordinal).ToList();
        if (unpriced.Count > 0)
            output.WriteLine($"   not priced, so any pair that gives these up looks better than it is: {string.Join(", ", unpriced)}");
        output.WriteLine("   not weighed: the turns a pair leaves in the deck, what the other characters do (their summons are)");
    }

    private static void PrintChoice(TextWriter output, int rank, CardChoiceOption choice, bool taken, RulesDatabase rules)
    {
        var title = choice.Rest is { } resting ? PlayText.RestTitle(rules, resting) : PlayText.PairTitle(rules, choice.Pair!);
        output.WriteLine($"   {rank + 1}. {Number(choice.Best.Score, signed: true)}  {title}{(taken ? "  <- taken" : "")}");
        if (choice.Rest is { } rest)
            output.WriteLine($"        {PlayText.RestLine(rules, rest)}");
        if (choice.Pair is { } timed && PlayWhy.WhenItActs(PlayTiming.Of(timed, rules)) is { Length: > 0 } when)
            output.WriteLine($"        {when}");
        var best = choice.Best;
        IEnumerable<AbilityCard> cards = choice.Pair is { } pair ? [pair.First, pair.Second] : [];
        PrintOpening(output, best, rules);
        foreach (var half in best.Halves)
        {
            output.WriteLine($"        {Half(rules, cards, half)}");
            foreach (var line in PlayText.CommandedLines(rules, half))
                output.WriteLine($"            {line}");
        }
        foreach (var line in PlayText.ItemLines(best).Concat(PlayText.ElementLines(rules, best.ElementNotes)).Concat(PlayText.SummonLines(rules, best.SummonNotes)).Concat(PlayText.AllyLines(rules, best.AllyNotes)).Concat(PlayText.BonusLines(rules, best.BonusNotes)))
            output.WriteLine($"        {line}");
        // When a deck is split, the figures above average these boards and the halves are the likeliest board's.
        foreach (var line in choice.Pair is { } split ? PlayText.BoardLines(rules, cards, split.Cases) : [])
            output.WriteLine($"        {line}");
    }

    private static bool IsPair(CardPair pair, ImmutableArray<int> chosen) =>
        chosen.Length == 2 && new[] { pair.First.Id, pair.Second.Id }.Order().SequenceEqual(chosen.Order());

    private static string Half(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half) => PlayText.HalfLine(rules, cards, half);

    private static void PrintItems(TextWriter output, ImmutableArray<string> items)
    {
        if (!items.IsEmpty)
            output.WriteLine($"   items: {string.Join(", ", items)}");
    }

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

    private sealed record Options(string Journal, string Rules, string Ruleset, int Round, string? Actor, int Top, bool Greedy, bool Select, bool Plan);

    private static Options? Parse(IReadOnlyList<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        bool greedy = false, select = false, plan = false;
        for (var i = 0; i < args.Count;)
        {
            if (args[i] is GreedyFlag or SelectFlag or PlanFlag)
            {
                greedy |= args[i] == GreedyFlag;
                select |= args[i] == SelectFlag;
                plan |= args[i] == PlanFlag;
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
        if (plan && (!select || values.ContainsKey("--actor")))
            return null; // a party plan is a card choice's, for every character
        return ruleset is "campaign" or "guildmaster" ? new Options(journal, rules, ruleset, round, values.GetValueOrDefault("--actor"), top, greedy, select, plan) : null;
    }
}
