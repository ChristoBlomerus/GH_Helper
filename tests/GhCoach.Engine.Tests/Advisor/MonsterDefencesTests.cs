using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A monster's Shield and Retaliate: its stat card's, and its ability card's once drawn (docs/phase-3-plan.md §3i, Step 1).</summary>
public sealed class MonsterDefencesTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string Elite = "HoundEliteID";

    private static readonly BoardMap Row = Map(".......");

    /// <summary>Half the cards add nothing, half are ×0: a coin flip between the attack and a miss.</summary>
    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static MonsterDefences Hounds(int shield = 0, int retaliate = 0, int range = 1) =>
        new(figure => figure.ClassId == Elite
            ? new MonsterDefence(shield, retaliate > 0 ? [new Retaliation(retaliate, range)] : [])
            : MonsterDefence.None);

    private static BoardFigure Hound(int x, int health) => Monster(Elite, x) with { Health = health, MaxHealth = health };

    private static BoardFigure Bear(int x = 0, int health = 20) => Summon("BeastTyrantBearID", x) with { Health = health, MaxHealth = 20 };

    private static BoardFigure Brute(int x = 0) => Player("BruteID", x) with { Health = 12, MaxHealth = 12 };

    /// <summary>The play that attacks, ending on tile <paramref name="endX"/> when that is given.</summary>
    private static PlayValue Attacking(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck, int? endX = null)
    {
        var play = LegalPlays.Of(state, half).First(candidate =>
            candidate.Steps.OfType<TargetStep>().Any(step => step.Type == "Attack" && !step.Targets.IsEmpty)
            && (endX is null || state.Board.TileOf(candidate.EndHex).X == endX));
        return PlayValues.Of(state, half, play, deck);
    }

    // ---- the shield ----

    [Fact]
    public void A_shield_comes_off_every_outcome_of_the_draw()
    {
        var state = State(Row, Brute(), Hound(1, 3)).WithDefences(Hounds(shield: 1));

        var value = Attacking(state, [Effect("Attack", 3)], CoinFlip);

        var hit = Assert.Single(value.Hits);
        Assert.Equal(1.0, hit.Damage, 9); // 3 less 1 half the time, nothing the other half
        Assert.Equal(0.0, hit.KillChance, 9); // 2 does not take the 3 it has, though 3 would
    }

    [Fact]
    public void A_shield_never_takes_an_attack_below_nothing()
    {
        var state = State(Row, Brute(), Hound(1, 5)).WithDefences(Hounds(shield: 2));

        var value = Attacking(state, [Effect("Attack", 1)], []);

        Assert.Equal(0.0, value.Damage, 9);
    }

    [Fact]
    public void Pierce_takes_that_much_off_the_shield()
    {
        var state = State(Row, Brute(), Hound(1, 3)).WithDefences(Hounds(shield: 1));

        var value = Attacking(state, [Effect("Attack", 3) with { Pierce = 1 }], CoinFlip);

        Assert.Equal(1.5, value.Damage, 9);
        Assert.Equal(0.5, value.Kills, 9);
    }

    [Fact]
    public void Poison_adds_before_the_shield_takes_off()
    {
        var state = State(Row, Brute(), Monster(Elite, 1, 0, "enemy", "Poison") with { Health = 9, MaxHealth = 9 }).WithDefences(Hounds(shield: 2));

        var value = Attacking(state, [Effect("Attack", 2)], []);

        Assert.Equal(1.0, value.Damage, 9);
    }

    // ---- the retaliate ----

    [Fact]
    public void An_attack_on_an_adjacent_retaliating_monster_is_paid_for_unless_it_kills()
    {
        var state = State(Row, Bear(), Hound(1, 4)).WithDefences(Hounds(retaliate: 3));

        var value = Attacking(state, [Effect("Attack", 4)], CoinFlip);

        Assert.Equal(1.5, value.RetaliateTaken, 9); // 3 half the time, when the attack misses and the hound survives
    }

    [Fact]
    public void A_ranged_attack_from_beyond_the_retaliate_s_range_takes_nothing()
    {
        var state = State(Row, Bear(), Hound(2, 10)).WithDefences(Hounds(retaliate: 3));

        var value = Attacking(state, [Effect("Attack", 4, range: 3)], []);

        Assert.Equal(0.0, value.RetaliateTaken, 9);
    }

    [Fact]
    public void A_retaliate_that_reaches_further_is_paid_from_further()
    {
        var state = State(Row, Bear(), Hound(2, 10)).WithDefences(Hounds(retaliate: 3, range: 2));

        var value = Attacking(state, [Effect("Attack", 4, range: 3)], []);

        Assert.Equal(3.0, value.RetaliateTaken, 9);
    }

    [Fact]
    public void An_attack_that_surely_kills_takes_nothing()
    {
        var state = State(Row, Bear(), Hound(1, 3)).WithDefences(Hounds(retaliate: 3));

        var value = Attacking(state, [Effect("Attack", 4)], []);

        Assert.Equal(0.0, value.RetaliateTaken, 9);
    }

    [Fact]
    public void The_distance_is_counted_from_the_hex_the_attack_is_made_from()
    {
        var state = State(Row, Bear(), Hound(3, 10)).WithDefences(Hounds(retaliate: 3));

        var value = Attacking(state, [Effect("Move", 2), Effect("Attack", 4)], [], endX: 2);

        Assert.Equal(3.0, value.RetaliateTaken, 9);
    }

    [Fact]
    public void A_retaliate_never_takes_more_than_the_attacker_has()
    {
        var state = State(Row, Bear(health: 2), Hound(1, 10)).WithDefences(Hounds(retaliate: 3));

        var value = Attacking(state, [Effect("Attack", 4)], []);

        Assert.Equal(2.0, value.RetaliateTaken, 9);
    }

    [Fact]
    public void A_play_is_worth_what_it_does_less_the_retaliate_it_takes()
    {
        var state = State(Row, Bear(), Hound(1, 10)).WithDefences(Hounds(retaliate: 3));
        var value = Attacking(state, [Effect("Attack", 4)], []);

        var worth = GreedyTurn.Benefit(state, value, null, ImmutableDictionary<string, double>.Empty);

        Assert.Equal(1.0, worth, 9); // 4 dealt, 3 taken
    }

    // ---- in a turn ----

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "BruteID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    [Fact]
    public void A_turn_adds_the_retaliate_to_the_damage_still_to_take_and_no_shield_takes_it_off()
    {
        var state = State(Row, Brute(), Hound(1, 20)).WithDefences(Hounds(retaliate: 3));
        var strike = Card(1, Half("Attack", 5), Half("Move", 1));
        var guard = Card(2, Half("Move", 1), Half("Shield", 2));
        static ImmutableDictionary<string, double> TwoComing(LiveBoard board) => ImmutableDictionary<string, double>.Empty.Add("BruteID", 2.0);

        var turns = TurnSearch.Rank(state, strike, guard, [], TwoComing);

        var both = turns.First(turn => turn.Halves.Any(half => half.CardId == 1 && half.Slot == HalfSlot.Top && !half.IsDefault)
            && turn.Halves.Any(half => half.CardId == 2 && half.Slot == HalfSlot.Bottom && !half.IsDefault));
        Assert.Equal(3.0, both.Exposure, 9); // the shield takes the 2 coming off, and not the retaliate
        Assert.Equal(2.0, both.Score, 9);
        var attack = both.Halves.Single(half => half.CardId == 1);
        Assert.Contains(attack.Steps, step => step.EndsWith("(takes 3 from its retaliate)", StringComparison.Ordinal));
    }

    [Fact]
    public void One_attacker_pays_no_more_than_it_has_over_a_whole_turn()
    {
        var state = State(Row, Brute() with { Health = 4 }, Hound(1, 30)).WithDefences(Hounds(retaliate: 3));
        var first = Card(1, Half("Attack", 5), Half("Move", 1));
        var second = Card(2, Half("Move", 1), Half("Attack", 5));

        var turns = TurnSearch.Rank(state, first, second, [], Nothing);

        var twice = turns.First(turn => turn.Halves.All(half => !half.IsDefault && half.Value.Hits.Length == 1));
        Assert.Equal(4.0, twice.Exposure, 9);
    }

    // ---- what the stat card and the ability card give ----

    private static MonsterStats Stats(int shield, int retaliate, int range) =>
        new(6, 10, 3, 3, 0, 1, shield, retaliate, range, 0, false, [], [], ImmutableDictionary<string, StatFormula>.Empty, YMapping.Empty);

    private static MonsterAbilityCard Drawn(params (string Type, int Amount, string Body)[] abilities) =>
        new(1, 20, false, [.. abilities.Select((ability, index) => new Ability($"A{index}", ability.Type, ability.Amount, YamlReader.Parse(ability.Body).Root))]);

    [Fact]
    public void The_stat_card_s_retaliate_reaches_as_far_as_it_says()
    {
        var defence = MonsterDefence.Of(Stats(1, 3, 1), drawn: null);

        Assert.Equal(1, defence.Shield);
        Assert.Equal(3, defence.RetaliateAt(1));
        Assert.Equal(0, defence.RetaliateAt(2));
    }

    [Fact]
    public void A_drawn_card_s_shield_and_retaliate_are_added_to_the_stat_card_s()
    {
        var card = Drawn(("Shield", 1, "Shield: 1\nFilter: Self\n"), ("Retaliate", 2, "Retaliate: 2\nFilter: Self\n"));

        var defence = MonsterDefence.Of(Stats(0, 3, 1), card);

        Assert.Equal(1, defence.Shield);
        Assert.Equal(5, defence.RetaliateAt(1));
    }

    [Fact]
    public void A_card_s_retaliate_has_a_range_of_its_own_and_of_one_when_it_gives_none()
    {
        var card = Drawn(("Retaliate", 2, "Retaliate: 2\nFilter: Self\nRetaliateRange: 3\n"), ("Retaliate", 1, "Retaliate: 1\nFilter: Self\n"));

        var defence = MonsterDefence.Of(Stats(0, 0, 0), card);

        Assert.Equal(3, defence.RetaliateAt(1));
        Assert.Equal(2, defence.RetaliateAt(2));
        Assert.Equal(0, defence.RetaliateAt(4));
    }

    [Fact]
    public void A_card_s_shield_for_others_is_not_the_monster_s_own()
    {
        var card = Drawn(("Shield", 1, "Shield: 1\nFilter: Ally\n"), ("Shield", 2, "Shield: 2\nFilter: [Self, Ally]\n"));

        var defence = MonsterDefence.Of(Stats(0, 0, 0), card);

        Assert.Equal(2, defence.Shield);
    }

    [Fact]
    public void The_hound_elite_at_level_six_retaliates_for_three_next_to_it()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.Monsters.IsEmpty, $"The export in {RealExportFixture.Variable} has no monsters.");
        var defences = MonsterDefences.From(fixture.Database, MonsterDeckTracker.From(fixture.Database, [], 1));

        var elite = defences.Of(Monster(Elite, 1) with { Level = 6 });
        var hound = defences.Of(Monster("HoundID", 1) with { Level = 6 });

        Assert.Equal(3, elite.RetaliateAt(1));
        Assert.Equal(0, elite.RetaliateAt(2));
        Assert.Equal(2, hound.RetaliateAt(1));
    }
}
