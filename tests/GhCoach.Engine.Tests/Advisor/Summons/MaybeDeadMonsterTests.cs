using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// A monster a summon's turn before yours may have killed (docs/phase-3-plan.md §3j, A4): it stays on the board, for your plays to be weighed
/// by the chance it is still there.
/// </summary>
public sealed class MaybeDeadMonsterTests
{
    private static readonly BoardMap Row = BoardSketch.Map("......");

    private static BoardFigure Knight() => BoardSketch.Player("KnightID", 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int health) => BoardSketch.Monster("OozeID", 1) with { Health = health, MaxHealth = 5 };

    private static TurnState State(int health = 2) => BoardSketch.State(Row, Knight(), Ooze(health));

    private static PlayValue Hits(params AttackHit[] hits) => new([.. hits], [], [], 0, []);

    /// <summary>After a summon's turn that kills the ooze <paramref name="chance"/> of the time and otherwise does nothing to it.</summary>
    private static TurnState AfterSummon(double chance, int health = 2) =>
        HypotheticalBoard.NextBeforeYours(State(health), Hits(new AttackHit(1, chance * health, chance)));

    private static PlayValue Attack(TurnState state, int amount, params string[] inflicts) =>
        PlayValues.Of(state, [BoardSketch.Effect("Attack", amount)], new Play([new TargetStep("Attack", amount, [1]) { Inflicts = [.. inflicts] }], 0), []);

    [Fact]
    public void A_monster_a_summon_may_have_killed_stays_on_the_board_with_the_health_it_has_if_it_lived()
    {
        var after = AfterSummon(0.65);

        Assert.Equal(2, after.Live.Figures[1].Health);
        var casualty = Assert.Single(after.Casualties).Value;
        Assert.Equal((0.65, false), (casualty.Chance, casualty.OffBoard));
        Assert.Equal(0.65, casualty.TakenBefore, precision: 9);
    }

    [Fact]
    public void The_health_it_has_if_it_lived_is_what_the_summon_is_expected_to_leave_it_then()
    {
        // Dead half the time (all 6), and expected to lose 4 in all: when it lives it loses 2.
        var after = HypotheticalBoard.NextBeforeYours(State(6), Hits(new AttackHit(1, 4.0, 0.5)));

        Assert.Equal(4, after.Live.Figures[1].Health);
    }

    [Fact]
    public void A_later_attack_counts_only_for_the_chance_the_monster_is_still_there()
    {
        var attack = Attack(AfterSummon(0.65), 4);

        Assert.Equal(0.35, attack.Kills, precision: 9);
        Assert.Equal(0.7, attack.Damage, precision: 9);
    }

    [Fact]
    public void The_monsters_reply_counts_it_for_the_chance_it_is_still_there()
    {
        var after = AfterSummon(0.65);
        var reply = new MonsterReply(ImmutableDictionary<string, double>.Empty.Add("KnightID", 10.0))
        {
            ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty
                .Add("OozeID@1,0", ImmutableDictionary<string, double>.Empty.Add("KnightID", 10.0)),
        };

        var coming = Coming.Of(reply, after.LiveWithCasualties(), after.Casualties);

        Assert.Equal(3.5, coming.Damage["KnightID"], precision: 9);
    }

    [Fact]
    public void A_summon_that_surely_kills_takes_the_monster_off_the_board()
    {
        var after = AfterSummon(1.0);

        Assert.DoesNotContain(after.Live.Figures, figure => figure.ClassId == "OozeID");
        Assert.Empty(after.Casualties);
    }

    [Fact]
    public void Two_summons_in_turn_add_to_the_chance_it_is_gone()
    {
        // The second summon hits only if the ooze lived through the first: its hit is already weighed by that.
        var after = AfterSummon(0.5);

        var twice = HypotheticalBoard.NextBeforeYours(after, Hits(new AttackHit(1, 0.25 * 2, 0.25)));

        Assert.Equal(0.75, Assert.Single(twice.Casualties).Value.TakenBefore, precision: 9);
    }

    [Fact]
    public void Your_own_attack_takes_it_off_when_it_is_likelier_than_not_to_finish_a_monster_that_lived()
    {
        // A kill 0.4 of the time overall on a monster there half the time is a kill 0.8 of the time when it is there.
        var next = HypotheticalBoard.Next(AfterSummon(0.5, health: 4), Hits(new AttackHit(1, 1.6, 0.4)));

        var casualty = Assert.Single(next.Casualties).Value;
        Assert.DoesNotContain(next.Live.Figures, figure => figure.ClassId == "OozeID");
        Assert.Equal((0.9, 0.5, true), (Math.Round(casualty.Chance, 9), casualty.TakenBefore, casualty.OffBoard));
    }

    [Fact]
    public void Your_own_attack_that_surely_finishes_a_monster_that_lived_leaves_nothing_in_doubt()
    {
        var after = AfterSummon(0.65);

        var next = HypotheticalBoard.Next(after, Attack(after, 4));

        Assert.Empty(next.Casualties);
        Assert.DoesNotContain(next.Live.Figures, figure => figure.ClassId == "OozeID");
    }

    [Theory]
    [InlineData(0.65, false)]
    [InlineData(0.5, true)]
    public void A_condition_goes_only_on_a_monster_likelier_there_than_not(double chance, bool put) =>
        Assert.Equal(put, Attack(AfterSummon(chance, health: 4), 1, CardConditions.Poison).Inflicted.Any(on => on.Figure == 1));

    [Fact]
    public void What_a_condition_adds_counts_the_summons_kill_together_with_the_plays_own()
    {
        var after = AfterSummon(0.5, health: 4);
        var state = after.WithAhead(new RoundAhead(_ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty), after.Live));
        // The summon killed it half the time and this attack kills it a quarter of the time, so it lives to take Poison's 1 a quarter of the time.
        var value = Hits(new AttackHit(1, 1.0, 0.25)) with { Inflicted = [new ConditionPut(1, CardConditions.Poison, OnParty: false)] };

        Assert.Equal(0.25, ConditionPricing.OfPlay(state, value, coming: null), precision: 9);
    }

    [Fact]
    public void Your_own_plays_keep_their_rule_of_the_likelier_outcome()
    {
        var next = HypotheticalBoard.Next(State(), Hits(new AttackHit(1, 2.0, 0.65)));

        var casualty = Assert.Single(next.Casualties).Value;
        Assert.DoesNotContain(next.Live.Figures, figure => figure.ClassId == "OozeID");
        Assert.Equal((0.65, 0.0, true), (casualty.Chance, casualty.TakenBefore, casualty.OffBoard));
    }
}
