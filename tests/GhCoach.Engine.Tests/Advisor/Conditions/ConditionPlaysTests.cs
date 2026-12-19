using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.Advisor.Songs;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>Whom a condition can be put on, what a play puts on them, and the board it leaves (docs/phase-3-plan.md §3h, Step 1).</summary>
public sealed class ConditionPlaysTests
{
    private const string Tank = "TankID";
    private const string Archer = "ArcherID";

    private static readonly BoardMap Row = BoardSketch.Map("........");

    private static BoardFigure Medic(int x = 1) => BoardSketch.Player("MedicID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ally(string classId, int x, params string[] conditions) =>
        BoardSketch.Player(classId, x, 0, conditions) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Ooze(int x, int health = 10, params string[] conditions) =>
        BoardSketch.Monster("OozeID", x, 0, "enemy", conditions) with { Health = health, MaxHealth = 10 };

    private static CardEffect From(string type, string yaml, int? amount = null) =>
        CardEffects.From(new Ability("A", type, amount, SongCards.Body(yaml)));

    private static CardEffect Attack(string rider = "", int amount = 2) => From("Attack", $"Attack: {amount}\nRange: 5\n{rider}", amount);

    private static CardEffect PoisonThree => From("Poison", "Poison: True\nRange: 5\nTarget: 2\nFilter: Enemy\n");

    private static CardEffect CurseAll => From("Curse", "Curse: True\nRange: 3\nTarget: -1\nFilter: Enemy\n");

    private const string PoisonBeside =
        "Condition: Poison\nSubAbilities:\n    Sub:\n        Poison: True\n        Range: 1\n        Target: -1\n        Filter: Ally\n        AllTargetsAdjacentToParentTarget: True\n";

    private const string PoisonInArea =
        "AreaEffect: \"0,0,R|2,0,R\"\nSubAbilities:\n    Sub:\n        Poison: True\n        Filter: [Enemy, Ally]\n";

    private static string Figures(IEnumerable<int> figures) => string.Join(",", figures.Order());

    private static List<TargetStep> Offered(TurnState state, CardEffect effect) =>
        [.. LegalPlays.Of(state, [effect]).Select(play => Assert.IsType<TargetStep>(Assert.Single(play.Steps)))];

    /// <summary>The first play that aims every ability at someone, priced with no modifier deck.</summary>
    private static PlayValue Aimed(TurnState state, params CardEffect[] half)
    {
        ImmutableArray<CardEffect> effects = [.. half];
        var play = LegalPlays.Of(state, effects).First(candidate => candidate.Steps.OfType<TargetStep>().All(step => !step.Targets.IsEmpty));
        return PlayValues.Of(state, effects, play, []);
    }

    private static string KeyOf(TurnState state, int figure) => MonsterReply.KeyOf(state.Live.Figures[figure]);

    // ---- who can be picked ----

    [Fact]
    public void A_condition_ability_offers_each_set_of_enemies_in_range_up_to_its_count_and_leaving_it_out_last()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3), Ooze(4), Ooze(7));

        var offered = Offered(state, PoisonThree);

        Assert.Equal(["1", "2", "1,2", ""], offered.Select(step => Figures(step.Targets)));
        Assert.All(offered, step => Assert.Equal(["Poison"], step.Inflicts));
    }

    [Fact]
    public void A_condition_on_all_enemies_with_no_range_reaches_every_enemy()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3), Ooze(7));

        var offered = Offered(state, From("Poison", "Poison: True\nTarget: -1\nTargeting: All\nFilter: Enemy\n"));

        Assert.Equal(["1,2", ""], offered.Select(step => Figures(step.Targets)));
    }

    [Fact]
    public void A_condition_with_an_area_is_placed_like_an_area_attack()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3), Ooze(4));

        var offered = Offered(state, From("Curse", "Curse: True\nRange: 3\nAreaEffect: \"0,0,R|2,0,R\"\nFilter: Enemy\n"));

        Assert.Contains("1,2", offered.Select(step => Figures(step.Targets)));
        Assert.Equal("", Figures(offered[^1].Targets));
    }

    [Fact]
    public void A_condition_the_advisor_does_not_count_is_left_as_printed()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3));

        var play = Assert.Single(LegalPlays.Of(state, [From("Invisible", "Invisible: True\nRange: 3\nFilter: Enemy\n")]));

        Assert.Equal("Invisible", Assert.IsType<UnchosenStep>(Assert.Single(play.Steps)).Type);
    }

    [Fact]
    public void An_attack_says_what_it_puts_on_its_targets()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3));

        var offered = Offered(state, Attack("Condition: [Poison, Curse]\n"));

        Assert.Equal(["Poison", "Curse"], offered.Single(step => !step.Targets.IsEmpty).Inflicts);
    }

    [Fact]
    public void An_attack_that_poisons_beside_its_target_names_the_attackers_allies_there_and_not_the_attacker()
    {
        var state = BoardSketch.State(Row, Medic(2), Ooze(3), Ally(Tank, 4), Ally(Archer, 6));

        var step = Offered(state, Attack(PoisonBeside)).Single(offered => !offered.Targets.IsEmpty);

        Assert.Equal([2], step.PoisonsFriends);
        Assert.Equal(["Poison"], step.Inflicts);
    }

    [Fact]
    public void An_area_that_poisons_offers_the_places_that_spare_allies_beside_those_that_catch_them()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3), Ally(Tank, 4));

        var onTheOoze = Offered(state, Attack(PoisonInArea)).Where(step => step.Targets.Contains(1)).ToList();

        Assert.Equal(["", "2"], onTheOoze.Select(step => Figures(step.PoisonsFriends)).Distinct().Order());
        Assert.All(onTheOoze, step => Assert.Equal(["Poison"], step.Inflicts));
    }

    // ---- what a play puts on them ----

    [Fact]
    public void A_play_curses_each_enemy_it_is_aimed_at()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3), Ooze(4));

        var value = Aimed(state, CurseAll);

        Assert.Equal([new ConditionPut(1, "Curse", false), new ConditionPut(2, "Curse", false)], value.Inflicted);
        Assert.Empty(value.Unpriced);
    }

    [Fact]
    public void No_more_curses_are_counted_than_the_ten_cards_the_game_has()
    {
        var board = BoardSketch.State(Row, Medic()).Live;
        var coming = Coming.WeighedBy(MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("MedicID", 30)), board, null);
        double Kept(double curses) => ConditionPricing.CurseWorth([(ConditionPricing.SharedDeck, curses)], ConditionRules.None, coming, null).ThisRound;

        Assert.Equal(30.0 * 10 / 30, Kept(10), precision: 9); // 10 curses among 30 cards
        Assert.Equal(Kept(10), Kept(14), precision: 9);
    }

    [Fact]
    public void An_immune_monster_gets_nothing()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3))
            .WithConditionRules(ConditionRules.None with { IsImmune = (_, condition) => condition == "Poison" });

        var value = Aimed(state, Attack("Condition: [Poison, Curse]\n"));

        Assert.Equal([new ConditionPut(1, "Curse", false)], value.Inflicted);
    }

    [Fact]
    public void A_poisoned_monster_is_not_poisoned_again_but_can_be_cursed_twice()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3, 10, "Poison"));

        var value = Aimed(state, Attack("Condition: [Poison, Curse]\n"), CurseAll);

        Assert.Equal([new ConditionPut(1, "Curse", false), new ConditionPut(1, "Curse", false)], value.Inflicted);
    }

    [Fact]
    public void Poisoning_your_own_side_is_put_on_them_unless_they_are_poisoned_already()
    {
        var clean = BoardSketch.State(Row, Medic(2), Ooze(3), Ally(Tank, 4));
        var poisoned = BoardSketch.State(Row, Medic(2), Ooze(3), Ally(Tank, 4, "Poison"));

        Assert.Equal([new ConditionPut(1, "Poison", false), new ConditionPut(2, "Poison", true)], Aimed(clean, Attack(PoisonBeside)).Inflicted);
        Assert.Equal([new ConditionPut(1, "Poison", false)], Aimed(poisoned, Attack(PoisonBeside)).Inflicted);
    }

    [Fact]
    public void Within_a_play_an_attack_after_one_that_poisons_its_target_is_one_stronger()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3));

        var value = Aimed(state, Attack("Condition: Poison\n"), Attack());

        Assert.Equal([2.0, 3.0], value.Hits.Select(hit => hit.Damage));
    }

    [Fact]
    public void A_condition_the_advisor_does_not_count_is_listed_as_not_counted()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3));

        Assert.Equal(["Invisible"], Aimed(state, Attack("Condition: Invisible\n")).Unpriced);
        Assert.Equal(["Invisible"], Aimed(state, From("Curse", "Curse: True\nCondition: Invisible\nRange: 3\nFilter: Enemy\n")).Unpriced);
        Assert.Empty(Aimed(state, Attack("Condition: Poison\n")).Unpriced);
    }

    // ---- the board a play leaves ----

    [Fact]
    public void The_board_after_keeps_a_monsters_conditions_apart_and_a_later_attack_still_feels_them()
    {
        var state = BoardSketch.State(Row, Medic(), Ooze(3));

        var next = HypotheticalBoard.Next(state, Aimed(state, PoisonThree));

        Assert.Empty(next.Live.Figures[1].Conditions);
        Assert.True(next.HasApplied(KeyOf(next, 1), "Poison"));
        Assert.False(state.HasApplied(KeyOf(state, 1), "Poison"));
        Assert.Equal(3.0, Aimed(next, Attack()).Damage, precision: 9);
        Assert.Empty(Aimed(next, PoisonThree).Inflicted);
    }

    [Fact]
    public void The_board_after_has_poison_on_your_own_side_and_the_one_before_is_left_alone()
    {
        var state = BoardSketch.State(Row, Medic(2), Ooze(3), Ally(Tank, 4));

        var next = HypotheticalBoard.Next(state, Aimed(state, Attack(PoisonBeside)));

        Assert.Equal(["Poison"], next.Live.Figures[2].Conditions);
        Assert.Empty(state.Live.Figures[2].Conditions);
    }

    [Fact]
    public void A_monster_taken_off_the_board_does_not_shift_who_the_conditions_land_on()
    {
        // The first ooze dies to the attack and leaves the board; the curse is on the second, which moves up a place in the list.
        var state = BoardSketch.State(Row, Medic(), Ooze(2, 1), Ooze(3), Ally(Tank, 5));
        var attacked = new PlayValue([new AttackHit(1, 1.0, 1.0)], [], [], state.ActorHex, [])
        {
            Inflicted = [new ConditionPut(2, "Curse", false), new ConditionPut(3, "Poison", true)],
        };

        var next = HypotheticalBoard.Next(state, attacked);

        Assert.Equal(3, next.Live.Figures.Length);
        Assert.True(next.HasApplied(KeyOf(state, 2), "Curse"));
        Assert.False(next.HasApplied(KeyOf(state, 1), "Curse"));
        Assert.Equal(["Poison"], next.Live.Figures.Single(figure => figure.ClassId == Tank).Conditions);
    }
}

/// <summary>The immunities, bosses and monster deck of the real export. Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class ConditionRulesRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    [Fact]
    public void The_bandit_commander_is_a_boss_immune_to_curse_and_the_monster_deck_has_20_cards()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");

        var rules = ConditionRules.From(fixture.Database!);
        var commander = BoardSketch.Monster("BanditCommanderID", 0);

        Assert.True(rules.IsBoss("BanditCommanderID"));
        Assert.True(rules.IsImmune(commander, "Curse"));
        Assert.False(rules.IsImmune(commander, "Poison"));
        Assert.False(rules.IsBoss("BanditGuardID"));
        Assert.False(rules.IsImmune(BoardSketch.Monster("BanditGuardID", 0), "Curse"));
        Assert.Equal(20, rules.MonsterDeckSize);
    }
}
