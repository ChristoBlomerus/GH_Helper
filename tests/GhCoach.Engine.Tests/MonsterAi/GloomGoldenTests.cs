using System.Text.Json;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// The monster-AI port against the scenarios of the *gloom* Monster Mover (MIT, Daniel Nelson; Python 3 fork by Toucan4Life): 181
/// Frosthaven, 183 Gloomhaven and 182 Jaws of the Lion scenarios on a 16 x 7 grid. <c>tests/fixtures/monster-ai/*.json</c> was extracted
/// from gloom's pytest files without running them (<c>scripts/extract-gloom-scenarios.py</c>). The fixtures keep the expected answers of
/// the Python tests except the drawn sight lines, which are display-only and not ported.
/// Answer shape: one entry per (hex the monster ends on, hexes it attacks); for each, the focus, the hex it attacks from and, for an
/// area attack, a pattern that must be among the ones found.
/// </summary>
public sealed class GloomGoldenTests
{
    private static readonly Dictionary<string, JsonDocument> Files = new();

    /// <summary>
    /// Scenarios whose expected answer in gloom lists two ways to play (marked <c>//todo</c> there) while the solver, under that rule set,
    /// ranks one above the other: Frosthaven scenario 137 expects both moves, but one group of three targets leaves the monster at
    /// disadvantage against one of them and the other group does not, and the Frosthaven rules have no earlier tie-breaker.
    /// </summary>
    private static readonly HashSet<string> OpenInGloom = ["frosthaven/test_Scenario137"];

