using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// A card sent to the lost pile is charged what the turns it takes away are worth, unless it does something the advisor cannot price
/// (docs/phase-3-plan.md §3i, Step 3, item 16).
/// </summary>
public sealed class StaminaChargeTests
{
    private static readonly BoardMap Row = Map("..........");

    // 1 card in hand and 2 discarded last 2 rounds; a lost card leaves none. With 5 rounds still needed, that is 2 rounds at 2 each.
    private static readonly StaminaPrice Dear = new(Hand: 1, Discard: 2, TurnValue: 2.0, RoundsNeeded: 5);

    // The same cards, but the scenario needs one round more only: the card costs 1 round at 0.25.
    private static readonly StaminaPrice Cheap = new(Hand: 1, Discard: 2, TurnValue: 0.25, RoundsNeeded: 1);

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom, CardPile topPile = CardPile.Discard) =>
        new(id, "KnightID", "$card$", "1", 10 * id, topPile, CardPile.Discard, top, bottom);

    private static BoardFigure Knight(int x = 0) => Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x = 1) => Monster("OozeID", x) with { Health = 20, MaxHealth = 20 };

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    // An attack of 3 that loses its card, against the default attack of 2.
    private static readonly AbilityCard Strong = Card(1, Half("Attack", 3), Half("Move", 1), CardPile.Lost);
    private static readonly AbilityCard Filler = Card(2, Half("Move", 1), Half("Move", 1));

    [Fact]
    public void With_no_price_the_stronger_attack_that_loses_its_card_is_played()
    {
        var turns = TurnSearch.Rank(State(Row, Knight(), Ooze()), Strong, Filler, [], Nothing);

        Assert.Equal(1, turns[0].CardsLost);
        Assert.Equal(0, turns[0].StaminaCost);
    }

    [Fact]
    public void A_price_above_what_the_stronger_attack_gains_makes_the_default_attack_the_better_play()
    {
        var turns = TurnSearch.Rank(State(Row, Knight(), Ooze()).WithStamina(Dear), Strong, Filler, [], Nothing);

        Assert.Equal(0, turns[0].CardsLost);
        Assert.Equal(2.0, turns[0].Damage, 9);
    }

    [Fact]
    public void A_price_below_what_it_gains_still_loses_the_card_and_is_taken_off_the_score()
    {
        var free = TurnSearch.Rank(State(Row, Knight(), Ooze()), Strong, Filler, [], Nothing)[0];
        var cheap = TurnSearch.Rank(State(Row, Knight(), Ooze()).WithStamina(Cheap), Strong, Filler, [], Nothing)[0];

        Assert.Equal(1, cheap.CardsLost);
        Assert.Equal(Cheap.Of(1), cheap.StaminaCost, 9);
        Assert.Equal(free.Score - Cheap.Of(1), cheap.Score, 9);
    }

    [Fact]
    public void A_turn_that_plays_the_lost_card_is_charged_its_price_in_its_score()
    {
        var state = State(Row, Knight(), Ooze());
        var priced = TurnSearch.Rank(state.WithStamina(Dear), Strong, Filler, [], Nothing).First(turn => turn.CardsLost == 1);
        var free = TurnSearch.Rank(state, Strong, Filler, [], Nothing).First(turn => turn.CardsLost == 1);

        Assert.Equal(Dear.Of(1), priced.StaminaCost, 9);
        Assert.Equal(free.Score - Dear.Of(1), priced.Score, 9);
    }

    [Fact]
    public void The_greedy_baseline_charges_it_too()
    {
        var turns = GreedyTurn.Rank(State(Row, Knight(), Ooze()).WithStamina(Dear), Strong, Filler, [], Nothing);

        Assert.Equal(0, turns[0].CardsLost);
    }

    [Fact]
    public void The_one_half_left_of_a_turn_is_charged_when_it_loses_its_card()
    {
        var state = State(Row, Knight(), Ooze()).WithStamina(Dear);

        var turns = GreedyTurn.RankHalf(state, Strong, HalfSlot.Top, [], Nothing);

        Assert.False(turns[0].Halves[0].Loses);
        Assert.Equal(Dear.Of(1), turns.First(turn => turn.CardsLost == 1).StaminaCost, 9);
    }

    [Fact]
    public void A_lost_half_with_an_effect_that_is_not_priced_is_not_charged()
    {
        // A summon is not priced yet, so charging its card would make every summon lose to doing nothing.
        var summons = Card(3, Half("Summon", 1), Half("Move", 1), CardPile.Lost);

        var turns = TurnSearch.Rank(State(Row, Knight(), Ooze()).WithStamina(Dear), summons, Filler, [], Nothing);

        var summoning = turns.First(turn => turn.CardsLost == 1);
        Assert.Equal(0, summoning.StaminaCost);
    }
}
