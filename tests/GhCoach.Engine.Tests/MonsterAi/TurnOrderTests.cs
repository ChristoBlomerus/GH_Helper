using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.Tests.Advisor;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// The order figures act in, as the game sorts them (docs/phase-3-completion-plan.md §3n, "Game facts"; <c>GameState.cs:50-171</c> and
/// <c>1640-1712</c>). Initiatives are given; <see cref="TurnOrder"/> settles the ties.
/// </summary>
public sealed class TurnOrderTests
{
    private const string Tyrant = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";
    private const string Elite = "HoundEliteID";
    private const string Hound = "HoundID";

    private static BoardFigure Monster(string classId, int x, int? standee = null, string faction = "enemy") =>
        BoardSketch.Monster(classId, x, 0, faction) with { Standee = standee };

    private static string[] Order(Func<BoardFigure, int?> initiativeOf, params BoardFigure[] figures) =>
        Order(initiativeOf, _ => 0, figures);

    private static string[] Order(Func<BoardFigure, int?> initiativeOf, Func<BoardFigure, int> secondOf, params BoardFigure[] figures)
    {
        var board = new LiveBoard(1, "StartTurn", [.. figures]);
        return
        [
            .. TurnOrder.Of(board, initiativeOf, secondOf, figure => figure.ClassId == Bear ? Tyrant : null)
                .Select(index => figures[index])
                .Select(figure => figure.Role == FigureRole.Monster ? $"{figure.ClassId}#{figure.Standee ?? figure.X}" : figure.ClassId),
        ];
    }

    [Fact]
    public void The_lower_initiative_acts_first()
    {
        var order = Order(figure => figure.ClassId == Hound ? 26 : 40, BoardSketch.Player(Tyrant, 0), Monster(Hound, 1));

        Assert.Equal([$"{Hound}#1", Tyrant], order);
    }

    [Fact]
    public void A_character_acts_before_a_monster_at_the_same_initiative()
    {
        var order = Order(_ => 30, Monster(Hound, 1), BoardSketch.Player(Tyrant, 0));

        Assert.Equal([Tyrant, $"{Hound}#1"], order);
    }

    [Fact]
    public void Characters_at_the_same_initiative_go_by_their_second_card()
    {
        var order = Order(
            _ => 30,
            figure => figure.ClassId == Tyrant ? 70 : 12,
            BoardSketch.Player(Tyrant, 0),
            BoardSketch.Player("BruteID", 1));

        Assert.Equal(["BruteID", Tyrant], order);
    }

    [Fact]
    public void A_summon_acts_just_before_its_owner_whatever_comes_between()
    {
        var order = Order(
            figure => figure.ClassId == Tyrant ? 40 : 26,
            BoardSketch.Player(Tyrant, 0),
            BoardSketch.Summon(Bear, 1),
            Monster(Hound, 2));

        Assert.Equal([$"{Hound}#2", Bear, Tyrant], order);
    }

    [Fact]
    public void An_elite_acts_before_a_normal_monster_of_its_kind()
    {
        var order = Order(_ => 26, Monster(Hound, 1), Monster(Elite, 2));

        Assert.Equal([$"{Elite}#2", $"{Hound}#1"], order);
    }

    [Fact]
    public void Monsters_of_one_class_go_by_standee_number()
    {
        var order = Order(_ => 26, Monster(Hound, 1, standee: 5), Monster(Hound, 2, standee: 2));

        Assert.Equal([$"{Hound}#2", $"{Hound}#5"], order);
    }

    [Fact]
    public void A_class_with_allies_acts_before_one_with_only_enemies()
    {
        // The class ids alone would put the ape first.
        var order = Order(_ => 26, Monster("ApeID", 1), Monster("ZombieID", 2, faction: "ally"));

        Assert.Equal(["ZombieID#2", "ApeID#1"], order);
    }

    [Fact]
    public void A_monster_whose_class_has_no_card_is_not_in_the_order()
    {
        var order = Order(figure => figure.ClassId == Hound ? null : 30, BoardSketch.Player(Tyrant, 0), Monster(Hound, 1));

        Assert.Equal([Tyrant], order);
    }
}
