using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// The boards a lead's turn is searched from (docs/phase-3-plan.md §3l, L3): a deck that may or may not come first, and whose monsters would
/// stand somewhere else if it did, is checked both ways, at most two of them. The board is one row of hexes, so a tile is its x.
/// </summary>
public sealed class LeadCasesTests
{
    private const int Initiative = 50;

    [Theory]
    [InlineData(0, 2)] // never comes first
    [InlineData(4, 2)] // always comes first
    [InlineData(2, null)] // may come first, but moves no one
    public void A_certain_deck_and_one_that_moves_no_one_are_not_split(int below, int? to)
    {
        var only = Assert.Single(Cases(Kind("OozeID", 0, below, to)));

        Assert.Empty(only.Splits);
        Assert.Equal(1.0, only.Weight);
    }

    [Theory]
    [InlineData(1, 0)] // 1 in 5: stays, as the likelier case has it
    [InlineData(4, 3)] // 4 in 5: moved
    public void A_deck_outside_a_quarter_to_three_quarters_goes_by_the_likelier_case_though_it_would_move(int below, int endsOn)
    {
        var only = Assert.Single(Cases(Kind("OozeID", 0, below, 3, cards: 5)));

        Assert.Empty(only.Splits);
        Assert.Equal(endsOn, only.Opening.Board.Figures[1].X);
    }

    [Theory]
    [InlineData(1)] // 1 in 4: it has not acted
    [InlineData(3)] // 3 in 4: it has acted
    public void With_nothing_split_the_one_case_is_todays_board(int below)
    {
        // Neither kind is split: the Ooze moves no one either way, and the Hound is certain to come first.
        var (board, reply) = Board(Kind("OozeID", 0, below), Kind("HoundID", 8, 4, 2));
        var lead = Lead.At(Initiative, reply);

        var only = Assert.Single(LeadCases.Of(board, reply, lead));

        var today = OpeningBoard.For(board, reply, lead);
        Assert.Equal(today.Board.Figures, only.Opening.Board.Figures);
        Assert.Equal(today.Acted.Order(StringComparer.Ordinal), only.Opening.Acted.Order(StringComparer.Ordinal));
        Assert.Equal(below == 3, only.Opening.Acted.Contains("OozeID@0,0"));
        Assert.Equal(2, only.Opening.Board.Figures[2].X);
        Assert.Equal(1.0, only.Weight);
        Assert.Empty(only.Splits);
    }

    [Fact]
    public void A_deck_that_may_come_first_and_would_move_is_checked_both_ways_likeliest_first()
    {
        var cases = Cases(Kind("OozeID", 0, 1, 3));

        Assert.Equal(["OozeID:later", "OozeID:first"], cases.Select(Sides));
        Assert.Equal([0.75, 0.25], cases.Select(one => one.Weight));
        Assert.Equal([0, 3], cases.Select(one => one.Opening.Board.Figures[1].X));
        Assert.Empty(cases[0].Opening.Acted);
        Assert.Contains("OozeID@0,0", cases[1].Opening.Acted); // the Ooze read on (0,0), now on (3,0), keeps its key
    }

    [Fact]
    public void At_exactly_a_half_the_likeliest_case_has_the_deck_later()
    {
        var cases = Cases(Kind("OozeID", 0, 2, 3));

        Assert.Equal(["OozeID:later", "OozeID:first"], cases.Select(Sides));
        Assert.Equal([0.5, 0.5], cases.Select(one => one.Weight));
    }

