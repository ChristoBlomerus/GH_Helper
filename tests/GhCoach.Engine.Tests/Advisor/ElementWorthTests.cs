using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What an element on the board is worth to your other characters (docs/phase-3-completion-plan.md §3o, E5).</summary>
public sealed class ElementWorthTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private const int Mine = 20;

    private static BoardFigure Knight => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Caller => BoardSketch.Player("CallerID", 2) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Tamer => BoardSketch.Player("TamerID", 3) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze => BoardSketch.Monster("OozeID", 1) with { Health = 9, MaxHealth = 9 };

    private static ElementConsume Stronger(string element, string type, int by) =>
        new($"TC{element}", [element], [new AbilityOverride("Buff", "A", Samples.Root($"Strength: {by}"))], [], []);

    private static CardHalf Half(string type, int amount, ElementConsume? consume = null, params string[] infuses) =>
        new CardHalf([new Ability("A", type, amount, YMapping.Empty)], 0, [.. infuses], YMapping.Empty)
        {
            Consumes = consume is null ? [] : [consume],
        };

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf? bottom = null) =>
        new(id, "KnightID", "$card$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom ?? Half("Move", 2));

    /// <summary>A card that takes an element for more of what its top does.</summary>
    private static AbilityCard Taker(int id, int initiative, string element, int by, string type = "Heal") =>
        Card(id, initiative, Half(type, 2, Stronger(element, type, by)));

    /// <summary>A character whose cards are listed: the plugin writes its modifier deck with them.</summary>
    private static LivePlayer Player(BoardFigure figure, int[]? hand = null, int[]? round = null) =>
        new(figure.ClassId, figure.Health, figure.MaxHealth, false, hand?.Length ?? 0, 0, 0, 0, new LiveModifierDeck(ImmutableDictionary<string, int>.Empty, ImmutableDictionary<string, int>.Empty), 0)
        {
            HandCards = [.. hand ?? []],
            RoundCards = [.. round ?? []],
        };

    private static ElementWorth Worth(IEnumerable<AbilityCard> cards, BoardFigure[] figures, int? initiative, params LivePlayer[] players) =>
        ElementWorth.Of(
            cards.ToImmutableDictionary(card => card.Id),
            players,
            BoardSketch.State(Row, figures).Live,
            "KnightID",
            initiative,
            _ => []);

    private static ElementBoard Board(string element, ElementStrength strength) => ElementBoard.None.With(element, strength);

    [Fact]
    public void Infusing_what_an_ally_holds_a_consume_for_counts_half_its_bonus_next_round()
    {
        var worth = Worth([Taker(21, 40, "Earth", 2)], [Knight, Tamer], Mine, Player(Knight), Player(Tamer, hand: [21]));

        var change = worth.Change(ElementBoard.None, ElementBoard.None.Infuse("Earth"));

        Assert.Equal((0.0, 1.0), change);
    }

    [Fact]
    public void An_ally_who_acts_after_you_gets_the_whole_bonus_this_round_and_using_the_element_costs_it()
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, round: [31, 32]));

        Assert.Equal((1.0, 0.0), worth.Change(ElementBoard.None, ElementBoard.None.Infuse("Air")));
        Assert.Equal((-1.0, 0.0), worth.Change(Board("Air", ElementStrength.Strong), ElementBoard.None));
    }

    [Fact]
    public void An_ally_who_acts_before_you_gets_nothing_from_what_you_leave_this_round()
    {
        var cards = new[] { Taker(31, 10, "Air", 1), Card(32, 60, Half("Move", 2)) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, round: [31, 32]));

        Assert.Equal((0.0, 0.0), worth.Change(ElementBoard.None, ElementBoard.None.Infuse("Air")));
    }

    [Fact]
    public void While_the_cards_are_chosen_only_next_round_counts()
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)), Taker(33, 70, "Air", 3) };
        var worth = Worth(cards, [Knight, Caller], null, Player(Knight), Player(Caller, hand: [33], round: [31, 32]));

        Assert.Equal((0.0, 1.5), worth.Change(ElementBoard.None, ElementBoard.None.Infuse("Air")));
    }

    [Fact]
    public void A_waning_element_is_gone_next_round()
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)), Taker(33, 70, "Air", 4) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, hand: [33], round: [31, 32]));

        Assert.Equal((1.0, 0.0), worth.On(Board("Air", ElementStrength.Waning)));
    }

    [Fact]
    public void One_use_takes_the_element_so_the_better_of_this_round_and_next_counts_not_both()
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)), Taker(33, 70, "Air", 4) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, hand: [33], round: [31, 32]));

        Assert.Equal((0.0, 2.0), worth.On(Board("Air", ElementStrength.Strong)));
    }

    [Fact]
    public void Of_two_allies_the_one_who_gets_most_counts()
    {
        var cards = new[] { Taker(21, 40, "Air", 2), Taker(33, 70, "Air", 4) };
        var worth = Worth(cards, [Knight, Caller, Tamer], Mine, Player(Knight), Player(Caller, hand: [33]), Player(Tamer, hand: [21]));

        Assert.Equal(
            new ElementUse("CallerID", 2.0, NextRound: true),
            worth.BestUse("Air", Board("Air", ElementStrength.Strong)));
    }

    [Fact]
    public void A_stunned_ally_takes_nothing_this_round()
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)) };
        var stunned = Caller with { Conditions = ["Stun"] };
        var worth = Worth(cards, [Knight, stunned], Mine, Player(Knight), Player(stunned, round: [31, 32]));

        Assert.Equal((0.0, 0.0), worth.On(Board("Air", ElementStrength.Waning)));
    }

    [Fact]
    public void Your_own_cards_and_those_of_a_character_off_the_board_are_not_counted()
    {
        var worth = Worth([Taker(21, 40, "Earth", 2)], [Knight], Mine, Player(Knight, hand: [21]), Player(Tamer, hand: [21]));

        Assert.Equal((0.0, 0.0), worth.On(Board("Earth", ElementStrength.Strong)));
    }

    private static TurnState State(ElementBoard elements, ElementWorth worth) =>
        TurnState.For(Row, BoardSketch.State(Row, Knight, Ooze).Live with { Elements = elements }, 0).WithElementWorth(worth);

    private static ImmutableDictionary<string, double> Nothing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    [Fact]
    public void A_turn_that_infuses_for_an_ally_is_worth_more_next_round()
    {
        var worth = Worth([Taker(21, 40, "Earth", 2)], [Knight, Tamer], Mine, Player(Knight), Player(Tamer, hand: [21]));
        var first = Card(11, 10, Half("Attack", 2, infuses: "Earth"));
        var second = Card(12, 30, Half("Attack", 2));

        var best = GreedyTurn.Rank(State(ElementBoard.None, worth), first, second, [], Nothing)[0];

        Assert.Equal(1.0, best.NextRound);
        Assert.Contains(best.Halves, half => half.Value.Infused.Contains("Earth"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_consume_that_keeps_a_monster_from_the_element_is_used_though_an_ally_wants_it(bool search)
    {
        var cards = new[] { Taker(31, 50, "Air", 1), Card(32, 60, Half("Move", 2)) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, round: [31, 32]));
        // One more range is nothing to the attack, so all that taking the Air does is keep it from the monsters.
        var reach = new ElementConsume("TCAir", ["Air"], [new AbilityOverride("Buff", "A", Samples.Root("Range: 1"))], [], []);
        var first = Card(11, 10, Half("Attack", 2, reach));
        var second = Card(12, 30, Half("Move", 0));
        var state = State(Board("Air", ElementStrength.Strong), worth);

        var best = search
            ? TurnSearch.Rank(state, first, second, [], FiveWithAir)[0]
            : GreedyTurn.Rank(state, first, second, [], FiveWithAir)[0];

        Assert.Equal(1, best.ElementsUsed);
        Assert.Equal(0.0, best.Exposure);
    }

    /// <summary>A monster takes 5 health off you when it has the Air to take.</summary>
    private static ImmutableDictionary<string, double> FiveWithAir(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", board.Elements.EndTurn().IsAvailable("Air") ? 5.0 : 0.0);

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void An_element_is_kept_for_an_ally_who_gets_more_from_it(int theirs, bool used)
    {
        var cards = new[] { Taker(31, 50, "Air", theirs), Card(32, 60, Half("Move", 2)) };
        var worth = Worth(cards, [Knight, Caller], Mine, Player(Knight), Player(Caller, round: [31, 32]));
        var first = Card(11, 10, Half("Attack", 2, Stronger("Air", "Attack", 2)));
        var second = Card(12, 30, Half("Move", 0));

        var best = GreedyTurn.Rank(State(Board("Air", ElementStrength.Strong), worth), first, second, [], Nothing)[0];

        Assert.Equal(used, best.ElementsUsed > 0);
    }
}
