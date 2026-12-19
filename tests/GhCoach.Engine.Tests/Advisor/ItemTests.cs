using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Items;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The items the advisor plays (docs/phase-3-completion-plan.md §3p).</summary>
public sealed class ItemTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string Actor = "BeastTyrantID";
    private const string Bear = "BeastTyrantsBearID";

    private static readonly BoardMap Row = Map("..........");

    private const string PowerPotion =
        "ID: 14\nStringID: MinorPowerPotionID\nName: n\nArt: Minor Power Potion\nUsage: Consumed\nTrigger: EntireAction\n"
        + "Data:\n  Overrides:\n    OAttack:\n      Strength: 1\n  CompareAbility:\n    AbilityType: Attack\n    Filter: Enemy";

    private const string Goggles =
        "ID: 6\nStringID: EagleEyeGogglesID\nName: n\nArt: Eagle-Eye Goggles\nUsage: Spent\nTrigger: EntireAction\n"
        + "Data:\n  Overrides:\n    OConditions:\n      AttackHasAdvantage: True\n  CompareAbility:\n    AbilityType: Attack\n    Filter: Enemy";

    private const string Haste =
        "ID: 42\nStringID: RingOfHasteID\nName: n\nArt: Ring Of Haste\nUsage: Consumed\nTrigger: AtEndOfTurn\n"
        + "Data:\n  Abilities:\n    AExtraTurn:\n      ExtraTurn: BottomAction\n      Filter: Self";

    private const string Robes =
        "ID: 100\nStringID: RobesOfSummoningID\nName: n\nArt: Robes of Summoning\nUsage: Spent\nTrigger: DuringOwnTurn\n"
        + "Data:\n  Abilities:\n    AHeal:\n      Heal: 2\n      Target: 1\n      Targeting: All\n      Filter:\n        ActorType: Summon";

    private const string StaminaPotion =
        "ID: 34\nStringID: MajorStaminaPotionID\nName: n\nArt: Major Stamina Potion\nUsage: Consumed\nTrigger: DuringOwnTurn\n"
        + "Data:\n  Abilities:\n    ARecover:\n      RecoverDiscardedCards: 2\n      Filter: [Self]";

    private const string TowerShield =
        "ID: 7\nStringID: TowerShieldID\nName: n\nArt: Tower Shield\nUsage: Spent\nTrigger: OnAttacked\n"
        + "Data:\n  ShieldValue: 2\n  CompareAbility:\n    AbilityType: Attack";

    private static ItemKit Kit(string yaml) => ItemKit.Read(CatalogueParser.ParseItem(YamlReader.Parse(yaml).Root));

    private static BoardFigure Tyrant(int x = 0) => Player(Actor, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 9) => Monster("OozeID", x) with { Health = health, MaxHealth = 9 };

    private static TurnState With(TurnState state, string item, double keep, params AbilityCard[] hand) =>
        state.WithItems([new TurnItem(Kit(item), keep)], [.. hand]);

    private static CardHalf Half(string type, int amount, string? raw = null) =>
        new([new Ability("A", type, amount, raw is null ? YMapping.Empty : YamlReader.Parse(raw).Root)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, Actor, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    [Fact]
    public void The_items_your_party_uses_are_read_from_the_export()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var items = fixture.Database!.Items;
        ItemKit Read(string id) => ItemKit.Read(items[id]);

        foreach (var card in items.Values)
            _ = ItemKit.Read(card);

        Assert.Equal((1, "Attack"), (Read("MinorPowerPotionID").Override!.Strength, Read("MinorPowerPotionID").Override!.Fits.AbilityType));
        Assert.True(Read("EagleEyeGogglesID").Override!.Advantage);
        Assert.Equal((3, "Move"), (Read("BootsOfDashingID").Override!.Strength, Read("BootsOfDashingID").Override!.Fits.AbilityType));
        Assert.NotNull(Read("VolatileBombID").Override!.Area);
        Assert.Equal(["RecoverDiscardedCards"], Read("MinorStaminaPotionID").Abilities.Select(effect => effect.Type));
        Assert.Equal(2, Read("MajorStaminaPotionID").Abilities.Single().Amount);
        Assert.Equal(["Heal"], Read("AmuletOfLifeID").Abilities.Select(effect => effect.Type));
        Assert.Equal(["Heal"], Read("RobesOfSummoningID").Abilities.Select(effect => effect.Type));
        Assert.Equal(["Infuse"], Read("MajorManaPotionID").Abilities.Select(effect => effect.Type));
        Assert.Equal(["ExtraTurn"], Read("RingOfHasteID").Abilities.Select(effect => effect.Type));
        Assert.Equal(1, Read("HawkHelmID").Override!.Range);
        Assert.Equal(2, Read("TowerShieldID").Shield);
        Assert.False(Read("StaffOfCommandID").IsPlayed);
        Assert.Contains("ExtraTurn", Read("StaffOfCommandID").NotRead);
    }

    [Fact]
    public void A_power_potion_adds_one_against_each_target()
    {
        var state = With(State(Map("..........", ".........."), Tyrant(1), Ooze(2), Monster("OozeID", 1, 1) with { Health = 9, MaxHealth = 9 }), PowerPotion, 1.0);
        var slot = new GreedyTurn.Slot(Card(1, Half("Attack", 3, "Target: 2"), Half("Move", 1)), HalfSlot.Top, false);

        var plays = ElementPlays.Of(state, slot, []).ToList();

        var both = plays.Where(one => one.Value.Hits.Length == 2).ToList();
        Assert.Equal([6.0, 8.0], both.Select(one => one.Value.Damage).Distinct().Order());
        Assert.All(both.Where(one => one.Value.Damage > 6), one => Assert.Equal("Minor Power Potion", Assert.Single(one.Value.Used).Name));
        Assert.Empty(plays[0].Value.Used);
    }

    [Fact]
    public void Goggles_give_the_whole_attack_action_advantage()
    {
        var state = With(State(Row, Tyrant(), Ooze(1)), Goggles, 0.5);
        var twice = new CardHalf([new Ability("A", "Attack", 2, YMapping.Empty), new Ability("B", "Attack", 3, YMapping.Empty)], 0, [], YMapping.Empty);

        var used = ElementPlays.Of(state, new GreedyTurn.Slot(Card(1, twice, Half("Move", 1)), HalfSlot.Top, false), [])
            .Where(one => one.Value.Used.Length > 0)
            .Select(one => Assert.Single(one.Value.Used))
            .First();

        Assert.All(used.Effects, effect => Assert.True(effect.Advantage));
        Assert.Equal("advantage", used.What);
    }

    [Fact]
    public void Ring_of_haste_adds_the_bottom_of_a_card_in_hand()
    {
        var mend = Card(3, Half("Attack", 1), Half("Heal", 3, "Filter: [Self]"));
        var state = With(State(Row, Tyrant() with { Health = 4 }, Ooze(8)), Haste, 0, mend);

        var best = TurnSearch.Rank(state, Card(1, Half("Attack", 2), Half("Move", 2)), Card(2, Half("Attack", 2), Half("Move", 2)), [], Nothing)[0];

        Assert.Equal(3, best.Halves.Length);
        Assert.Equal((3, HalfSlot.Bottom, "Ring Of Haste"), (best.Halves[2].CardId, best.Halves[2].Slot, best.Halves[2].Item));
        Assert.Equal(3.0, best.Healing, precision: 9);
    }

    [Fact]
    public void Robes_of_summoning_heal_the_bear()
    {
        var bear = Summon(Bear, 3) with { Health = 4, MaxHealth = 8 };
        var state = With(State(Row, Player("SummonerID", 0) with { Health = 8, MaxHealth = 8 }, bear, Ooze(8)), Robes, 0.5);

        var extra = Assert.Single(ItemPlays.AtEnd(state, ImmutableDictionary<string, double>.Empty, new GreedyTurn.ExposureCache(MonsterReply.Totals(Nothing))));

        Assert.Equal(2.0, extra.Value.Healing, precision: 9);
        Assert.Equal(1.5, extra.Gain, precision: 9);
        Assert.Equal("heal 2 on every summon", Assert.Single(extra.Value.Used).What);
    }

    [Fact]
    public void Robes_give_back_what_retaliate_took_off_the_bear_this_turn()
    {
        var bear = Summon(Bear, 3) with { Health = 8, MaxHealth = 8 };
        var hurt = State(Row, Tyrant(), bear, Ooze(8)).WithWear(1, SummonWear.Unhurt.Struck(3, 1.0, 8).After);

        var extra = Assert.Single(ItemPlays.AtEnd(With(hurt, Robes, 0.5), ImmutableDictionary<string, double>.Empty, new GreedyTurn.ExposureCache(MonsterReply.Totals(Nothing))));

        Assert.Equal(2.0, extra.Value.Healing, precision: 9);
    }

    [Fact]
    public void A_stamina_potion_is_worth_the_rounds_its_cards_add_and_nothing_when_the_cards_last()
    {
        var short_ = State(Row, Tyrant(), Ooze(8)).WithStamina(new StaminaPrice(1, 5, 4, 20));
        var plenty = State(Row, Tyrant(), Ooze(8)).WithStamina(new StaminaPrice(1, 5, 4, 1));
        var exposure = new GreedyTurn.ExposureCache(MonsterReply.Totals(Nothing));

        var extra = Assert.Single(ItemPlays.AtEnd(With(short_, StaminaPotion, 0), ImmutableDictionary<string, double>.Empty, exposure));

        Assert.True(extra.Gain > 0);
        Assert.Equal(2, extra.Value.Discards);
        Assert.Empty(ItemPlays.AtEnd(With(plenty, StaminaPotion, 0), ImmutableDictionary<string, double>.Empty, exposure));
    }

    [Theory]
    [InlineData(3, false)]
    [InlineData(4, true)]
    public void A_power_potion_is_kept_for_a_kill_it_makes(int health, bool used)
    {
        var state = With(State(Row, Tyrant(), Ooze(1, health)), PowerPotion, 1.0);
        static ImmutableDictionary<string, double> FourWhileAlive(LiveBoard board) =>
            ImmutableDictionary<string, double>.Empty.Add(Actor, 4.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

        var best = TurnSearch.Rank(state, Card(1, Half("Attack", 3), Half("Move", 1)), Card(2, Half("Attack", 0), Half("Move", 1)), [], FourWhileAlive)[0];

        Assert.Equal(used, best.ItemsUsed > 0);
    }

    [Fact]
    public void A_shield_item_takes_its_part_off_the_damage_still_to_come()
    {
        static ImmutableDictionary<string, double> Five(LiveBoard board) => ImmutableDictionary<string, double>.Empty.Add(Actor, 5.0);
        var bare = State(Row, Tyrant(), Ooze(8));
        var first = Card(1, Half("Attack", 1), Half("Move", 0));
        var second = Card(2, Half("Attack", 1), Half("Move", 0));

        var without = TurnSearch.Rank(bare, first, second, [], Five)[0];
        var armoured = TurnSearch.Rank(With(bare, TowerShield, 0.5), first, second, [], Five)[0];

        Assert.Equal(without.Exposure - 1.5, armoured.Exposure, precision: 9);
    }
}
