using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The traps a card laid, found on an old journal's map (docs/phase-3-plan.md §3j, "Traps the cards lay"): a trap that turns up on a hex
/// that was already revealed, after a placement, does what the card that placed it says; any other trap does the level's damage.
/// </summary>
public sealed class PlacedTrapsTests
{
    private const int Archer = 538;
    private const int FlameDemon = 635;
    private const int Mine = 30;

    private static string J(string text) => text.Replace('\'', '"');

    /// <summary>A row of <paramref name="width"/> revealed hexes, with a trap prop on each of <paramref name="traps"/> and the map line's own description of some.</summary>
    private static string MapLine(int width, int[] traps, string described = "")
    {
        var hexes = string.Join(',', Enumerable.Range(0, width).Select(x => $"[{x},0,1,0,-1]"));
        var props = string.Join(',', traps.Select(x => $"[{x},0,'Trap']"));
        var own = described.Length == 0 ? "" : $",'traps':[{described}]";
        return J($"{{'v':1,'kind':'map','round':1,'width':{width},'height':1,'houseRules':'None','hexes':[{hexes}],'props':[{props}]{own}}}");
    }

    /// <summary>One of the events the game writes for a trap an ability lays: by default the one after which the trap is on the board.</summary>
    private static string Placement(int card, string cardType = "MonsterAbility", string state = "SpawnTrap", string sub = "AbilityComplete") =>
        J($"{{'v':1,'kind':'event','t':1,'data':{{'$type':'SEventAbilityTrap','TrapState':'{state}','AbilitySubType':'{sub}','CardID':{card},'CardType':'{cardType}','ActorClassID':'BanditArcherID','Round':1}}}}");

    private static MonsterAbilityCard MonsterCard(int id, string trap) =>
        MonsterCardParser.Parse(YamlReader.Parse(
            $"Parser: EnemyCard\nID: {id}\nInitiative: 14\nShuffle: False\nData:\n    Abilities:\n        Move1:\n            Move: -1\n        Trap1:\n            Trap:\n{trap}").Root);

    private const string ThreeDamage = "                TrapName: BearTrap\n                Damage: 3\n";
    private const string FourDamage = "                TrapName: BearTrap\n                Damage: 4\n";

    private static CardHalf HalfWith(string abilities) => new(AbilityParser.ParseAll(YamlReader.Parse(abilities).Root), 0, [], YMapping.Empty);

    private static AbilityCard ClassCard(int id, CardHalf top, CardHalf bottom) =>
        new(id, "TinkererID", $"$card{id}$", "1", 20, CardPile.Lost, CardPile.Discard, top, bottom);

