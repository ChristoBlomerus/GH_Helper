using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>How a step that puts conditions on figures reads (docs/phase-3-plan.md §3h, Step 1).</summary>
public sealed class ConditionTextTests
{
    private const string Ally = "TankID";

    private const string PoisonBeside =
        "Condition: Poison\nSubAbilities:\n    Sub:\n        Poison: True\n        Range: 1\n        Target: -1\n        Filter: Ally\n        AllTargetsAdjacentToParentTarget: True\n";

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static BoardFigure Medic(int x = 1) => BoardSketch.Player("MedicID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Tank(int x, params string[] conditions) =>
        BoardSketch.Player(Ally, x) with { Health = 8, MaxHealth = 8, Conditions = [.. conditions] };

    private static BoardFigure Ooze(int x, params string[] conditions) =>
        BoardSketch.Monster("OozeID", x) with { Health = 10, MaxHealth = 10, Conditions = [.. conditions] };

    private static CardHalf Half(string type, int? amount, string yaml) =>
        new([new Ability("A", type, amount, SongCards.Body(yaml))], 0, [], YMapping.Empty);

    private static CardHalf Attack(string extra) => Half("Attack", 2, $"Attack: 2\nRange: 5\n{extra}");

    /// <summary>The first step of the best way to play the half as the top of a card.</summary>
    private static string StepOf(TurnState state, CardHalf half)
    {
        var card = new AbilityCard(41, "MedicID", "$card$", "1", 10, CardPile.Discard, CardPile.Discard, half, Half("Move", 1, "Move: 1\n"));
        var best = GreedyTurn.RankHalf(state, card, HalfSlot.Top, [], _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty))
            .Single(option => !option.Halves[0].IsDefault);
        return best.Halves[0].Steps[0];
    }

    [Fact]
    public void An_attack_says_what_it_does_to_its_target_besides_the_damage()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3)), Attack("Condition: Poison\n"));

        Assert.Equal("attack OozeID at (3,0), poisoning it", step);
    }

    [Fact]
    public void Two_targets_are_them()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3), Ooze(4)), Attack("Target: 2\nCondition: Poison\n"));

        Assert.Equal("attack OozeID at (3,0) and OozeID at (4,0), poisoning them", step);
    }

    [Fact]
    public void Every_condition_the_attack_carries_is_said_counted_or_not()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3)), Attack("Condition: [Poison, Muddle]\n"));

        Assert.Equal("attack OozeID at (3,0), poisoning and muddling it", step);
    }

    [Fact]
    public void A_target_that_is_immune_says_so_and_is_not_said_to_be_poisoned()
    {
        var immune = ConditionRules.None with { IsImmune = (_, condition) => condition == "Poison" };

        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3)).WithConditionRules(immune), Attack("Condition: Poison\n"));

        Assert.Equal("attack OozeID at (3,0) (immune to Poison)", step);
    }

    [Fact]
    public void A_target_poisoned_already_is_not_said_to_be_poisoned_again()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3, "Poison")), Attack("Condition: Poison\n"));

        Assert.Equal("attack OozeID at (3,0)", step);
    }

    [Fact]
    public void A_condition_ability_reads_as_everything_it_does()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(), Ooze(3)), Half("Curse", null, "Curse: True\nCondition: Muddle\nRange: 5\nFilter: Enemy\n"));

        Assert.Equal("curse and muddle OozeID at (3,0)", step);
    }

    [Fact]
    public void An_ally_the_attack_poisons_is_named()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(2), Ooze(3), Tank(4)), Attack(PoisonBeside));

        Assert.Equal("attack OozeID at (3,0), poisoning it (poisons TankID at (4,0))", step);
    }

    [Fact]
    public void An_ally_poisoned_already_is_not_named_again()
    {
        var step = StepOf(BoardSketch.State(Row, Medic(2), Ooze(3), Tank(4, "Poison")), Attack(PoisonBeside));

        Assert.Equal("attack OozeID at (3,0), poisoning it", step);
    }
}
