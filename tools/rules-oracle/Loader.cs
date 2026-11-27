using System.Reflection;
using ScenarioRuleLibrary;

// Loads the export through the game's own per-type parsers, the way YMLLoading.ProcessYMLFile dispatches them.
static class Loader
{
    // Parser: <name> on a file's first line -> the CSRLYMLModeData collection that processes it (from GH.Runtime YMLLoading).
    static readonly Dictionary<string, string> Collections = new()
    {
        ["HeroSummon"] = "HeroSummons", ["Character"] = "Characters", ["AbilityCard"] = "AbilityCards", ["ItemCard"] = "ItemCards",
        ["Perk"] = "Perks", ["Enhancements"] = "Enhancements", ["IconGlossary"] = "IconGlossary", ["AttackModifier"] = "AttackModifiers",
        ["AttackModifierDeck"] = "AttackModifierDecks", ["EnemyCard"] = "MonsterCards", ["Enemy"] = "Monsters", ["TreasureTable"] = "TreasureTables",
        ["Scenario"] = "Scenarios", ["MonsterData"] = "MonsterData", ["Rooms"] = "ScenarioRooms", ["ScenarioAbility"] = "ScenarioAbilities",
        ["CharacterResources"] = "CharacterResources", ["ItemConfig"] = "ItemConfigs", ["AbilityCardConfig"] = "AbilityCardConfigs",
        ["CharacterConfig"] = "CharacterConfigs", ["MonsterConfig"] = "MonsterConfigs", ["MapConfig"] = "MapConfigs",
    };

    public static readonly Dictionary<string, int> FailuresByParser = new();
    public static string FirstStack;

    public static void Load(string export, Action<string> report)
    {
        var yml = ScenarioRuleClient.SRLYML;
        yml.MapMode = ScenarioManager.EDLLMode.Guildmaster;
        yml.YMLMode = CSRLYML.EYMLMode.StandardRuleset;

        var layers = new List<(string Dir, object Data)>();
        foreach (var d in new[] { "Global", "DLC_JoTL/Global", "DLC_Solo/Global", "Shared", "DLC_JoTL/Shared", "DLC_Solo/Shared" })
            layers.Add((Path.Combine(export, d), yml.GlobalData));
        foreach (var d in new[] { "Guildmaster", "DLC_JoTL/Guildmaster", "DLC_Solo/Guildmaster" })
            layers.Add((Path.Combine(export, d), yml.RulesetData));

        int ok = 0, failed = 0, skipped = 0;
        var failures = new List<string>();
        string[] order = { "RemoveYML", "HeroSummon", "AttackModifier", "AttackModifierDeck", "Character", "AbilityCard", "ItemCard", "Perk", "Enhancements", "IconGlossary", "EnemyCard", "Enemy", "MonsterData", "TreasureTable", "Rooms", "ScenarioAbility", "Scenario", "CharacterResources", "ItemConfig", "AbilityCardConfig", "CharacterConfig", "MonsterConfig", "MapConfig" };
        var work = new List<(int Parser, int Layer, string File, string ParserName, object Data)>();
        for (var layer = 0; layer < layers.Count; layer++)
        {
            var (dir, data) = layers[layer];
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.yml", SearchOption.AllDirectories))
            {
                var first = File.ReadLines(file).First();
                var parser = first.Contains(':') ? first.Split(':')[1].Trim() : "";
                var index = Array.IndexOf(order, parser);
                if (index < 0 || !Collections.ContainsKey(parser)) { skipped++; continue; }
                work.Add((index, layer, file, parser, data));
            }
        }
        foreach (var (_, _, file, parser, data) in work.OrderBy(w => w.Parser).ThenBy(w => w.Layer).ThenBy(w => w.File, StringComparer.Ordinal))
        {
            var collection = data.GetType().GetProperty(Collections[parser]).GetValue(data);
            var process = collection.GetType().GetMethods().First(m => m.Name == "ProcessFile" && m.GetParameters().Length >= 2 && m.GetParameters()[0].ParameterType == typeof(StreamReader));
            using var reader = new StreamReader(file);
            try
            {
                reader.ReadLine(); // the parser line, as the game's loader consumes it
                if ((bool)process.Invoke(collection, new object[] { reader, Path.GetFileName(file) }.Concat(new object[process.GetParameters().Length - 2]).ToArray())) ok++;
                else { failed++; FailuresByParser[parser] = FailuresByParser.GetValueOrDefault(parser) + 1; if (failures.Count < 8) failures.Add($"{parser}: {Path.GetFileName(file)} returned false"); }
            }
            catch (Exception ex)
            {
                failed++;
                var inner = ex; while (inner.InnerException != null) inner = inner.InnerException;
                FailuresByParser[parser] = FailuresByParser.GetValueOrDefault(parser) + 1;
                FirstStack ??= inner.StackTrace;
                if (failures.Count < 8) failures.Add($"{parser}: {Path.GetFileName(file)}: {inner.GetType().Name}: {inner.Message.Split((char)10)[0]}");
            }
        }
        report($"files processed ok: {ok}, failed: {failed}, skipped (campaign-level parsers): {skipped}");
        foreach (var f in failures) report("  " + f);
        report("failures by parser: " + string.Join(", ", FailuresByParser.Select(p => p.Key + "=" + p.Value)));
        report("first stack:");
        foreach (var line in (FirstStack ?? "").Split((char)10).Take(6)) report("  " + line.TrimEnd());
    }
}