    private static RulesDatabase Rules(IEnumerable<MonsterAbilityCard> monsterCards, params AbilityCard[] classCards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: classCards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: monsterCards.ToImmutableDictionary(card => card.Id),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static readonly RulesDatabase Cards = Rules([MonsterCard(Archer, ThreeDamage), MonsterCard(FlameDemon, FourDamage)]);

    /// <summary>The traps the map the advisor reads ends up with, given the lines before it.</summary>
    private static ImmutableArray<BoardTrap> After(RulesDatabase rules, string[] before, string map) =>
        PlacedTraps.Complete(BoardMap.From(JournalReader.Read([map]).Events.Single()), JournalReader.Read(before).Events, rules).Traps;

    private static string Describe(BoardTrap trap) => $"({trap.X},{trap.Y}) {trap.Damage} [{string.Join(',', trap.Conditions)}] {trap.AdjacentRange}";

    [Fact]
    public void A_trap_that_turns_up_after_a_placement_does_what_the_card_says_and_the_scenarios_stays_unlisted()
    {
        var traps = After(Cards, [MapLine(8, [6]), Placement(Archer)], MapLine(8, [3, 6]));

        Assert.Equal(["(3,0) 3 [] 0"], traps.Select(Describe));
    }

    [Fact]
    public void The_map_a_moment_reads_may_be_the_last_line_before_it_as_well_as_a_later_one()
    {
        var map = MapLine(8, [3, 6]);

        var traps = After(Cards, [MapLine(8, [6]), Placement(Archer), map], map);

        Assert.Equal(["(3,0) 3 [] 0"], traps.Select(Describe));
    }

    [Fact]
    public void A_map_with_no_trap_unlisted_is_returned_as_it_is()
    {
        var map = BoardMap.From(JournalReader.Read([MapLine(8, [6], "[6,0,5,[],0]")]).Events.Single());

        var completed = PlacedTraps.Complete(map, JournalReader.Read([MapLine(8, []), Placement(Archer)]).Events, Cards);

        Assert.Same(map, completed);
    }

    [Fact]
    public void A_trap_on_a_hex_the_party_has_only_just_seen_is_not_one_that_was_placed()
    {
        var traps = After(Cards, [MapLine(6, []), Placement(Archer)], MapLine(8, [7]));

        Assert.Empty(traps);
    }

    [Fact]
    public void A_trap_that_turns_up_with_no_placement_is_left_to_the_levels_damage()
    {
        Assert.Empty(After(Cards, [MapLine(8, [6])], MapLine(8, [3, 6])));
    }

    [Fact]
    public void Each_new_trap_after_placements_of_one_card_does_what_that_card_says()
    {
        var traps = After(Cards, [MapLine(8, []), Placement(Archer), Placement(Archer)], MapLine(8, [2, 5]));

        Assert.Equal(["(2,0) 3 [] 0", "(5,0) 3 [] 0"], traps.Select(Describe));
    }

    [Fact]
    public void Placements_of_cards_that_do_different_things_leave_the_new_trap_unknown()
    {
        Assert.Empty(After(Cards, [MapLine(8, []), Placement(Archer), Placement(FlameDemon)], MapLine(8, [2])));
    }

    [Fact]
    public void A_placement_whose_trap_never_showed_gives_its_card_to_no_later_trap()
    {
        var traps = After(Cards, [MapLine(8, []), Placement(Archer), MapLine(8, [])], MapLine(8, [4]));

        Assert.Empty(traps);
    }

    [Fact]
    public void A_trap_the_map_line_describes_keeps_what_it_says()
    {
        var map = BoardMap.From(JournalReader.Read([MapLine(8, [3, 6], "[3,0,9,[],0]")]).Events.Single());

        var traps = PlacedTraps.Complete(map, JournalReader.Read([MapLine(8, [6]), Placement(Archer)]).Events, Cards).Traps;

        Assert.Equal(["(3,0) 9 [] 0"], traps.Select(Describe));
    }

    [Fact]
    public void Only_the_event_that_puts_the_trap_on_the_board_counts_as_a_placement()
    {
        var steps = new[]
        {
            Placement(Archer, state: "CheckForDelayedDrops", sub: "AbilityStart"),
            Placement(Archer, state: "SelectTrapPosition", sub: "AbilityPerform"),
            Placement(Archer, state: "TrapDone", sub: "AbilityEnded"),
        };

        Assert.Empty(After(Cards, [MapLine(8, []), .. steps], MapLine(8, [3])));
    }

    [Fact]
    public void A_trap_set_off_and_laid_again_on_the_same_hex_does_what_the_later_card_says()
    {
        var before = new[] { MapLine(8, []), Placement(Archer), MapLine(8, [3]), MapLine(8, []), Placement(FlameDemon) };

        Assert.Equal(["(3,0) 4 [] 0"], After(Cards, before, MapLine(8, [3])).Select(Describe));
    }

    [Fact]
    public void A_card_the_rules_do_not_have_gives_nothing()
    {
        Assert.Empty(After(Cards, [MapLine(8, []), Placement(999)], MapLine(8, [3])));
    }

    [Fact]
    public void A_class_card_that_lays_one_trap_gives_its_data_and_the_conditions_come_along()
    {
        var mine = ClassCard(
            Mine,
            HalfWith("TTrap:\n    Trap:\n        TrapName: PoisonMine\n        Damage: 2\n        Conditions: Poison\n        AdjacentRange: 1\n"),
            HalfWith("BMove:\n    Move: 4\n"));

        var traps = After(Rules([], mine), [MapLine(8, []), Placement(Mine, "CharacterAbility")], MapLine(8, [3]));

        Assert.Equal(["(3,0) 2 [Poison] 1"], traps.Select(Describe));
    }

    [Fact]
    public void A_class_card_that_lays_a_different_trap_in_each_half_is_not_told_apart()
    {
        var both = ClassCard(
            Mine,
            HalfWith("TTrap:\n    Trap:\n        TrapName: StunMine\n        Damage: 0\n        Conditions: Stun\n"),
            HalfWith("BTrap:\n    Trap:\n        TrapName: DamageMine\n        Damage: 6\n"));

        Assert.Empty(After(Rules([], both), [MapLine(8, []), Placement(Mine, "CharacterAbility")], MapLine(8, [3])));
    }
}

/// <summary>
/// The traps somebody laid that sprang in the saved journals, against what the advisor would now say they do. Skipped without
/// GHCOACH_EXPORT_DIR, and the journals' part without GHCOACH_JOURNAL_DIR too.
/// </summary>
public sealed class PlacedTrapsRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    private static int LastMapBefore(IReadOnlyList<JournalEvent> lines)
    {
        for (var index = lines.Count - 1; index >= 0; index--)
        {
            if (lines[index].Kind == JournalKind.Map)
                return index;
        }
        return -1;
    }

