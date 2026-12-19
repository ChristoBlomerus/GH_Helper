using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Elements as a choice of the turn (docs/phase-3-completion-plan.md §3o, E3).</summary>
public sealed class ElementPlayTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int health) => BoardSketch.Monster("OozeID", 1) with { Health = health, MaxHealth = 5 };

    private static TurnState State(ElementBoard elements, int oozeHealth = 5)
    {
        var state = BoardSketch.State(Row, Knight, Ooze(oozeHealth));
        return state.WithLive(state.Live with { Elements = elements }, 0);
    }

    private static ElementBoard Strong(params string[] elements) =>
        elements.Aggregate(ElementBoard.None, (board, element) => board.With(element, ElementStrength.Strong));

    private static ElementConsume Stronger(string element, int by, params string[] infuses) =>
        new($"TC{element}", [element], [new AbilityOverride("Buff", "A", Samples.Root($"Strength: {by}"))], [], [.. infuses]);

    private static CardHalf Half(string type, int amount, ElementConsume? consume = null, params string[] infuses) =>
        new CardHalf([new Ability("A", type, amount, YMapping.Empty)], 0, [.. infuses], YMapping.Empty)
        {
            Consumes = consume is null ? [] : [consume],
        };

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, top, bottom);

    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    private static List<(Play Play, PlayValue Value)> Plays(TurnState state, CardHalf half, HalfSlot slot = HalfSlot.Top) =>
        [.. ElementPlays.Of(state, new GreedyTurn.Slot(Card(11, half, half), slot, false), [])];

    private static IEnumerable<string> Used(TurnOption turn) => turn.Halves.SelectMany(half => half.Value.Consumed?.Elements ?? []);

    [Fact]
    public void A_half_is_offered_with_and_without_its_consume_when_the_element_is_there()
    {
        var state = State(ElementBoard.None.With("Air", ElementStrength.Waning));

        var plays = Plays(state, Half("Attack", 2, Stronger("Air", 1)));

        Assert.Contains(plays, play => play.Value.Consumed is null && play.Value.Damage == 2);
        Assert.Contains(plays, play => play.Value.Consumed is { Elements: ["Air"], Changes: ["+1 attack"] } && play.Value.Damage == 3);
    }

    [Fact]
    public void Without_the_element_only_the_half_as_printed_is_offered()
    {
        var plays = Plays(State(ElementBoard.None), Half("Attack", 2, Stronger("Air", 1)));

        Assert.All(plays, play => Assert.Null(play.Value.Consumed));
    }

    [Fact]
    public void An_element_is_used_only_when_the_ability_it_changes_is_done()
    {
        var state = State(Strong("Air"));

        var plays = Plays(state, Half("Attack", 2, Stronger("Air", 1)));

        Assert.All(
            plays.Where(play => play.Value.Consumed is not null),
            play => Assert.NotEmpty(Assert.IsType<TargetStep>(Assert.Single(play.Play.Steps)).Targets));
    }

    [Fact]
    public void What_a_half_infuses_waits_for_the_turn_to_end_and_what_it_uses_is_gone_at_once()
    {
        var state = State(Strong("Air"));
        var half = Half("Attack", 2, Stronger("Air", 1, "Fire"), "Earth");

        var used = Plays(state, half).First(play => play.Value.Consumed is not null);
        var after = HypotheticalBoard.Next(state, used.Value).Live.Elements;

        Assert.False(after.IsAvailable("Air"));
        Assert.False(after.IsAvailable("Earth"));
        Assert.Equal(["Fire", "Earth"], after.EndTurn().Available());
    }

    [Fact]
    public void A_half_that_does_nothing_infuses_nothing()
    {
        var plays = Plays(State(ElementBoard.None), Half("Attack", 2, null, "Earth"));

        Assert.All(plays, play =>
        {
            var aimed = !Assert.IsType<TargetStep>(Assert.Single(play.Play.Steps)).Targets.IsEmpty;
            Assert.Equal(aimed, !play.Value.Infused.IsEmpty);
        });
    }

    [Fact]
    public void The_element_is_used_when_it_gains_something()
    {
        var card = Card(11, Half("Attack", 2, Stronger("Air", 1)), Half("Move", 1));
        var other = Card(12, Half("Attack", 1), Half("Move", 2));

        var greedy = GreedyTurn.Rank(State(Strong("Air"), oozeHealth: 3), card, other, [], ThreeEach)[0];
        var searched = TurnSearch.Rank(State(Strong("Air"), oozeHealth: 3), card, other, [], ThreeEach)[0];

        Assert.Equal((1.0, "Air"), (greedy.Kills, string.Join(',', Used(greedy))));
        Assert.Equal((1.0, "Air"), (searched.Kills, string.Join(',', Used(searched))));
    }

    [Fact]
    public void The_element_is_left_when_using_it_gains_nothing()
    {
        var card = Card(11, Half("Attack", 2, Stronger("Air", 1)), Half("Move", 1));
        var other = Card(12, Half("Attack", 1), Half("Move", 2));

        var greedy = GreedyTurn.Rank(State(Strong("Air"), oozeHealth: 1), card, other, [], ThreeEach)[0];
        var searched = TurnSearch.Rank(State(Strong("Air"), oozeHealth: 1), card, other, [], ThreeEach)[0];

        Assert.Empty(Used(greedy));
        Assert.Empty(Used(searched));
    }

    [Fact]
    public void Two_halves_of_a_turn_cannot_use_one_element()
    {
        var card = Card(11, Half("Attack", 2, Stronger("Air", 1)), Half("Move", 1, Stronger("Air", 2)));
        var other = Card(12, Half("Attack", 1, Stronger("Air", 1)), Half("Move", 2, Stronger("Air", 2)));

        var turns = TurnSearch.Rank(State(Strong("Air")), card, other, [], ThreeEach);

        Assert.All(turns, turn => Assert.InRange(Used(turn).Count(), 0, 1));
    }

    [Fact]
    public void The_second_half_cannot_use_what_the_first_one_infused()
    {
        var card = Card(11, Half("Attack", 2, null, "Earth"), Half("Move", 1, null, "Earth"));
        var other = Card(12, Half("Attack", 1, Stronger("Earth", 2)), Half("Move", 2, Stronger("Earth", 2)));

        var turns = TurnSearch.Rank(State(ElementBoard.None), card, other, [], ThreeEach);

        Assert.All(turns, turn => Assert.Empty(Used(turn)));
    }

    [Fact]
    public void A_play_keeps_the_abilities_as_its_element_leaves_them_for_what_comes_after_it()
    {
        var used = Plays(State(Strong("Earth")), Half("Attack", 2, Stronger("Earth", 1))).First(play => play.Value.Consumed is not null);

        Assert.Equal(3, Assert.Single(used.Value.Consumed!.Effects).Amount);
    }
}
