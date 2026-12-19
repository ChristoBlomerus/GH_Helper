using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// The board a lead starts the turn on (docs/phase-3-plan.md §3i, item 11): the kinds more likely than not to act first have moved where
/// their cards below the lead most often take them, and the damage expected before the turn has come off the party's health. The board is
/// one row of hexes, so a tile is its x.
/// </summary>
public sealed class OpeningBoardTests
{
    [Fact]
    public void A_kind_that_comes_first_more_often_than_not_stands_where_its_cards_below_the_lead_most_often_take_it()
    {
        var ooze = Monster("OozeID", 0);
        var reply = Reply((ooze, "OozeID", [Part(10, (2, 1)), Part(20, (2, 1)), Part(30, (3, 1)), Part(80, (5, 1))]));

        var opening = Opened(50, reply, ooze, Hero(7));

        Assert.Equal(2, opening.Board.Figures[0].X); // two of its three cards below 50 end on 2; the 80 does not count
        Assert.Equal("OozeID@0,0", MonsterReply.KeyOf(opening.Board.Figures[0])); // it keeps its key where it moved
        Assert.Contains("OozeID@0,0", opening.Acted);
        Assert.Equal(7, opening.Board.Figures[1].X);
    }

    [Fact]
    public void A_kind_at_even_chance_or_below_stays_and_has_not_acted()
    {
        var ooze = Monster("OozeID", 0);
        var reply = Reply((ooze, "OozeID", [Part(10, (2, 1)), Part(20, (2, 1)), Part(30, (3, 1)), Part(80, (5, 1))]));

        var opening = Opened(25, reply, ooze, Hero(7));

        Assert.Equal(0, opening.Board.Figures[0].X);
        Assert.Empty(opening.Acted);
    }

    [Theory]
    [InlineData(new[] { 4 }, 3)] // the likeliest tile is taken: the next likeliest
    [InlineData(new[] { 4, 3 }, 0)] // both are taken: it stays
    public void A_taken_tile_gives_way_to_the_next_likeliest_and_then_to_staying(int[] heroes, int expected)
    {
        var ooze = Monster("OozeID", 0);
        var reply = Reply((ooze, "OozeID", [Part(10, (4, 0.6), (3, 0.4))]));

        var opening = Opened(50, reply, [ooze, .. heroes.Select(x => Hero(x))]);

        Assert.Equal(expected, opening.Board.Figures[0].X);
    }

    [Fact]
    public void Kinds_move_in_order_of_their_lowest_card_below_the_lead_and_elites_before_normals()
    {
        var normal = Monster("HoundID", 0);
        var elite = Monster("HoundEliteID", 6);
        var ooze = Monster("OozeID", 9);
        var reply = Reply(
            (normal, "HoundID", [Part(20, (3, 0.9), (2, 0.1))]),
            (elite, "HoundID", [Part(20, (3, 0.9), (4, 0.1))]),
            (ooze, "OozeID", [Part(5, (4, 1))]));

        var opening = Opened(50, reply, normal, elite, ooze, Hero(12));

        Assert.Equal(4, opening.Board.Figures[2].X); // the Ooze moves first: its card comes first
        Assert.Equal(3, opening.Board.Figures[1].X); // then the elite, which takes 3 before the normal can
        Assert.Equal(2, opening.Board.Figures[0].X);
    }

    [Fact]
    public void Each_monster_moves_as_the_board_stands_when_its_turn_comes()
    {
        var first = Monster("OozeID", 0);
        var second = Monster("OozeID", 9);
        var reply = Reply((first, "OozeID", [Part(10, (3, 1))]), (second, "OozeID", [Part(10, (3, 1))]));
        // Solved again with an Ooze on 3, the one still to move goes to 4 instead.
        MonsterByCard Solved(LiveBoard board, int figure) =>
            new(figure, "OozeID", [Part(10, (board.Figures.Any(other => other.X == 3) ? 4 : 3, 1))]);

        var opening = OpeningBoard.For(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [first, second, Hero(7)]), reply, Lead.At(50, reply), Solved);

