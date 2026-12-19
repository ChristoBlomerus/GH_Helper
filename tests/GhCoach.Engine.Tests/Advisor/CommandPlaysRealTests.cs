using System.Collections.Immutable;
using System.Diagnostics;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// How many ways the commands in your saved journals can go (docs/phase-3-plan.md §3j, B1): for each command on each recorded turn and card
/// choice, on the board at its start, the plays each summon it can pick may make that differ in what they come to, and what pricing them
/// costs. Report only, to choose how many the search keeps; set GHCOACH_BENCHMARKS as well as the two folders to run it.
/// </summary>
public sealed class CommandPlaysRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string BenchmarkVariable = "GHCOACH_BENCHMARKS";
    private const double Percentile = 0.95;
    private const double SameBenefit = 1e-9;

    /// <summary>One summon one command could pick, at the start of a moment.</summary>
    private sealed record Measured(string Moment, int CardId, string Summon, int Legal, int Different, int TiedAtBest, double Milliseconds);

    [Fact]
    public void The_plays_each_command_allows_are_counted_and_timed()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable(BenchmarkVariable) is null, $"Set {BenchmarkVariable} to report this.");
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var rules = fixture.Database!;
        var commands = CommandRules.From(rules);
        var measured = new List<Measured>();
        var commandsSeen = 0;
        var withNoSummon = 0;
        var withSeveralSummons = 0;
        var halvesWithSeveralCommands = 0;

        foreach (var (moment, map, board, line, actorClass, cardIds) in Moments(directory!))
        {
            var actor = board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == actorClass);
            if (actor < 0)
                continue;
            var start = TurnState.For(map, board, actor);
            var player = LiveState.From(line).Players.FirstOrDefault(candidate => candidate.ClassId == actorClass);
            var deck = player?.ModifierDeck is { } modifiers ? DeckSummarizer.DrawGroups(modifiers, rules.Modifiers) : [];

            foreach (var cardId in cardIds.Where(rules.AbilityCards.ContainsKey))
            {
                var card = rules.AbilityCards[cardId];
                foreach (var half in new[] { card.Top, card.Bottom })
                {
                    var inHalf = LegalPlays.PlayedBy(CardEffects.Of(half, card.Id)).Where(effect => effect.Type == Command.Type).ToList();
                    if (inHalf.Count > 1)
                        halvesWithSeveralCommands++;
                    foreach (var command in inHalf)
                    {
                        commandsSeen++;
                        var pick = commands.PickedBy(command, start);
                        // The summons alone: an ally character's action (§3q) is not what this measures.
                        var summons = pick.Figures.Where(figure => start.Live.Figures[figure].Role == FigureRole.HeroSummon).ToList();
                        if (summons.Count == 0)
                            withNoSummon++;
                        if (summons.Count > 1)
                            withSeveralSummons++;
                        foreach (var summon in summons)
                            measured.Add(Measure(moment, cardId, start, summon, command, commands, deck));
                    }
                }
            }
        }

        Assert.SkipWhen(measured.Count == 0, "None of the saved journals has a command with a summon to pick.");
        output.WriteLine($"{commandsSeen} commands on recorded turns and card choices: {withNoSummon} with no summon to pick, {withSeveralSummons} with more than one; {halvesWithSeveralCommands} halves with two commands or more");
        output.WriteLine($"{measured.Count} summon and command pairs priced");
        Spread("legal plays", measured.Select(one => (double)one.Legal));
        Spread("plays that differ", measured.Select(one => (double)one.Different));
        Spread("of them tied at the best (damage + healing - retaliate)", measured.Select(one => (double)one.TiedAtBest));
        Spread("milliseconds to price them", measured.Select(one => one.Milliseconds));
        foreach (var limit in new[] { 4, 8, 12, 16, 24, 32 })
            output.WriteLine($"  at most {limit,2} different: {100.0 * measured.Count(one => one.Different <= limit) / measured.Count:0}%; ties at the best fit in {limit}: {100.0 * measured.Count(one => one.TiedAtBest <= limit) / measured.Count:0}%");
        foreach (var byCard in measured.GroupBy(one => (one.CardId, one.Summon)).OrderByDescending(group => group.Max(one => one.Different)))
        {
            var different = byCard.Select(one => one.Different).Order().ToList();
            output.WriteLine($"  card {byCard.Key.CardId} {byCard.Key.Summon}: {different.Count} times, different {different[0]} to {different[^1]}, median {different[different.Count / 2]}");
        }
    }

    private void Spread(string what, IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        var p95 = sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * Percentile) - 1)];
        output.WriteLine($"  {what}: median {sorted[sorted.Count / 2]:0.##}, p95 {p95:0.##}, most {sorted[^1]:0.##}");
    }

    private static Measured Measure(
        string moment, int cardId, TurnState start, int summon, CardEffect command, CommandRules commands, ImmutableArray<DeckGroup> deck)
    {
        var state = start.WithLive(start.Live, summon);
        var nested = Command.For(command, commands.Summons[state.Actor.ClassId]);
        var clock = Stopwatch.StartNew();
        var plays = LegalPlays.Of(state, nested).Select(play => (Play: play, Value: PlayValues.Of(state, nested, play, deck))).ToList();
        clock.Stop();

        var different = plays.GroupBy(pair => TurnSearch.EffectKey(pair.Play, pair.Value))
            .Select(group => group.Max(pair => pair.Value.Damage + pair.Value.Healing - pair.Value.RetaliateTaken))
            .ToList();
        var best = different.Count == 0 ? 0 : different.Max();
        return new Measured(moment, cardId, state.Actor.ClassId, plays.Count, different.Count, different.Count(benefit => benefit >= best - SameBenefit), clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>Each recorded turn (its two cards) and each recorded card choice (the whole hand), with the board it starts on.</summary>
    private static IEnumerable<(string Moment, BoardMap Map, LiveBoard Board, JournalEvent Line, string Actor, ImmutableArray<int> Cards)> Moments(string directory)
    {
        foreach (var journal in Directory.EnumerateFiles(directory, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            var name = Path.GetFileName(journal);
            foreach (var turn in RecordedTurns.Of(RecordedHalfExtractor.Extract(events)))
            {
                if (turn.Start.Map is not { } map || turn.Start.BeforeLine is not { } line)
                    continue;
                var acting = turn.Start.Before.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Player && figure.ClassId == turn.Actor);
                if (acting is not null)
                    yield return ($"{name} r{turn.Round} turn", map, turn.Start.Before, line, turn.Actor, acting.CardsPlayed);
            }

            foreach (var selection in RecordedSelections.Of(events))
            {
                if (selection.Map is not { } map)
                    continue;
                var players = LiveState.From(selection.Line).Players;
                foreach (var (classId, _) in selection.Chosen)
                {
                    var hand = players.FirstOrDefault(player => player.ClassId == classId)?.HandCards ?? [];
                    yield return ($"{name} r{selection.Round} choice", map, selection.Board, selection.Line, classId, [.. hand]);
                }
            }
        }
    }
}
