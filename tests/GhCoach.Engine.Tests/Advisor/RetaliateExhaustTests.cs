using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// A retaliate that would bring a character to 0 costs it a card, which the turn is charged at the price of one lost card
/// (docs/phase-3-plan.md §3i, Step 3, item D1).
/// </summary>
public sealed class RetaliateExhaustTests
{
    private static readonly BoardMap Row = Map("......");

    // One lost card costs 2 rounds at 2.0 each.
    private static readonly StaminaPrice Dear = new(Hand: 1, Discard: 2, TurnValue: 2.0, RoundsNeeded: 5);

    private static readonly MonsterDefences Retaliating = new(_ => new MonsterDefence(0, [new Retaliation(3, 1)]));

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    // Worth 9 − 3 = 6 against a retaliate of 3, which still beats the card at 4.
    private static readonly AbilityCard Strike = Card(1, Half("Attack", 9), Half("Move", 1));

    // Worth 6 − 3 = 3, which does not.
    private static readonly AbilityCard Jab = Card(3, Half("Attack", 6), Half("Move", 1));
    private static readonly AbilityCard Filler = Card(2, Half("Move", 1), Half("Move", 1));

    private static TurnState Duel(int health) =>
        State(Row, Player("KnightID", 0) with { Health = health, MaxHealth = 8 }, Monster("OozeID", 1) with { Health = 20, MaxHealth = 20 })
            .WithDefences(Retaliating);

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    private static TurnOption Attacking(TurnState state) =>
        GreedyTurn.Rank(state, Strike, Filler, [], Nothing).First(turn => turn.Damage > 0 && turn.CardsLost == 0);

    private static AttackHit Retaliates(int amount, double chance) =>
        new(1, 1.0, 0.0) { RetaliateAmount = amount, RetaliateChance = chance };

    [Theory]
    [InlineData(3, 3, 1.0)]
    [InlineData(4, 3, 0.0)]
    [InlineData(0, 3, 0.0)]
    public void A_sure_retaliate_exhausts_a_character_it_takes_all_the_health_of(int health, int amount, double chance)
    {
        Assert.Equal(chance, PlayValues.ExhaustedBy([Retaliates(amount, 1.0)], health), 9);
    }

    [Fact]
    public void A_retaliate_that_may_not_come_exhausts_with_its_chance()
    {
        Assert.Equal(0.4, PlayValues.ExhaustedBy([Retaliates(3, 0.4)], 3), 9);
    }

    [Fact]
    public void Retaliates_that_each_fall_short_add_up_across_the_hits()
    {
        // Both must come to take 4: 0.5 × 0.5.
        Assert.Equal(0.25, PlayValues.ExhaustedBy([Retaliates(2, 0.5), Retaliates(2, 0.5)], 4), 9);
    }

    [Fact]
    public void Retaliates_that_each_exhaust_alone_come_to_the_chance_either_comes()
    {
        Assert.Equal(0.75, PlayValues.ExhaustedBy([Retaliates(5, 0.5), Retaliates(5, 0.5)], 5), 9);
    }

    [Fact]
    public void An_attack_on_a_target_that_retaliates_says_how_much_and_how_likely()
    {
        var state = Duel(health: 3);
        var half = ImmutableArray.Create(Effect("Attack", 2, null, null));

        var play = LegalPlays.Of(state, half).First(candidate => candidate.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty));
        var hit = Assert.Single(PlayValues.Of(state, half, play, []).Hits);

        Assert.Equal((3, 1.0), (hit.RetaliateAmount, hit.RetaliateChance));
    }

    [Fact]
    public void On_3_health_a_retaliate_of_3_from_a_sure_survivor_is_charged_one_card()
    {
        var free = Attacking(Duel(health: 3));
        var priced = Attacking(Duel(health: 3).WithStamina(Dear));

        Assert.Equal(1.0, priced.ExhaustChance, 9);
        Assert.Equal(free.Score - Dear.OfOne, priced.Score, 9);
    }

    [Fact]
    public void On_4_health_the_same_retaliate_is_not_charged()
    {
        var free = Attacking(Duel(health: 4));
        var priced = Attacking(Duel(health: 4).WithStamina(Dear));

        Assert.Equal(0.0, priced.ExhaustChance, 9);
        Assert.Equal(free.Score, priced.Score, 9);
    }

    [Fact]
    public void With_no_price_set_nothing_is_charged_and_no_chance_is_worked_out()
    {
        var turn = Attacking(Duel(health: 3));

        Assert.Equal(0.0, turn.ExhaustChance, 9);
        Assert.Equal(0.0, turn.StaminaCost, 9);
    }

    [Fact]
    public void An_attack_worth_less_than_the_card_it_costs_is_not_made()
    {
        var free = GreedyTurn.Rank(Duel(health: 3), Jab, Filler, [], Nothing);
        var priced = GreedyTurn.Rank(Duel(health: 3).WithStamina(Dear), Jab, Filler, [], Nothing);

        Assert.True(free[0].Damage > 0);
        Assert.Equal(0.0, priced[0].Damage, 9);
    }
}