        Assert.Equal([3, 4, 7], opening.Board.Figures.Select(figure => figure.X));
    }

    [Fact]
    public void A_monster_without_ends_stays_but_counts_as_having_acted()
    {
        var ooze = Monster("OozeID", 0);
        var reply = Reply((ooze, "OozeID", [Part(10)]));

        var opening = Opened(50, reply, ooze, Hero(7));

        Assert.Equal(0, opening.Board.Figures[0].X);
        Assert.Contains("OozeID@0,0", opening.Acted);
    }

    [Fact]
    public void A_monster_keeps_its_conditions_when_it_moves()
    {
        var ooze = Monster("OozeID", 0) with { Conditions = ["Muddle"] };
        var reply = Reply((ooze, "OozeID", [Part(10, (2, 1))]));

        var opening = Opened(50, reply, ooze, Hero(7));

        Assert.Equal(["Muddle"], opening.Board.Figures[0].Conditions);
    }

    [Fact]
    public void The_damage_expected_first_comes_off_the_partys_health_rounded_and_never_below_one()
    {
        var opening = Opened(50, Reply(), Hero(1), Summon(2, "SphereID", health: 4), Summon(3, "SphereID", health: 4), Hero(4, "BowID", health: 3), Monster("OozeID", 5));

        var hurt = opening.Hurt(new Dictionary<string, double> { ["AxeID"] = 2.5, ["SphereID"] = 3.0, ["BowID"] = 9 });

        Assert.Equal([6, 2, 2, 1, 6], hurt.Board.Figures.Select(figure => figure.Health)); // 9 − 3 (2.5 rounds up); 3 split in two, 1.5 each
        Assert.Same(opening.Acted, hurt.Acted);
    }

    [Theory]
    [InlineData(25, true, 2, true)] // at even chance it is told to come first, and moves
    [InlineData(50, false, 0, false)] // likelier than not, it is told to come later, and stays
    [InlineData(5, true, 0, false)] // with no card below the lead it cannot come first, whatever it is told
    public void A_kind_can_be_told_to_come_first_or_later(int lead, bool first, int endsOn, bool acted)
    {
        var ooze = Monster("OozeID", 0);
        var reply = Reply((ooze, "OozeID", [Part(10, (2, 1)), Part(20, (2, 1)), Part(30, (3, 1)), Part(80, (5, 1))]));

        var opening = OpeningBoard.For(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [ooze, Hero(7)]), reply, Lead.At(lead, reply), comesFirst: _ => first);

        Assert.Equal(endsOn, opening.Board.Figures[0].X);
        Assert.Equal(acted, !opening.Acted.IsEmpty);
    }

    private static OpeningBoard Opened(int lead, MonsterReply reply, params BoardFigure[] figures) =>
        OpeningBoard.For(new LiveBoard(1, "SelectAbilityCardsOrLongRest", [.. figures]), reply, Lead.At(lead, reply));

    private static BoardFigure Monster(string classId, int x) =>
        new(FigureRole.Monster, classId, "enemy", x, 0, 1, [], false, [], $"g{classId}{x}", 6);

    private static BoardFigure Hero(int x, string classId = "AxeID", int health = 9) =>
        new(FigureRole.Player, classId, "", x, 0, 1, [], false, [], "", health);

    private static BoardFigure Summon(int x, string classId, int health) =>
        new(FigureRole.HeroSummon, classId, "", x, 0, 1, [], false, [], "", health);

    private static CardPart Part(int initiative, params (int X, double Share)[] ends) =>
        new(initiative, initiative, ImmutableDictionary<string, double>.Empty) { Ends = [.. ends.Select(end => new EndTile(end.X, 0, end.Share))] };

    private static MonsterReply Reply(params (BoardFigure Monster, string Deck, CardPart[] Parts)[] monsters) =>
        new(ImmutableDictionary<string, double>.Empty)
        {
            Cards = monsters.ToImmutableDictionary(
                monster => MonsterReply.KeyOf(monster.Monster),
                monster => new MonsterByCard(0, monster.Deck, [.. monster.Parts])),
        };
}
