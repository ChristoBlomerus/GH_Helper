using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A card that has an enemy move where you send it (docs/phase-3-completion-plan.md §3q): Unwavering Hand's bottom.</summary>
public sealed class SteeredMoveTests
{
    private const int TrapHurt = 8;

    /// <summary>Bottom: an enemy within 4 moves 1, where you send it.</summary>
    private static readonly AbilityCard Control = AbilityCardParser.Parse(Samples.Root("""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Control$
        Character: SummonerID
        ID: 911
        Level: 1
        Initiative: 30
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    THeal:
                        Heal: 1
                        Filter: Self
            Bottom:
                Abilities:
                    TControl:
                        ControlActor:
                            Abilities:
                                EnemyWillDoThis:
                                    Move: 1
                                    StrengthIsBase: True
                            ControlDurationType: ControlForOneAction
                            ControlActorType: Player
                        Range: 4
                        Target: 1
                        Filter: Enemy
        """));

    private static ImmutableArray<CardEffect> Bottom => CardEffects.Of(Control.Bottom);

    private static BoardFigure Ooze(int x, params string[] conditions) => Monster("OozeID", x, 0, "enemy", conditions) with { Health = 9, MaxHealth = 9 };

    private static TurnState WithTraps(TurnState state) => state.WithGround(new GroundRules(_ => false, TrapHurt, 0));

    /// <summary>The hexes (by column) the plays send the monster at <paramref name="figure"/> to; staying is not listed.</summary>
    private static int[] SentTo(TurnState state, int figure) =>
    [
        .. LegalPlays.Of(state, Bottom)
            .Select(play => Assert.IsType<TargetStep>(Assert.Single(play.Steps)))
            .SelectMany(step => step.Pushes.Where(push => push.Figure == figure))
            .Select(push => state.Board.TileOf(push.To).X)
            .Order(),
    ];

    [Fact]
    public void The_cards_move_is_read_as_the_distance_it_states()
    {
        Assert.Equal(1, Command.FoeMove(Assert.Single(Bottom)));
    }

    [Fact]
    public void An_enemy_can_be_sent_either_way_not_only_away_or_left_where_it_is()
    {
        var state = State(Map("......"), Player("SummonerID", 0), Ooze(3));

        Assert.Equal([2, 4], SentTo(state, 1));
        Assert.Contains(LegalPlays.Of(state, Bottom), play => Assert.IsType<TargetStep>(Assert.Single(play.Steps)).Targets.IsEmpty);
    }

    [Fact]
    public void It_cannot_walk_into_your_own_figures_and_an_immobilized_one_cannot_be_moved()
    {
        var blocked = State(Map("......"), Player("SummonerID", 0), Player("SoothsingerID", 2), Ooze(3));
        var held = State(Map("......"), Player("SummonerID", 0), Ooze(3, "Immobilize"));

        Assert.Equal([4], SentTo(blocked, 2));
        Assert.Empty(SentTo(held, 1));
    }

    /// <summary>A monster probably dead is put back for the forecast where it stood, and another may have been sent there since.</summary>
    [Fact]
    public void A_figure_put_back_on_a_taken_hex_does_not_take_the_acting_monsters_mark()
    {
        var live = new LiveBoard(1, "ActionSelection", [Player("SummonerID", 0), Ooze(3), Ooze(3) with { Guid = "put-back" }]);
        var action = new MonsterAction(1, 0, 1, false, false, false, false, new bool[49]);

        var built = SituationBuilder.Build(Map("......"), live, actor: 1, action, MonsterRules.Frosthaven, _ => 7);

        Assert.Equal('A', built.Situation.Figures[built.HexOf(3, 0)]);
    }

    [Fact]
    public void Sent_onto_a_trap_it_takes_the_traps_damage_and_the_move_is_named()
    {
        var state = WithTraps(State(Map("....T."), Player("SummonerID", 0), Ooze(3)));
        var play = LegalPlays.Of(state, Bottom)
            .Single(one => Assert.IsType<TargetStep>(Assert.Single(one.Steps)).Pushes.Any(push => state.Board.TileOf(push.To).X == 4));

        var value = PlayValues.Of(state, Bottom, play, []);

        Assert.Equal(TrapHurt, value.Damage, precision: 9);
        Assert.Contains(GreedyTurn.Describe(state, play, value), step => step.StartsWith("move ", StringComparison.Ordinal) && step.Contains("(4,0)", StringComparison.Ordinal));
    }
}
