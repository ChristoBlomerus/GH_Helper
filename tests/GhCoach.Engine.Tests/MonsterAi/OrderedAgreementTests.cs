using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// How often the likeliest tile the forecast gives each monster still to act is where it really ended, in order and each on its own
/// (docs/phase-3-completion-plan.md §3n, N5). Two monsters up a corridor from one character: the first takes the only hex next to it.
/// </summary>
public sealed class OrderedAgreementTests
{
    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}""";

    private static BoardMap Map() => BoardMap.From(JournalReader.Read([Corridor]).Events.Single());

    private static RulesDatabase Rules()
    {
        var monster = MonsterParser.Parse(YamlReader.Parse("Parser: Enemy\nID: OozeID\nLocKey: $OozeID$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [901, 902]\nLevel1:\n    Health: 6\n    Move: 3\n    Attack: 2\n    Range: 0\n    Target: 1\n").Root);
        MonsterAbilityCard Card(int id) => MonsterCardParser.Parse(YamlReader.Parse($"Parser: EnemyCard\nID: {id}\nInitiative: 20\nShuffle: False\nData:\n    Abilities:\n        Move1:\n            Move: 0\n        Attack1:\n            Attack: 0\n").Root);
        return new RulesDatabase(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty.Add("OozeID", monster),
            MonsterCards: new[] { Card(901), Card(902) }.ToImmutableDictionary(card => card.Id),
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));
    }

    private static BoardFigure Monster(int x, int? card = 901) => new(FigureRole.Monster, "OozeID", "enemy", x, 0, 1, [], false, [], "", 6) { Card = card };

    private static BoardFigure Hero(int x) => new(FigureRole.Player, "AxeID", "", x, 0, 1, [], false, [], "", 20);

    private static LiveBoard Board(params BoardFigure[] figures) => new(1, "ActionSelection", [.. figures]);

    private static RecordedMonsterTurn Turn(LiveBoard before, LiveBoard after) => new(1, "", "OozeID", 901, null, before, after, null, []);

    [Fact]
    public void Each_monster_is_counted_by_whether_its_turn_left_it_on_its_likeliest_tile()
    {
        var rules = Rules();
        var board = Board(Hero(0), Monster(3), Monster(4));
        var between = Board(Hero(0), Monster(1), Monster(4));

        var tally = OrderedAgreement.Moment(rules, Map(), board, MonsterDeckTracker.From(rules, [], 1), [Turn(board, between), Turn(between, between)]);

        // On its own the second monster is expected next to the Axe as well, where the first one stands.
        Assert.Equal(new OrderedTally(Moments: 1, Compared: 2, Today: 1, Alone: 1, Ordered: 2), tally);
    }

    [Fact]
    public void A_moment_the_order_does_not_apply_to_is_not_counted()
    {
        var rules = Rules();

        var tally = OrderedAgreement.Moment(rules, Map(), Board(Hero(0), Monster(3, card: null)), MonsterDeckTracker.From(rules, [], 1), []);

        Assert.Equal(new OrderedTally(0, 0, 0, 0, 0), tally);
    }
}
