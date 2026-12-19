using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A card's Retaliate, its attackers' disadvantage and its prevention, which last the round (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class RoundGuardTests
{
    private const string Actor = "SummonerID";
    private const string Wolf = "ShadowWolfID";

    private static readonly BoardMap Row = Map("..........");
    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    private static BoardFigure Caster() => Player(Actor, 0) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Pet() => Summon(Wolf, 1) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze(int health = 9) => Monster("OozeID", 2) with { Health = health, MaxHealth = 9 };

    private static TurnState Start(int oozeHealth = 9) => State(Row, Caster(), Pet(), Ooze(oozeHealth));

    private static CardEffect Retaliate() =>
        Effect("Retaliate", 2, targets: -1, rawYaml: "Targeting: All\nFilter:\n  ActorType: Summon\n  TargetType: Ally");

    private static CardEffect Disadvantage() =>
        Effect(
            "AttackersGainDisadvantage",
            1,
            targets: -1,
            rawYaml: "Targeting: All\nFilterContainer:\n  Filter1:\n    TargetType: Self\n  Filter2:\n    TargetType: Ally\n    ActorType: Summon");

    private static CardEffect Prevent(string tracker = "  XPTracker: [0]\n") =>
        Effect(
            "PreventDamage",
            1,
            range: 2,
            targets: -1,
            rawYaml: "Filter: [Self]\nActiveBonus:\n  Duration: Round\n" + tracker + "  IsAura: True\n  AuraFilter: [Ally]");

    private static PlayValue Played(TurnState state, CardEffect effect)
    {
        var play = LegalPlays.Of(state, [effect]).First(one => one.Steps.OfType<TargetStep>().Any(step => !step.Targets.IsEmpty));
        return PlayValues.Of(state, [effect], play, []);
    }

    /// <summary>What the Ooze does to each class: the damage, and how many attacks from how far.</summary>
    private static Coming Attacks(TurnState state, params (string Class, double Damage, (int Distance, double Count)[] From)[] hits)
    {
        var key = MonsterReply.KeyOf(state.Live.Figures.Single(figure => figure.Role == FigureRole.Monster));
        var reply = new MonsterReply(hits.ToImmutableDictionary(hit => hit.Class, hit => hit.Damage))
        {
            ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty
                .Add(key, hits.ToImmutableDictionary(hit => hit.Class, hit => hit.Damage)),
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty
                .Add(key, hits.ToImmutableDictionary(hit => hit.Class, hit => hit.From.ToImmutableDictionary(at => at.Distance, at => at.Count))),
        };
        return Coming.Of(reply, state.Live);
    }

    [Fact]
    public void A_cards_retaliate_is_put_on_the_summons_it_names()
    {
        var value = Played(Start(), Retaliate());

        var guard = Assert.Single(value.Guards);
        Assert.Equal([Wolf], guard.Classes);
        Assert.Equal((2, 1), (guard.Retaliate, guard.Range));
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_disadvantage_card_covers_the_one_who_plays_it_and_her_summons()
    {
        var value = Played(Start(), Disadvantage());

        var guard = Assert.Single(value.Guards);
        Assert.True(guard.AttackersDisadvantage);
        Assert.Equal([Wolf, Actor], guard.Classes.Order(StringComparer.Ordinal));
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_prevention_covers_the_allies_and_stops_as_many_attacks_as_its_tracker_has()
    {
        var value = Played(Start(), Prevent());

        var guard = Assert.Single(value.Guards);
        Assert.Equal(1, guard.Prevents);
        Assert.Equal([Wolf], guard.Classes);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void A_prevention_without_a_tracker_is_left_as_not_counted()
    {
        var play = LegalPlays.Of(Start(), [Prevent(tracker: "")]).First();

        Assert.IsType<UnchosenStep>(play.Steps[0]);
    }

    [Fact]
    public void A_retaliate_answers_each_attack_from_within_its_range()
    {
        var state = Start();
        var coming = Attacks(state, (Wolf, 6, [(1, 1.0), (3, 2.0)]));

        var worth = RoundGuards.Worth(coming, state, [new RoundGuard([Wolf], Retaliate: 2)], NoShields);

        Assert.Equal(2.0, worth.Dealt, precision: 9);
        Assert.Equal(0.0, worth.Prevented, precision: 9);
    }

    [Fact]
    public void A_retaliate_takes_no_more_than_the_monster_has()
    {
        var state = Start(oozeHealth: 3);
        var coming = Attacks(state, (Wolf, 6, [(1, 3.0)]));

        var worth = RoundGuards.Worth(coming, state, [new RoundGuard([Wolf], Retaliate: 2)], NoShields);

        Assert.Equal(3.0, worth.Dealt, precision: 9);
    }

    [Fact]
    public void Disadvantage_takes_off_the_share_a_muddled_attack_loses()
    {
        var state = Start().WithSongs(SongBoard.Of([], ratios: () => ImmutableDictionary<string, double>.Empty.Add(Actor, 0.75)));
        var coming = Attacks(state, (Actor, 4, [(1, 2.0)]));

        var worth = RoundGuards.Worth(coming, state, [new RoundGuard([Actor], AttackersDisadvantage: true)], NoShields);

        Assert.Equal(1.0, worth.Prevented, precision: 9);
    }

    [Fact]
    public void One_prevention_takes_one_average_attack_off_the_figures_it_covers()
    {
        var state = Start();
        var coming = Attacks(state, (Actor, 4, [(1, 2.0)]), (Wolf, 2, [(1, 1.0)]));

        var worth = RoundGuards.Worth(coming, state, [new RoundGuard([Actor, Wolf], Prevents: 1)], NoShields);

        Assert.Equal(2.0, worth.Prevented, precision: 9);
    }

    [Fact]
    public void The_guards_a_play_puts_up_stay_on_the_board_it_leaves()
    {
        var state = Start();

        var after = HypotheticalBoard.Next(state, Played(state, Retaliate()));

        Assert.Single(after.Guards);
    }
}