    [Fact]
    public void Two_decks_that_would_move_make_four_boards_whose_chances_add_up_to_one()
    {
        var cases = Cases(Kind("OozeID", 0, 1, 3), Kind("HoundID", 8, 3, 6));

        Assert.Equal(4, cases.Length);
        Assert.Equal(1.0, cases.Sum(one => one.Weight), precision: 9);
        Assert.Equal("HoundID:first OozeID:later", Sides(cases[0])); // 3/4 × 3/4
        Assert.Equal(0.5625, cases[0].Weight, precision: 9);
        Assert.Equal("HoundID:later OozeID:first", Sides(cases[3])); // 1/4 × 1/4
        Assert.Equal(cases.Select(one => one.Weight).OrderDescending(), cases.Select(one => one.Weight));
        Assert.Equal(4, cases.Select(Sides).Distinct().Count());
        Assert.Equal((3, 6), (cases[3].Opening.Board.Figures[1].X, cases[0].Opening.Board.Figures[2].X));
    }

    [Fact]
    public void With_three_decks_that_would_move_the_two_closest_to_a_half_are_split()
    {
        // 1/4, 2/4 and 3/4: the half first, then of the other two, equally far, the first by name.
        var cases = Cases(Kind("OozeID", 0, 1, 3), Kind("ImpID", 5, 2, 4), Kind("HoundID", 8, 3, 6));

        Assert.Equal(4, cases.Length);
        Assert.Equal(1.0, cases.Sum(one => one.Weight), precision: 9);
        Assert.All(cases, one => Assert.Equal(["HoundID", "ImpID"], one.Splits.Select(side => side.Deck)));
        // The Ooze goes by the likelier case: it doesn't come first, on every board.
        Assert.All(cases, one => Assert.Equal(0, one.Opening.Board.Figures[1].X));
    }

    [Fact]
    public void Each_monster_is_solved_again_on_every_cases_board()
    {
        var (board, reply) = Board(Kind("OozeID", 0, 1, 3));
        // Solved again, its card below the lead takes it to 5 instead of 3.
        MonsterByCard Solved(LiveBoard standing, int figure) => new(figure, "OozeID", [Part(10, 5)]);

        var cases = LeadCases.Of(board, reply, Lead.At(Initiative, reply), Solved);

        Assert.Equal([0, 5], cases.Select(one => one.Opening.Board.Figures[1].X));
    }

    /// <summary>A monster on <paramref name="x"/> whose deck has <paramref name="below"/> of its cards below the lead, which take it to <paramref name="to"/>.</summary>
    private static (BoardFigure Figure, string Deck, CardPart[] Parts) Kind(string classId, int x, int below, int? to = null, int cards = 4) =>
        (Monster(classId, x), classId, [.. Enumerable.Range(0, cards).Select(card => card < below ? Part(10 + card, to ?? x) : Part(60 + card, x))]);

    private static (LiveBoard Board, MonsterReply Reply) Board(params (BoardFigure Figure, string Deck, CardPart[] Parts)[] kinds) =>
        (new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Hero(20), .. kinds.Select(kind => kind.Figure)]),
            new MonsterReply(ImmutableDictionary<string, double>.Empty)
            {
                Cards = kinds.ToImmutableDictionary(kind => MonsterReply.KeyOf(kind.Figure), kind => new MonsterByCard(0, kind.Deck, [.. kind.Parts])),
            });

    private static ImmutableArray<LeadCase> Cases(params (BoardFigure Figure, string Deck, CardPart[] Parts)[] kinds)
    {
        var (board, reply) = Board(kinds);
        return LeadCases.Of(board, reply, Lead.At(Initiative, reply));
    }

    private static string Sides(LeadCase one) => string.Join(' ', one.Splits.Select(side => $"{side.Deck}:{(side.First ? "first" : "later")}"));

    private static BoardFigure Monster(string classId, int x) => new(FigureRole.Monster, classId, "enemy", x, 0, 1, [], false, [], $"g{classId}{x}", 6);

    private static BoardFigure Hero(int x) => new(FigureRole.Player, "AxeID", "", x, 0, 1, [], false, [], "", 9);

    private static CardPart Part(int initiative, int to) =>
        new(initiative, initiative, ImmutableDictionary<string, double>.Empty) { Ends = [new EndTile(to, 0, 1.0)] };
}
