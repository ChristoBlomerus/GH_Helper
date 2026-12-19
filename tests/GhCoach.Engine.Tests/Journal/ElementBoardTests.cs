using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>The elements on the board (docs/phase-3-completion-plan.md §3o, E2).</summary>
public sealed class ElementBoardTests
{
    private static LiveBoard Board(string elements) =>
        LiveBoard.From(JournalReader.Read(
            [$"{{\"v\":1,\"kind\":\"live\",\"phase\":\"ActionSelection\",\"round\":2,\"players\":[],\"monsters\":[]{elements}}}"]).Events.Single());

    private static ElementBoard With(params string[] strong) =>
        strong.Aggregate(ElementBoard.None, (board, element) => board.With(element, ElementStrength.Strong));

    private static string Ways(ElementBoard board, params string[] named) =>
        string.Join(' ', board.WaysToTake([.. named]).Select(way => string.Join('+', way)));

    [Fact]
    public void The_columns_are_read_from_the_live_line()
    {
        var elements = Board(",\"elements\":{\"Fire\":\"Strong\",\"Ice\":\"Waning\",\"Air\":\"Inert\"}").Elements;

        Assert.Equal(ElementStrength.Strong, elements.Of("Fire"));
        Assert.Equal(ElementStrength.Waning, elements.Of("Ice"));
        Assert.Equal(ElementStrength.Inert, elements.Of("Air"));
        Assert.Equal(ElementStrength.Inert, elements.Of("Earth"));
        Assert.Equal(["Fire", "Ice"], elements.Available());
    }

    [Fact]
    public void A_line_without_elements_has_an_inert_board()
    {
        var elements = Board("").Elements;

        Assert.Equal(ElementBoard.None, elements);
        Assert.Equal("", elements.Key());
    }

    [Fact]
    public void At_the_end_of_each_round_an_element_falls_one_column()
    {
        var strong = With("Fire");

        var waning = strong.EndRound();

        Assert.Equal(ElementStrength.Waning, waning.Of("Fire"));
        Assert.True(waning.IsAvailable("Fire"));
        Assert.Equal(ElementBoard.None, waning.EndRound());
    }

    [Fact]
    public void What_a_turn_infuses_is_there_only_once_the_turn_ends()
    {
        var infused = ElementBoard.None.Infuse("Earth");

        Assert.False(infused.IsAvailable("Earth"));
        Assert.Equal(ElementStrength.Strong, infused.EndTurn().Of("Earth"));
        Assert.Equal(ElementStrength.Waning, infused.EndRound().Of("Earth"));
    }

    [Fact]
    public void Using_an_element_leaves_it_inert_and_takes_nothing_off_what_is_still_to_land()
    {
        var used = With("Air", "Dark").Infuse("Air").Consume("Air");

        Assert.False(used.IsAvailable("Air"));
        Assert.True(used.IsAvailable("Dark"));
        Assert.True(used.EndTurn().IsAvailable("Air"));
    }

    [Fact]
    public void Boards_that_differ_have_different_keys()
    {
        ElementBoard[] boards = [ElementBoard.None, With("Fire"), With("Fire").EndRound(), With("Ice"), ElementBoard.None.Infuse("Fire")];

        Assert.Equal(boards.Length, boards.Select(board => board.Key()).Distinct().Count());
    }

    [Fact]
    public void A_named_element_is_taken_when_it_is_there()
    {
        Assert.Equal("Air", Ways(With("Air"), "Air"));
        Assert.Equal("", Ways(With("Fire"), "Air"));
    }

    [Fact]
    public void Any_takes_each_element_there_in_turn_and_never_one_twice()
    {
        var board = With("Fire", "Earth", "Dark");

        Assert.Equal("Fire Earth Dark", Ways(board, "Any"));
        Assert.Equal("Dark+Fire Dark+Earth", Ways(board, "Dark", "Any"));
        Assert.Equal("Fire+Earth Fire+Dark Earth+Dark", Ways(board, "Any", "Any"));
        Assert.Equal("", Ways(With("Fire"), "Any", "Any"));
        Assert.Equal("", Ways(With("Fire"), "Fire", "Any"));
    }

    [Fact]
    public void An_element_that_is_not_one_of_the_six_changes_nothing()
    {
        Assert.Equal(ElementBoard.None, ElementBoard.None.Infuse("Any").Consume("Water").With("Sound", ElementStrength.Strong));
    }
}