    private static IEnumerable<(int X, int Y)> TrapHexes(BoardMap map) => map.Props.Where(prop => prop.Kind == "Trap").Select(prop => (prop.X, prop.Y));

    [Fact]
    public void A_laid_trap_that_sprang_and_is_explained_by_a_placement_did_what_the_advisor_says()
    {
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(
            fixture.Database is null || string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory),
            $"Set {RealExportFixture.Variable} and {JournalVariable} to run this test.");

        var (explained, unexplained) = (0, 0);
        var misses = new List<string>();
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var events = JournalReader.Read(File.ReadLines(journal)).Events;
            for (var at = 0; at < events.Length; at++)
            {
                var entry = events[at];
                if (entry.Type != "SEventObjectPropTrap" || entry.Str("ObjectPropSubType") != "Activated" || entry.Str("OwnerGuid") is not { Length: > 0 })
                    continue;

                var before = PlayedHistory.Before(events, at);
                var mapAt = LastMapBefore(before);
                var nextMap = events.Skip(at).FirstOrDefault(line => line.Kind == JournalKind.Map);
                var line = $"{Path.GetFileName(journal)} line {at}: {entry.Int("Damage")} damage";
                if (mapAt < 0 || nextMap is null)
                {
                    output.WriteLine($"{line}, no map line on one side of it");
                    unexplained++;
                    continue;
                }

                var map = BoardMap.From(before[mapAt]);
                var gone = TrapHexes(map).Except(TrapHexes(BoardMap.From(nextMap))).ToList();
                var listed = gone.Count == 1
                    ? PlacedTraps.Complete(map, before, fixture.Database!).Traps.Where(trap => (trap.X, trap.Y) == gone[0]).Select(trap => trap.Damage).Cast<int?>().FirstOrDefault()
                    : null;
                if (listed is not { } damage)
                {
                    output.WriteLine($"{line}, no placement explains it, so it is priced at the level's damage");
                    unexplained++;
                    continue;
                }

                explained++;
                output.WriteLine($"{line}, the advisor says {damage}");
                if (damage != entry.Int("Damage"))
                    misses.Add(line);
            }
        }

        output.WriteLine($"{explained} laid traps that sprang are explained by a placement; {unexplained} are not");
        Assert.SkipWhen(explained == 0, "No saved journal has a laid trap going off after a placement it records.");
        Assert.True(misses.Count == 0, string.Join(Environment.NewLine, misses));
    }
}
