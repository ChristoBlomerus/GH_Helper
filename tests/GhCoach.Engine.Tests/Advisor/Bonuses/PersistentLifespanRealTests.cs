using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Bonuses;

/// <summary>
/// The persistent cards of the export, by behaviour, and how long they stay on the board in your saved journals (docs/phase-4-plan.md §4g, G1):
/// the figure <c>P</c> that caps how many later rounds a persistent bonus is priced for. The lifespans are reported, not asserted: they say how
/// your tables play. Skipped unless GHCOACH_EXPORT_DIR (and, for the lifespans, GHCOACH_JOURNAL_DIR) is set, like the other real tests.
/// </summary>
public sealed class PersistentLifespanRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string Persistent = "Persistent";
    private const string NoBehaviour = "(none)";

    /// <summary>What a persistent card does while it is up: its behaviours (a card may have more than one) and the uses its tracker lists.</summary>
    private sealed record Bonus(string Behaviour, int Uses);

    private RulesDatabase Rules()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        return fixture.Database;
    }

    [Fact]
    public void The_persistent_cards_are_listed_by_behaviour_and_class_and_blood_hunger_reads_as_five_uses()
    {
        var rules = Rules();
        var byBehaviour = new SortedDictionary<string, List<(AbilityCard Card, int Uses)>>(StringComparer.Ordinal);
        foreach (var card in rules.AbilityCards.Values.OrderBy(card => card.Id))
        {
            if (BonusOf(card) is { } bonus)
            {
                if (!byBehaviour.TryGetValue(bonus.Behaviour, out var list))
                    byBehaviour[bonus.Behaviour] = list = [];
                list.Add((card, bonus.Uses));
            }
        }

        output.WriteLine($"persistent cards that are not songs: {byBehaviour.Values.Sum(list => list.Count)} of {rules.AbilityCards.Count}");
        foreach (var (behaviour, cards) in byBehaviour.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var limited = cards.Where(card => card.Uses > 0).ToList();
            output.WriteLine($"  {behaviour}: {cards.Count} cards, {cards.Select(card => card.Card.ClassId).Distinct().Count()} classes, "
                + $"{limited.Count} with a tracker{(limited.Count == 0 ? string.Empty : $" (uses {string.Join("/", limited.Select(card => card.Uses).Distinct().Order())})")}; "
                + string.Join(", ", cards.Take(6).Select(card => card.Card.Id)));
        }

        var bloodHunger = BonusOf(rules.AbilityCards[499]);
        Assert.NotNull(bloodHunger);
        Assert.Equal("DuringActionAbilityOnAttackAbilityFinished", bloodHunger.Behaviour);
        Assert.Equal(5, bloodHunger.Uses);
    }

    [Fact]
    public void A_persistent_card_stays_up_for_a_median_number_of_rounds_in_your_journals()
    {
        var rules = Rules();
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        var persistent = rules.AbilityCards.Values
            .Select(card => (card.Id, Bonus: BonusOf(card)))
            .Where(pair => pair.Bonus is not null)
            .ToDictionary(pair => pair.Id, pair => pair.Bonus!);

        var finished = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        var censored = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            foreach (var scenario in Scenarios(JournalReader.Read(File.ReadLines(journal)).Events))
                Track(scenario, persistent, finished, censored);
        }
        Assert.SkipWhen(finished.Count + censored.Count == 0, "None of the saved journals shows a persistent card on the board.");

        var allFinished = finished.Values.SelectMany(list => list).ToList();
        var allCensored = censored.Values.SelectMany(list => list).ToList();
        output.WriteLine("rounds a persistent card stays up after the round it was played in (last round listed less first round listed)");
        output.WriteLine($"  all: {allFinished.Count} ended on the board (median {Describe(allFinished)}), {allCensored.Count} still up when the scenario ended (median {Describe(allCensored)})");
        foreach (var behaviour in finished.Keys.Union(censored.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            finished.TryGetValue(behaviour, out var ended);
            censored.TryGetValue(behaviour, out var open);
            output.WriteLine($"  {behaviour}: {ended?.Count ?? 0} ended ({Describe(ended ?? [])}), {open?.Count ?? 0} open at the scenario's end ({Describe(open ?? [])})");
        }
    }

    /// <summary>The persistent bonus a card puts on the board, other than a song; null for a card with none. A card with several gives its behaviours joined and the most uses.</summary>
    private static Bonus? BonusOf(AbilityCard card)
    {
        var bonuses = CardEffects.Leaves(CardEffects.Of(card.Top).Concat(CardEffects.Of(card.Bottom)))
            .Where(effect => effect.Duration == Persistent && !SongReader.IsSong(effect))
            .Select(effect => effect.Raw.Map("ActiveBonus"))
            .OfType<YMapping>()
            .ToList();
        if (bonuses.Count == 0)
            return null;
        var behaviours = bonuses.Select(bonus => bonus.Str("Behaviour") ?? NoBehaviour).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new Bonus(string.Join("+", behaviours), bonuses.Max(UsesOf));
    }

    /// <summary>How many uses a bonus's tracker lists; 0 when it has none.</summary>
    private static int UsesOf(YMapping bonus) =>
        bonus["XPTracker"] is YSequence xp ? xp.Items.Length : bonus["Tracker"] is YSequence tracker ? tracker.Items.Length : 0;

    /// <summary>
    /// Follows each persistent card through a scenario's live lines, per character: a run starts when the card first appears among the active
    /// cards and ends when it is gone. A run is cut when the round goes back (a reload), and the ones open at the scenario's end are kept apart.
    /// </summary>
    private static void Track(
        IReadOnlyList<JournalEvent> scenario,
        Dictionary<int, Bonus> persistent,
        SortedDictionary<string, List<int>> finished,
        SortedDictionary<string, List<int>> censored)
    {
        var runs = new Dictionary<(string ClassId, int Card), (int First, int Last)>();
        var previous = int.MinValue;
        foreach (var entry in scenario.Where(entry => entry.Kind == JournalKind.Live))
        {
            var live = LiveState.From(entry);
            if (live.Round < previous)
                runs.Clear();
            previous = live.Round;

            var present = live.Players
                .SelectMany(player => player.ActiveCards.Distinct().Where(persistent.ContainsKey).Select(id => (player.ClassId, id)))
                .ToHashSet();
            foreach (var gone in runs.Keys.Where(key => !present.Contains(key)).ToList())
            {
                Add(finished, persistent[gone.Card].Behaviour, runs[gone].Last - runs[gone].First);
                runs.Remove(gone);
            }
            foreach (var key in present)
                runs[key] = runs.TryGetValue(key, out var run) ? (run.First, live.Round) : (live.Round, live.Round);
        }
        foreach (var (key, run) in runs)
            Add(censored, persistent[key.Card].Behaviour, run.Last - run.First);
    }

    private static void Add(SortedDictionary<string, List<int>> lengths, string behaviour, int rounds)
    {
        if (!lengths.TryGetValue(behaviour, out var list))
            lengths[behaviour] = list = [];
        list.Add(rounds);
    }

    private static string Describe(List<int> rounds)
    {
        if (rounds.Count == 0)
            return "none";
        var sorted = rounds.Order().ToList();
        var middle = sorted.Count / 2;
        var median = sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2.0;
        return $"{median:0.#}, quartiles {sorted[sorted.Count / 4]}-{sorted[sorted.Count * 3 / 4]}, longest {sorted[^1]}";
    }

    /// <summary>The journal's lines split into the scenarios the host's pipeline would see, each with all of its lines.</summary>
    private static List<List<JournalEvent>> Scenarios(IReadOnlyList<JournalEvent> events)
    {
        var segmenter = new ScenarioSegmenter();
        var result = new List<List<JournalEvent>>();
        var lines = new List<JournalEvent>();
        foreach (var entry in events)
        {
            if (segmenter.Add(entry) is not null)
            {
                result.Add(lines);
                lines = [];
            }
            lines.Add(entry);
        }
        if (lines.Count > 0)
            result.Add(lines);
        return result;
    }
}
