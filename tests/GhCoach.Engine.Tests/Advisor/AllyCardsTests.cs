using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Bless, Curse and Strengthen on your own side, and a condition on everyone alike (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class AllyCardsTests
{
    private const string Singer = "SoothsingerID";

    private static readonly BoardMap Row = Map("..........");

    private static BoardFigure Actor(int x = 0) => Player(Singer, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ally(int x) => Player("BeastTyrantID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x) => Monster("OozeID", x) with { Health = 9, MaxHealth = 9 };

    /// <summary>The ally's usual attack is 3, drawn for 3 on average and 4 with advantage.</summary>
    private static TurnState Start() =>
        State(Row, Actor(), Ally(2), Ooze(3))
            .WithStamina(new StaminaPrice(6, 0, 4.8, 5))
            .WithAttacks(figure => figure.ClassId == "BeastTyrantID" ? new AttackProfile(3, 3, 4) : default);

    private static CardEffect Bless() => Effect("Bless", 0, range: 3, targets: -1, filter: ["Ally"], rawYaml: "Bless: true");

    private static CardEffect Strengthen() => Effect("Strengthen", 0, targets: -1, filter: ["Ally"], rawYaml: "Targeting: All\nStrengthen: true");

    private static CardEffect CurseAndWoundAll() =>
        Effect("Curse", 0, targets: -1, filter: ["Enemy", "Ally"], rawYaml: "Targeting: All\nCurse: true\nCondition: Wound");

    private static PlayValue Played(TurnState state, CardEffect effect)
    {
        var play = LegalPlays.Of(state, [effect]).First(one => one.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty));
        return PlayValues.Of(state, [effect], play, []);
    }

    private static double Worth(CardEffect effect)
    {
        var state = Start();
        return AllyAttacks.Worth(state, Played(state, effect).Inflicted);
    }

    [Fact]
    public void A_bless_on_an_ally_is_worth_a_times_two_on_its_usual_attack()
    {
        Assert.Equal(3.0, Worth(Bless()), precision: 9);
    }

    [Fact]
    public void A_strengthen_on_an_ally_is_worth_advantage_on_its_usual_attack()
    {
        Assert.Equal(1.0, Worth(Strengthen()), precision: 9);
    }

    [Fact]
    public void A_curse_and_wound_on_everyone_land_on_both_sides_and_cost_the_allys_curse()
    {
        var state = Start();

        var value = Played(state, CurseAndWoundAll());

        Assert.Equal(
            [(1, "Curse", true), (1, "Wound", true), (2, "Curse", false), (2, "Wound", false)],
            value.Inflicted.Select(put => (put.Figure, put.Condition, put.OnParty)).Order());
        Assert.Equal(-3.0, AllyAttacks.Worth(state, value.Inflicted), precision: 9);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void Nothing_is_counted_for_an_ally_with_no_attack_left_to_make()
    {
        var state = Start().WithStamina(StaminaPrice.Free).WithAttacks(_ => new AttackProfile(3, 3, 4));
        var finished = state.Live with { Figures = state.Live.Figures.SetItem(1, Ally(2) with { LongResting = true }) };

        var after = state.WithLive(finished, 0);

        Assert.Equal(0.0, AllyAttacks.Worth(after, Played(after, Bless()).Inflicted), precision: 9);
    }
}
