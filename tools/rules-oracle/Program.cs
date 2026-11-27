using System.Reflection;
using ScenarioRuleLibrary;
using ScenarioRuleLibrary.YML;

if (args.Length > 0 && args[0] == "deps")
{
    Deps.Run(Directory.GetFiles("libs", "*.dll").Where(f => !Path.GetFileName(f).StartsWith("UnityEngine")).ToArray());
    return 0;
}

if (args.Length > 0 && args[0] == "refs")
{
    Refs.Run(Directory.GetFiles("libs", "*.dll").Where(f => !Path.GetFileName(f).StartsWith("UnityEngine") && !Path.GetFileName(f).StartsWith("Newtonsoft")).ToArray(), args[1]);
    return 0;
}

static void Step(string name, Action action)
{
    try { action(); Console.WriteLine($"OK    {name}"); }
    catch (Exception ex)
    {
        var inner = ex; while (inner.InnerException != null) inner = inner.InnerException;
        Console.WriteLine($"FAIL  {name}: {inner.GetType().Name}: {inner.Message.Split('\n')[0]}");
        Console.WriteLine("      at " + (inner.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
    }
}

Step("load ScenarioRuleLibrary + list types", () => Console.WriteLine("      types: " + typeof(ScenarioRuleClient).Assembly.GetTypes().Length));
Step("ScenarioRuleClient.Initialise()", () => ScenarioRuleClient.Initialise());
Step("SharedClient.InitValidationRecord()", () => SharedLibrary.Client.SharedClient.InitValidationRecord());
Step("ScenarioYML.EnableLazy = false", () => ScenarioRuleLibrary.YML.ScenarioYML.EnableLazy = false);
Step("load the export through the game's own YML parsers", () => Loader.Load("export", line => Console.WriteLine("      " + line)));
Step("SRLYML.Validate()", () => Console.WriteLine("      valid: " + ScenarioRuleClient.SRLYML.Validate()));
Step("ScenarioRuleClient.LoadData() (class + monster + action managers)", () => ScenarioRuleClient.LoadData());
CCharacterClass brute = null;
Step("CharacterClassManager.Find(BruteID): the game's runtime class built from YML", () =>
{
    brute = CharacterClassManager.Find("BruteID");
    Console.WriteLine($"      {brute.CharacterID}: perks {brute.Perks.Count}, attack modifier cards {brute.AttackModifierCards.Count}, pool {brute.AttackModifierCardsPool.Count}");
});
var messages = new List<string>();
Step("ScenarioRuleClient.SetMessageHandler(recorder): the harness plays the UI", () =>
    ScenarioRuleClient.SetMessageHandler((message, processImmediately) => messages.Add(message.GetType().Name)));
CPlayerActor player = null;
Step("new CPlayerActor(...) from that class", () =>
{
    player = new CPlayerActor(new AStar.Point(0, 0), brute, 10, 10, 1, "g-player", 0, "Hero");
    Console.WriteLine($"      {player.Class.ID}: health {player.Health}/{player.MaxHealth}, level {player.Level}");
});
Step("player.Damaged(3, ...) with the game's damage code", () =>
{
    player.Damaged(3, false, null, null);
    Console.WriteLine($"      health after 3 damage: {player.Health}; messages the rules engine sent: {string.Join(", ", messages)}");
});
Step("list the loaded attack modifier cards", () =>
{
    foreach (var m in ScenarioRuleClient.SRLYML.AttackModifiers.OrderBy(m => m.Name).Take(60))
        Console.WriteLine($"      {m.Name,-22} math='{m.MathModifier}' rolling={m.Rolling} shuffle={m.Shuffle} curse={m.IsCurse} bless={m.IsBless}");
});
Step("the game's own modifier draw + expression, on hand-built decks", () =>
{
    string Run(string label, int attack, EAdvantageStatuses adv, params string[] deck)
    {
        var cards = ScenarioRuleClient.SRLYML.AttackModifiers;
        var current = deck.Select(n => cards.Single(c => c.Name == n).Copy()).ToList();
        var discarded = new List<AttackModifierYMLData>();
        var used = CActor.DrawAttackModifierCards(player, attack, adv, current, discarded, out _, out var notUsed);
        // the same expression the game builds in GameState.DrawAndApplyAttackModifierCards
        var text = "(" + attack;
        var multipliers = new List<string>();
        foreach (var card in used)
        {
            if (card.MathModifier.Contains('*') || card.MathModifier.Contains('/')) multipliers.Add(card.MathModifier);
            else text += card.MathModifier;
        }
        text += ")" + string.Concat(multipliers);
        var result = Convert.ToInt32(GameState.s_Parser.Parse(text, false));
        return $"      {label,-44} used [{string.Join(" ", used.Select(u => u.MathModifier + (u.Rolling ? "r" : "")))}] unused [{string.Join(" ", notUsed.Select(u => u.MathModifier + (u.Rolling ? "r" : "")))}]  {text} = {result}";
    }
    const string R1 = "AMC_Disarm_P1_R", P2 = "AMC_Basic_P2", M1 = "AMC_Basic_M1", T2 = "AMC_Basic_T2", T0 = "AMC_Basic_T0", P0 = "AMC_Basic_P0";
    var none = EAdvantageStatuses.None; var advantage = EAdvantageStatuses.Advantage; var disadvantage = EAdvantageStatuses.Disadvantage;
    Console.WriteLine(Run("5 +  [+1r, x2]", 5, none, R1, T2, P0));
    Console.WriteLine(Run("18 + [x2]", 18, none, T2, P0));
    Console.WriteLine(Run("5 + [+1r, x0]", 5, none, R1, T0, P0));
    Console.WriteLine(Run("5 adv [+2, -1]", 5, advantage, P2, M1, P0));
    Console.WriteLine(Run("5 adv [x2, +2]", 5, advantage, T2, P2, P0));
    Console.WriteLine(Run("5 adv [+1r, +2, +0]", 5, advantage, R1, P2, P0));
    Console.WriteLine(Run("5 adv [+1r, +1r, +2]", 5, advantage, R1, R1, P2));
    Console.WriteLine(Run("5 disadv [+2, -1]", 5, disadvantage, P2, M1, P0));
    Console.WriteLine(Run("5 disadv [+1r, -1, +0]", 5, disadvantage, R1, M1, P0));
    Console.WriteLine(Run("5 disadv [+1r, +1r, +2]", 5, disadvantage, R1, R1, P2));
});
Step("independent check: the game's real draw code, thousands of times, against GhCoach.Engine's exact odds", () =>
{
    var cards = ScenarioRuleClient.SRLYML.AttackModifiers;
    // The Brute's real 20-card deck from the game's data, plus cards with rolling effects so every branch is exercised.
    var deckNames = brute.AttackModifierCardsPool.Select(c => c.Name).Concat(new[] { "AMC_Disarm_P1_R", "AMC_Disarm_P1_R", "AMC_Fire_R", "AMC_Heal3_R" }).ToList();
    GhCoach.Engine.Odds.ModifierCardKind Kind(AttackModifierYMLData c)
    {
        var m = c.MathModifier;
        var op = m[0] == '*' ? GhCoach.Engine.RulesData.Model.ModifierOperation.Multiply : GhCoach.Engine.RulesData.Model.ModifierOperation.Add;
        return new(new GhCoach.Engine.RulesData.Model.ModifierMath(op, int.Parse(m.TrimStart('*', '+'), System.Globalization.CultureInfo.InvariantCulture)), c.Rolling);
    }
    var groups = deckNames.Select(n => Kind(cards.Single(c => c.Name == n))).GroupBy(k => k)
        .Select(g => new GhCoach.Engine.Odds.DeckGroup(g.Key, g.Count())).ToList();
    const int runs = 40000;
    const int attack = 4;
    var random = new Random(2026);
    foreach (var (adv, engineAdv) in new[]
    {
        (EAdvantageStatuses.None, GhCoach.Engine.Odds.AttackAdvantage.None),
        (EAdvantageStatuses.Advantage, GhCoach.Engine.Odds.AttackAdvantage.Advantage),
        (EAdvantageStatuses.Disadvantage, GhCoach.Engine.Odds.AttackAdvantage.Disadvantage),
    })
    {
        var counts = new Dictionary<int, int>();
        for (var run = 0; run < runs; run++)
        {
            var current = deckNames.Select(n => cards.Single(c => c.Name == n).Copy()).OrderBy(_ => random.Next()).ToList();
            var used = CActor.DrawAttackModifierCards(player, attack, adv, current, new List<AttackModifierYMLData>(), out _, out _);
            var text = "(" + attack;
            var multipliers = new List<string>();
            foreach (var card in used)
            {
                if (card.MathModifier.Contains('*') || card.MathModifier.Contains('/')) multipliers.Add(card.MathModifier);
                else text += card.MathModifier;
            }
            text += ")" + string.Concat(multipliers);
            var value = Math.Max(0, Convert.ToInt32(GameState.s_Parser.Parse(text, false)));
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }
        var exact = GhCoach.Engine.Odds.ModifierDeckOdds.Attack(groups, attack, engineAdv);
        var worst = counts.Keys.Union(exact.Probabilities.Keys).Select(v => Math.Abs(counts.GetValueOrDefault(v) / (double)runs - exact.ProbabilityOf(v))).Max();
        var mean = counts.Sum(kv => kv.Key * (double)kv.Value) / runs;
        Console.WriteLine($"      {adv,-13} game mean {mean:F3} vs engine {exact.Expected:F3}; largest probability gap {worst:F4} over {runs:N0} runs {(worst < 0.012 ? "(agree)" : "(DIFFER)")}");
    }
});
Step("validation record", () =>
{
    var failures = SharedLibrary.Client.SharedClient.ValidationRecord.RecordedFailures;
    Console.WriteLine($"      recorded failures: {failures.Count}");
    var groups = failures.GroupBy(f => System.Text.RegularExpressions.Regex.Replace(f.Message.Split((char)10)[0], @"\w*ID|[\w\-]+\.yml|\d+", "#")).OrderByDescending(g => g.Count());
    foreach (var g in groups.Take(12)) Console.WriteLine($"      {g.Count(),4}x {g.Key}");
    foreach (var f in failures.Where(f => !f.Message.StartsWith("Unrecognized reference for BruteID")).Take(5)) Console.WriteLine("      e.g. " + f.Message.Split((char)10)[0]);
});
Step("characters", () =>
{
    Console.WriteLine("      loaded: " + string.Join(", ", ScenarioRuleClient.SRLYML.Characters.Select(c => c.ID).OrderBy(x => x)));
    var other = SharedLibrary.Client.SharedClient.ValidationRecord.RecordedFailures.Where(f => !f.Message.StartsWith("Unrecognized reference")).Take(8);
    foreach (var f in other) Console.WriteLine("      other: " + f.Message.Split((char)10)[0]);
});
Step("counts", () =>
{
    var y = ScenarioRuleClient.SRLYML;
    Console.WriteLine($"      characters {y.Characters.Count}, ability cards {y.AbilityCards.Count}, monsters {y.Monsters.Count}, monster cards {y.MonsterCards.Count}, attack modifiers {y.AttackModifiers.Count}, scenarios {y.Scenarios.Count}, items {y.ItemCards.Count}");
});

return 0;