    private static JsonElement Scenarios(string file)
    {
        lock (Files)
        {
            if (!Files.TryGetValue(file, out var document))
            {
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "GhCoach.slnx")))
                    directory = directory.Parent;
                Assert.NotNull(directory);
                document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "tests", "fixtures", "monster-ai", file + ".json")));
                Files[file] = document;
            }
            return document.RootElement;
        }
    }

    public static IEnumerable<object[]> Frosthaven() => Names("frosthaven");
    public static IEnumerable<object[]> Gloomhaven() => Names("gloomhaven");
    public static IEnumerable<object[]> JawsOfTheLion() => Names("jotl");

    private static IEnumerable<object[]> Names(string file) =>
        Scenarios(file).GetProperty("scenarios").EnumerateArray().Select(s => new object[] { s.GetProperty("name").GetString()! });

    [Theory]
    [MemberData(nameof(Frosthaven))]
    public void Frosthaven_scenario_matches_gloom(string name) => Check("frosthaven", name);

    [Theory]
    [MemberData(nameof(Gloomhaven))]
    public void Gloomhaven_scenario_matches_gloom(string name) => Check("gloomhaven", name);

    [Theory]
    [MemberData(nameof(JawsOfTheLion))]
    public void Jaws_of_the_lion_scenario_matches_gloom(string name) => Check("jotl", name);

    private static void Check(string file, string name)
    {
        var root = Scenarios(file);
        var scenario = root.GetProperty("scenarios").EnumerateArray().Single(s => s.GetProperty("name").GetString() == name);
        var situation = Build(root, scenario);

        var found = Summarize(MonsterSolver.Solve(situation));

        var expectedKeys = scenario.GetProperty("answerKeys").EnumerateArray()
            .Select(k => string.Join(",", k.EnumerateArray().Select(v => v.GetInt32()))).ToList();
        if (OpenInGloom.Contains($"{file}/{name}"))
        {
            // gloom's own test compares only as many entries as the solver returns, so it cannot tell the second one is missing.
            Assert.All(found.Keys, key => Assert.Contains(key, expectedKeys));
            expectedKeys = found.Keys.ToList();
        }
        else
        {
            Assert.Equal(expectedKeys.OrderBy(k => k, StringComparer.Ordinal), found.Keys.OrderBy(k => k, StringComparer.Ordinal));
        }

        foreach (var key in expectedKeys)
        {
            var actual = found[key];
            Assert.Equal(IntSet(scenario.GetProperty("answerFocus"), key), actual.Focus);
            Assert.Equal(IntSet(scenario.GetProperty("answerAttackLocations"), key), actual.AttackLocations);
            var pattern = IntSet(scenario.GetProperty("answerAoePattern"), key);
            if (pattern.Count > 0)
                Assert.Contains(actual.Patterns, found => found.SetEquals(pattern));
        }
    }

    private sealed record Summary(SortedSet<int> Focus, SortedSet<int> AttackLocations, List<SortedSet<int>> Patterns);

    /// <summary>The Python test's <c>map_solution</c>: group the moves by (destination, targets).</summary>
    private static Dictionary<string, Summary> Summarize(IReadOnlyList<MonsterMove> moves)
    {
        var result = new Dictionary<string, Summary>();
        foreach (var move in moves)
        {
            foreach (var destination in move.Destinations)
            {
                var key = string.Join(",", new[] { destination }.Concat(move.Targets.OrderBy(t => t)));
                if (!result.TryGetValue(key, out var summary))
                    result[key] = summary = new Summary(new SortedSet<int>(), new SortedSet<int>(), new List<SortedSet<int>>());
                if (move.AttackLocation < 0)
                    continue;
                summary.Focus.Add(move.Focus);
                summary.AttackLocations.Add(move.AttackLocation);
                foreach (var pattern in move.AoePatterns)
                    summary.Patterns.Add(new SortedSet<int>(pattern));
            }
        }
        return result;
    }

    /// <summary>The expected hexes for a key. gloom's tests write an empty set as <c>{}</c>, which is an empty dictionary in Python and an object here.</summary>
    private static SortedSet<int> IntSet(JsonElement map, string key)
    {
        var value = map.GetProperty(key);
        return value.ValueKind == JsonValueKind.Array ? new SortedSet<int>(value.EnumerateArray().Select(v => v.GetInt32())) : [];
    }

    private static MonsterSituation Build(JsonElement root, JsonElement scenario)
    {
        var width = root.GetProperty("width").GetInt32();
        var height = root.GetProperty("height").GetInt32();
        var size = width * height;

        var figures = Enumerable.Repeat(' ', size).ToArray();
        foreach (var entry in scenario.GetProperty("figures").EnumerateObject())
            figures[int.Parse(entry.Name)] = entry.Value.GetString()![0];
        var contents = Enumerable.Repeat(' ', size).ToArray();
        foreach (var entry in scenario.GetProperty("contents").EnumerateObject())
            contents[int.Parse(entry.Name)] = entry.Value.GetString()![0];
        var initiatives = new int[size];
        foreach (var entry in scenario.GetProperty("initiatives").EnumerateObject())
            initiatives[int.Parse(entry.Name)] = entry.Value.GetInt32();
        var walls = Enumerable.Range(0, size).Select(_ => new bool[6]).ToArray();
        foreach (var wall in scenario.GetProperty("walls").EnumerateArray())
            walls[wall[0].GetInt32()][wall[1].GetInt32()] = true;

        var aoe = new bool[MonsterAction.AoeSize];
        foreach (var index in scenario.GetProperty("aoe").EnumerateArray())
            aoe[index.GetInt32()] = true;

        var options = scenario.GetProperty("monster");
        int Int(string name, int fallback) => options.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
        bool Flag(string name) => options.TryGetProperty(name, out var v) && v.GetBoolean();
        var monster = new MonsterAction(
            Move: Int("action_move", 0),
            Range: Int("action_range", 0),
            Targets: Int("action_target", 1),
            Flying: Flag("flying"),
            Jumping: Flag("jumping"),
            Muddled: Flag("muddled"),
            Teleport: Flag("teleport"),
            Aoe: aoe);

        return new MonsterSituation(width, height, (MonsterRule)root.GetProperty("rule").GetInt32(), monster, figures, contents, initiatives, walls);
    }
}
