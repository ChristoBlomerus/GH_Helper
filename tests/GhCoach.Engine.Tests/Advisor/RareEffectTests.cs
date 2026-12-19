using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Null Targeting, Remove Conditions, Swap and recovering lost cards (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class RareEffectTests
{
    private const string Actor = "SummonerID";
    private const string Wolf = "ShadowWolfID";

    private static readonly BoardMap Row = Map("..........");

    private static BoardFigure Caster() => Player(Actor, 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Pet(int x, params string[] conditions) => Summon(Wolf, x) with { Health = 6, MaxHealth = 6, Conditions = [.. conditions] };

    private static BoardFigure Ooze(int x, params string[] conditions) => Monster("OozeID", x, conditions: conditions) with { Health = 9, MaxHealth = 9 };

    private static CardEffect Null() =>
        Effect(
            "NullTargeting",
            0,
            rawYaml: "Targeting: All\nFilter:\n  ActorType: Summon\n  TargetType: Ally\nSubAbilities:\n  Sub:\n    Curse: True\n    Range: 1\n    Filter: Enemy");

    private static CardEffect Cure() => Effect("RemoveConditions", 0, range: 3, rawYaml: "RemoveConditions: All", filter: ["Ally"]);

    private static CardEffect Swap() =>
        Effect("Swap", 0, rawYaml: "Targeting: All\nSwap:\n  FirstTargetFilter: Self\n  SecondTargetFilter:\n    ActorType: Summon\n    TargetType: Ally");

    private static PlayValue Played(TurnState state, CardEffect effect)
    {
        var play = LegalPlays.Of(state, [effect]).First(one => one.Steps.Any(step => step is SwapStep { First: >= 0 } or TargetStep { Targets.IsEmpty: false }));
        return PlayValues.Of(state, [effect], play, []);
    }

    [Fact]
    public void Null_targeting_curses_every_enemy_beside_one_of_your_summons()
    {
        var state = State(Row, Caster(), Pet(3), Ooze(4), Ooze(8));

        var value = Played(state, Null());

        Assert.Equal([new ConditionPut(2, "Curse", false)], value.Inflicted);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void Remove_conditions_cures_an_ally_who_is_poisoned()
    {
        var state = State(Row, Caster(), Pet(2, "Poison"), Ooze(8));

        var value = Played(state, Cure());

        Assert.Equal([1], value.Cleansed);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_swap_with_a_summon_changes_both_places()
    {
        var state = State(Row, Caster(), Pet(5), Ooze(8));

        var after = HypotheticalBoard.Next(state, Played(state, Swap()));

        Assert.Equal((5, 0), (after.Live.Figures[0].X, after.Live.Figures[1].X));
    }

    [Fact]
    public void Recovering_lost_cards_is_worth_the_rounds_they_add()
    {
        var price = new StaminaPrice(2, 0, 4, 6) { Lost = 4 };

        Assert.True(price.Recovered(4) > 0);
        Assert.Equal(0.0, new StaminaPrice(2, 0, 4, 6).Recovered(4), precision: 9);
    }

    [Fact]
    public void A_recovery_is_priced_on_the_play()
    {
        var state = State(Row, Caster(), Ooze(8)).WithStamina(new StaminaPrice(2, 0, 4, 6) { Lost = 4 });
        var recover = Effect("RecoverLostCards", 4, rawYaml: "RecoverLostCards: 4", filter: ["Self"]);

        var value = Played(state, recover);

        Assert.Equal(4, value.Recovered);
        Assert.Empty(value.Unpriced);
    }
}
