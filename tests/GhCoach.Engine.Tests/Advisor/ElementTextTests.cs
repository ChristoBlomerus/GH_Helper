using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>What a turn says about the elements it uses and leaves (docs/phase-3-completion-plan.md §3o, E6).</summary>
public sealed class ElementTextTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Caller => BoardSketch.Player("CallerID", 2) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze => BoardSketch.Monster("OozeID", 1) with { Health = 9, MaxHealth = 9 };

    private static ElementConsume Stronger(string element, int by) =>
        new($"TC{element}", [element], [new AbilityOverride("Buff", "A", Samples.Root($"Strength: {by}"))], [], []);

    private static CardHalf Half(string type, int amount, ElementConsume? consume = null, params string[] infuses) =>
        new CardHalf([new Ability("A", type, amount, YMapping.Empty)], 0, [.. infuses], YMapping.Empty)
        {
            Consumes = consume is null ? [] : [consume],
        };

    private static AbilityCard Card(int id, int initiative, CardHalf top) =>
        new(id, "KnightID", "$card$", "1", initiative, CardPile.Discard, CardPile.Discard, top, Half("Move", 0));

    /// <summary>The turn's notes with a Caller, after you at initiative 50, who gets <paramref name="theirs"/> more attack from Air.</summary>
    private static TurnOption Best(ElementBoard elements, CardHalf top, int theirs)
    {
        var allys = new[] { Card(31, 50, Half("Attack", 2, Stronger("Air", theirs))), Card(32, 60, Half("Move", 0)) };
        var ally = new LivePlayer(Caller.ClassId, 6, 6, false, 0, 0, 0, 0, null, 0) { RoundCards = [31, 32] };
        var worth = ElementWorth.Of(
            allys.ToImmutableDictionary(card => card.Id), [ally], BoardSketch.State(Row, Knight, Caller).Live, "KnightID", 20, _ => []);
        var board = BoardSketch.State(Row, Knight, Ooze).Live with { Elements = elements };
        var state = TurnState.For(Row, board, 0).WithElementWorth(worth);

        return GreedyTurn.Rank(state, Card(11, 10, top), Card(12, 30, Half("Move", 0)), [], _ => ImmutableDictionary<string, double>.Empty)[0];
    }

    private static ElementBoard Air => ElementBoard.None.With("Air", ElementStrength.Strong);

    [Fact]
    public void Says_what_an_infusion_is_worth_to_the_ally()
    {
        var best = Best(ElementBoard.None, Half("Attack", 2, infuses: "Air"), theirs: 1);

        Assert.Equal(new ElementNote(ElementNoteKind.Infused, "Air", "CallerID", 1.0, NextRound: false), Assert.Single(best.ElementNotes));
        Assert.Equal(1.0, best.ElementsNow);
    }

    [Fact]
    public void Says_what_a_consume_takes_from_the_ally()
    {
        var best = Best(Air, Half("Attack", 2, Stronger("Air", 3)), theirs: 1);

        Assert.Equal(new ElementNote(ElementNoteKind.Taken, "Air", "CallerID", 1.0, NextRound: false), Assert.Single(best.ElementNotes));
        Assert.Equal(-1.0, best.ElementsNow);
    }

    [Fact]
    public void Says_what_is_left_for_the_ally_when_the_turn_could_have_used_it()
    {
        var best = Best(Air, Half("Attack", 2, Stronger("Air", 1)), theirs: 3);

        Assert.Equal(new ElementNote(ElementNoteKind.Left, "Air", "CallerID", 3.0, NextRound: false), Assert.Single(best.ElementNotes));
        Assert.Equal(0.0, best.ElementsNow);
    }

    [Fact]
    public void Says_nothing_about_an_element_the_turn_has_no_part_in()
    {
        var best = Best(Air, Half("Attack", 2), theirs: 3);

        Assert.Empty(best.ElementNotes);
    }

    [Fact]
    public void Lists_the_elements_on_the_board_and_nothing_for_an_empty_one()
    {
        var board = Air.With("Earth", ElementStrength.Waning);

        Assert.Equal("elements: Air strong, Earth waning", GhCoach.Engine.Advisor.Live.PlayText.ElementsLine(board));
        Assert.Null(GhCoach.Engine.Advisor.Live.PlayText.ElementsLine(ElementBoard.None));
    }
}
