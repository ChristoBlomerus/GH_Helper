using System.Text.Json;
using GhCoach.Engine.Evaluators;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests;

/// <summary>
/// The five saved journals (captures/raw, git-ignored) through the real host. Skipped unless GHCOACH_JOURNAL_DIR points at that folder;
/// the deck check also needs GHCOACH_EXPORT_DIR (the game's ModdingExport folder). Expected numbers are from docs/phase-1-plan.md §4.1
/// and the Appendix.
/// </summary>
public sealed class RealJournalHostTests : IDisposable
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string ExportVariable = "GHCOACH_EXPORT_DIR";

    private readonly string _sessions = Path.Combine(Path.GetTempPath(), "ghcoach-real-journal-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            Directory.Delete(_sessions, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
    }

    private static string[] Journals()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");
        var files = Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal).ToArray();
        Assert.SkipWhen(files.Length == 0, "No saved journals in the folder.");
        return files;
    }

    private sealed record Replayed(JsonElement Status, JsonElement[] Dumps);

    /// <param name="rulesDirectory">The game's export folder; none by default, so the tiles are the ones a host without rules shows.</param>
    private async Task<Replayed> ReplayAsync(string journal, string? recordsDirectory = null, string? rulesDirectory = null)
    {
        var sessions = Path.Combine(_sessions, Path.GetFileNameWithoutExtension(journal));
        var options = new HostOptions(HostMode.Replay, null, journal, Instant: true, 0, rulesDirectory ?? Path.Combine(_sessions, "no-export"), "campaign", sessions, recordsDirectory);
        using var stdout = new StringWriter { NewLine = "\n" };

        var exitCode = await HostApp.RunAsync(options, TextReader.Null, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        var messages = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray();
        var status = messages.Last(message => message.GetProperty("type").GetString() == "status");
        var dumps = Directory.Exists(sessions)
            ? Directory.EnumerateFiles(sessions, "*.json").Order(StringComparer.Ordinal).Select(path => JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone()).ToArray()
            : [];
        return new Replayed(status, dumps);
    }

    /// <summary>How each scenario of the journal ended (by its index in the file), or null while it was still going.</summary>
    private static Dictionary<int, string?> ResultsOf(string journal)
    {
        var segmenter = new ScenarioSegmenter();
        var results = new Dictionary<int, string?>();
        foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
        {
            if (segmenter.Add(entry) is { } closed)
                results[closed.Index] = closed.Result;
        }
        if (segmenter.Current is { } last)
            results[last.Index] = last.Result;
        return results;
    }

    /// <summary>A figure added up over the rows of a tile; a total row adds up other rows (docs/phase-4-play-plan.md §4n), so it is left out.</summary>
    private static int Sum(Replayed replayed, string tile, string field) =>
        replayed.Dumps.Sum(dump => dump.GetProperty("tiles").GetProperty(tile).GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("kind").GetString() != "total").Sum(row => row.GetProperty(field).GetInt32()));

    [Fact]
    public async Task Every_journal_replays_with_no_bad_lines()
    {
        foreach (var journal in Journals())
        {
            var replayed = await ReplayAsync(journal);

            var status = replayed.Status.GetProperty("journal");
            Assert.Equal(0, status.GetProperty("badLines").GetInt64());
            Assert.Equal(File.ReadLines(journal).Count(line => line.Length > 0), status.GetProperty("lines").GetInt64());
            Assert.NotEmpty(replayed.Dumps);
        }
    }

    [Fact]
    public async Task The_goal_tile_kill_figures_are_the_damage_tiles_and_every_group_has_a_cell_for_each_column()
    {
        var kinds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var journal in Journals())
        {
            foreach (var dump in (await ReplayAsync(journal)).Dumps)
            {
                var tiles = dump.GetProperty("tiles");
                foreach (var group in tiles.GetProperty("goal").GetProperty("groups").EnumerateArray())
                {
                    var kind = group.GetProperty("kind").GetString()!;
                    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                    var width = group.GetProperty("columns").GetArrayLength();
                    Assert.All(group.GetProperty("rows").EnumerateArray(), row => Assert.Equal(width, row.GetProperty("cells").GetArrayLength()));

                    if (kind != "kill")
                        continue;
                    var damage = tiles.GetProperty("damage").GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("kind").GetString() != "total").ToDictionary(row => row.GetProperty("id").GetString()!, row => (row.GetProperty("effectiveDamage").GetInt32(), row.GetProperty("kills").GetInt32()));
                    foreach (var row in group.GetProperty("rows").EnumerateArray())
                    {
                        var cells = row.GetProperty("cells");
                        Assert.Equal(damage[row.GetProperty("id").GetString()!], ((int)cells[2].GetDouble(), (int)cells[1].GetDouble()));
                    }
                }
            }
        }

        // The saved runs have kill objectives; what else they have grows with every journal saved.
        Assert.True(kinds.ContainsKey("kill"), $"Goal groups seen: {string.Join(", ", kinds.Select(pair => $"{pair.Key} {pair.Value}"))}.");
    }

    [Fact]
    public async Task Journal_3_holds_two_scenarios()
    {
        var journal = Journals().Single(path => path.EndsWith("journal-3.ndjson", StringComparison.Ordinal));

        var replayed = await ReplayAsync(journal);

        Assert.Equal(2, replayed.Dumps.Length);
        Assert.Equal([1, 2], replayed.Dumps.Select(dump => dump.GetProperty("scenario").GetProperty("segment").GetInt32()));
    }

    [Fact]
    public async Task Some_but_not_all_kills_in_the_saved_runs_come_before_the_monster_acts()
    {
        var kills = 0;
        var beforeAct = 0;
        foreach (var journal in Journals())
        {
            var replayed = await ReplayAsync(journal);
            kills += Sum(replayed, "damage", "kills");
            beforeAct += Sum(replayed, "damage", "killsBeforeAct");
        }

        // The totals grow with every journal saved, so the check is on the shape: kills are counted, and an early kill is a kill.
        Assert.True(kills > 0 && beforeAct > 0 && beforeAct < kills, $"{beforeAct} of {kills} kills came before the monster acted.");
    }

    /// <summary>
    /// The effective damage of the party over a whole journal, as the stats count it: each scenario as its tiles count it (a round the game went
    /// back to, by a reload or an undo, is played again, and only the last try stands). A monster a character controlled is the party's damage too
    /// (docs/phase-4-play-plan.md §4n), and who controlled it comes from the cards' owners, so it is counted only when <paramref name="cards"/> is given.
    /// </summary>
    private static int PartyDamage(string journal, CardOwnership? cards)
    {
        var segmenter = new ScenarioSegmenter();
        var segments = new List<ScenarioSegment>();
        foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
        {
            if (segmenter.Add(entry) is { } closed)
                segments.Add(closed);
        }
        if (segmenter.Current is { } open)
            segments.Add(open);
        return segments
            .Select(segment => ScenarioStats.From(segment.Events, cards: cards))
            .Sum(report => report.Actors.Values.Where(actor => actor.Key.Type is "Player" or "HeroSummon" or ScenarioStats.ControlledType).Sum(actor => actor.EffectiveDamage));
    }

    [Fact]
    public async Task Damage_totals_equal_the_stats_of_the_whole_journal()
    {
        // This host has no rules, so it cannot know who controlled a monster: the expected figure is worked out without them too.
        foreach (var journal in Journals())
        {
            var replayed = await ReplayAsync(journal);

            Assert.Equal(PartyDamage(journal, cards: null), Sum(replayed, "damage", "effectiveDamage"));
        }
    }

    /// <summary>docs/phase-4-play-plan.md §4n: with the rules a monster a character controlled has a row under that character, and its damage is in the totals.</summary>
    [Fact]
    public async Task With_the_rules_the_damage_tile_adds_in_the_monsters_a_character_controlled()
    {
        var cards = CardOwnership.From(LoadRules());
        var export = Environment.GetEnvironmentVariable(ExportVariable)!;
        var controlled = 0;
        foreach (var journal in Journals())
        {
            var expected = PartyDamage(journal, cards);
            if (expected == PartyDamage(journal, cards: null))
                continue; // nobody controlled a monster in this journal: the test above says all there is to say about it

            controlled++;
            var replayed = await ReplayAsync(journal, rulesDirectory: export);

            Assert.Equal(expected, Sum(replayed, "damage", "effectiveDamage"));
            Assert.Contains(
                replayed.Dumps.SelectMany(dump => dump.GetProperty("tiles").GetProperty("damage").GetProperty("rows").EnumerateArray()),
                row => row.GetProperty("kind").GetString() == "controlled" && row.GetProperty("owner").ValueKind == JsonValueKind.String);
        }
        Assert.SkipWhen(controlled == 0, "None of the saved journals has a monster a character controlled.");
    }

    /// <summary>docs/phase-4-review-plan.md §4l, "measured before it ships": the records of the saved journals match their session files' tiles.</summary>
    [Fact]
    public async Task The_records_of_the_saved_journals_are_the_figures_of_their_damage_and_support_tiles()
    {
        var compared = 0;
        foreach (var journal in Journals())
        {
            var records = Path.Combine(_sessions, Path.GetFileNameWithoutExtension(journal) + "-records");
            var replayed = await ReplayAsync(journal, records);
            var attempts = Directory.EnumerateFiles(records, "*.json")
                .SelectMany(path => JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("attempts").EnumerateArray())
                .ToDictionary(attempt => attempt.GetProperty("id").GetString()!, attempt => attempt, StringComparer.Ordinal);

            var results = ResultsOf(journal);
            foreach (var dump in replayed.Dumps)
            {
                var index = dump.GetProperty("scenario").GetProperty("segment").GetInt32();
                var id = $"{dump.GetProperty("journal").GetString()}#{index}";
                if (results[index] == "resign")
                {
                    // Journal 3's first scenario ended in a resign: it has its session file, and the records keep nothing of it.
                    Assert.DoesNotContain(id, attempts.Keys);
                    continue;
                }
                var characters = attempts[id].GetProperty("characters");
                var tiles = dump.GetProperty("tiles");
                Assert.Equal("ok", tiles.GetProperty("records").GetProperty("availability").GetString());

                foreach (var row in tiles.GetProperty("damage").GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("kind").GetString() == "character"))
                {
                    var saved = characters.GetProperty(row.GetProperty("id").GetString()!);
                    Assert.Equal(row.GetProperty("effectiveDamage").GetInt32(), saved.GetProperty("damage").GetInt32());
                    Assert.Equal(row.GetProperty("kills").GetInt32(), saved.GetProperty("kills").GetInt32());
                    Assert.Equal(row.GetProperty("killsBeforeAct").GetInt32(), saved.GetProperty("killsBeforeAct").GetInt32());
                    compared++;
                }
                foreach (var row in tiles.GetProperty("support").GetProperty("rows").EnumerateArray().Where(row => row.GetProperty("kind").GetString() == "character"))
                {
                    var saved = characters.GetProperty(row.GetProperty("id").GetString()!);
                    Assert.Equal(row.GetProperty("damageShielded").GetInt32(), saved.GetProperty("shielded").GetInt32());
                    Assert.Equal(row.GetProperty("healingLanded").GetInt32(), saved.GetProperty("healing").GetInt32());
                }
            }
        }

        Assert.SkipWhen(compared == 0, "None of the saved journals has a character that dealt damage.");
    }

    [Fact]
    public async Task A_live_run_writes_the_same_scenario_files_as_an_instant_replay()
    {
        foreach (var journal in Journals())
        {
            var replayed = await ReplayAsync(journal);
            var live = await FollowLiveAsync(journal);

            Assert.Equal(replayed.Dumps.Length, live.Length);
            for (var i = 0; i < live.Length; i++)
            {
                Assert.Equal(replayed.Dumps[i].GetProperty("scenario").GetRawText(), live[i].GetProperty("scenario").GetRawText());
                Assert.Equal(replayed.Dumps[i].GetProperty("tiles").GetRawText(), live[i].GetProperty("tiles").GetRawText());
            }
        }
    }

    /// <summary>Follows a copy of the journal as a live game would have written it, until every line is read, then shuts down.</summary>
    private async Task<JsonElement[]> FollowLiveAsync(string journal)
    {
        var root = Path.Combine(_sessions, "live-" + Path.GetFileNameWithoutExtension(journal));
        var journals = Path.Combine(root, "journals");
        Directory.CreateDirectory(journals);
        File.Copy(journal, Path.Combine(journals, "journal-20261119-100000-1.ndjson"));
        var options = new HostOptions(HostMode.Live, journals, null, false, 0, Path.Combine(_sessions, "no-export"), "campaign", Path.Combine(root, "sessions"));
        var expectedLines = File.ReadLines(journal).Count(line => line.Length > 0);
        using var stdin = new OpenStdin();
        using var stdout = new SynchronizedWriter();
        var run = HostApp.RunAsync(options, stdin, stdout, TextWriter.Null, TimeProvider.System, TestContext.Current.CancellationToken);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!stdout.Lines().Any(line => line.Contains($"\"lines\":{expectedLines},")))
        {
            Assert.True(DateTime.UtcNow < deadline, "The host never read the whole journal.");
            await Task.Delay(50);
        }
        stdin.Send("{\"v\":1,\"type\":\"shutdown\"}");
        Assert.Equal(0, await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        var sessions = Path.Combine(root, "sessions");
        return [.. Directory.EnumerateFiles(sessions, "*.json").Order(StringComparer.Ordinal).Select(path => JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone())];
    }

    private sealed class OpenStdin : TextReader
    {
        private readonly System.Threading.Channels.Channel<string> _lines = System.Threading.Channels.Channel.CreateUnbounded<string>();

        public void Send(string line) => _lines.Writer.TryWrite(line);

        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            try
            {
                return await _lines.Reader.ReadAsync(cancellationToken);
            }
            catch (System.Threading.Channels.ChannelClosedException)
            {
                return null;
            }
        }
    }

    private sealed class SynchronizedWriter : StringWriter
    {
        private readonly object _gate = new();

        public override void Write(char value)
        {
            lock (_gate)
                base.Write(value);
        }

        public override void Write(string? value)
        {
            lock (_gate)
                base.Write(value);
        }

        public string[] Lines()
        {
            lock (_gate)
                return base.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    [Fact]
    public void Every_modifier_card_in_a_live_deck_is_in_the_export()
    {
        var directory = Environment.GetEnvironmentVariable(ExportVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {ExportVariable} to the ModdingExport folder to run this test.");
        var rules = RulesHolder.DefaultLoad("campaign")(new DirectoryExportSource(directory!));
        var unknown = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var journal in Journals())
        {
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events.Where(entry => entry.Kind == JournalKind.Live))
            {
                foreach (var deck in LiveState.From(entry).Players.Select(player => player.ModifierDeck).OfType<LiveModifierDeck>())
                {
                    foreach (var name in deck.Available.Keys.Concat(deck.Discarded.Keys).Where(name => !rules.Modifiers.ContainsKey(name)))
                        unknown.Add(name);
                }
            }
        }

        Assert.Empty(unknown);
    }

    /// <summary>
    /// The tiles are rebuilt from the whole scenario up to four times a second while the game runs, so the threat forecast (a monster-AI
    /// solve for every monster and every card its deck may draw) has to stay well inside that. Measured at the start of each round.
    /// </summary>
    [Fact]
    public void The_threat_forecast_is_quick_enough_to_rebuild_on_every_update()
    {
        const int BudgetMs = 1000;
        var directory = Environment.GetEnvironmentVariable(ExportVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {ExportVariable} to the ModdingExport folder to run this test.");
        var rules = RulesHolder.DefaultLoad("campaign")(new DirectoryExportSource(directory!));
        var slowest = 0L;
        var forecasts = 0;

        foreach (var journal in Journals())
        {
            var segmenter = new ScenarioSegmenter();
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
            {
                segmenter.Add(entry);
                if (entry.Kind != JournalKind.Live || entry.Phase != "SelectAbilityCardsOrLongRest" || segmenter.Current is not { Map: not null } segment)
                    continue;

                var clock = System.Diagnostics.Stopwatch.StartNew();
                var threat = OverlayStateBuilder.Build(segment, rules, RulesState.Loaded).Tiles.Threat;
                slowest = Math.Max(slowest, clock.ElapsedMilliseconds);
                Assert.Equal("ok", threat.Availability);
                forecasts++;
            }
        }

        Assert.SkipWhen(forecasts == 0, "None of the saved journals has a map line.");
        Assert.True(slowest < BudgetMs, $"The slowest rebuild took {slowest} ms (budget {BudgetMs} ms).");
    }

    /// <summary>
    /// The win chance is rebuilt on every update too (docs/phase-2-m5-plan.md §3.5): a round start's basis is worked out once, so the first time
    /// a round start is seen may take a while and every update after it has to be cheap. Every chance has to be a real number from 0 to 1.
    /// </summary>
    [Fact]
    public void The_win_chance_is_a_chance_and_quick_enough_to_rebuild_on_every_update()
    {
        const int FirstSightBudgetMs = 1000;
        const int SteadyBudgetMs = 50;
        var rules = LoadRules();
        var slowestFirst = 0L;
        var slowestSteady = 0L;
        var judged = 0;

        foreach (var journal in Journals())
        {
            var segmenter = new ScenarioSegmenter();

            // A round start is first seen when its line is new. A start is also replaced once, by the card-selection line of the same round.
            var seen = new HashSet<JournalEvent>(ReferenceEqualityComparer.Instance);
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
            {
                segmenter.Add(entry);
                if (entry.Kind != JournalKind.Live || segmenter.Current is not { RoundStarts.Count: > 0 } segment)
                    continue;

                var clock = System.Diagnostics.Stopwatch.StartNew();
                var now = ScenarioOutlook.Now(segment, rules);
                var chances = ScenarioOutlook.RoundChances(segment, rules);
                var elapsed = clock.ElapsedMilliseconds;

                var isFirstSight = segment.RoundStarts.Count(start => seen.Add(start.Live)) > 0; // counts them all, so every new line is noted
                if (isFirstSight)
                    slowestFirst = Math.Max(slowestFirst, elapsed);
                else
                    slowestSteady = Math.Max(slowestSteady, elapsed);

                foreach (var chance in chances.Select(c => c.Chance).Append(now!.Outlook.Chance).OfType<double>())
                {
                    Assert.False(double.IsNaN(chance));
                    Assert.InRange(chance, 0, 1);
                    judged++;
                }
            }
        }

        Assert.True(judged > 0, "No live line in the saved journals had a chance to judge.");
        Assert.True(slowestFirst < FirstSightBudgetMs, $"The slowest first sight of a round start took {slowestFirst} ms (budget {FirstSightBudgetMs} ms).");
        Assert.True(slowestSteady < SteadyBudgetMs, $"The slowest update inside a round took {slowestSteady} ms (budget {SteadyBudgetMs} ms).");
    }

    /// <summary>A scenario the party finished should not have looked lost when its last round began (docs/phase-2-m5-plan.md §5).</summary>
    [Fact]
    public void A_finished_scenario_looked_winnable_when_its_last_round_began()
    {
        const double Floor = 0.8;
        var rules = LoadRules();
        var checkedScenarios = 0;

        foreach (var journal in Journals())
        {
            var segmenter = new ScenarioSegmenter();
            var segments = new List<ScenarioSegment>();
            foreach (var entry in JournalReader.Read(File.ReadLines(journal)).Events)
            {
                if (segmenter.Add(entry) is { } closed)
                    segments.Add(closed);
            }
            if (segmenter.Current is { } last)
                segments.Add(last);

            foreach (var segment in segments.Where(s => s.Result == "win" && s.RoundStarts.Count > 0))
            {
                // No estimate (a required objective has no model yet, such as loot) is not a claim that the party was losing.
                if (ScenarioOutlook.RoundChances(segment, rules)[^1].Chance is not { } chance)
                    continue;
                Assert.True(chance >= Floor, $"{Path.GetFileName(journal)} scenario {segment.Index}: {chance:P1} at the start of its last round.");
                checkedScenarios++;
            }
        }

        Assert.SkipWhen(checkedScenarios == 0, "None of the saved journals has a finished scenario with live lines.");
    }

    private static RulesDatabase LoadRules()
    {
        var directory = Environment.GetEnvironmentVariable(ExportVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {ExportVariable} to the ModdingExport folder to run this test.");
        return RulesHolder.DefaultLoad("campaign")(new DirectoryExportSource(directory!));
    }
}
