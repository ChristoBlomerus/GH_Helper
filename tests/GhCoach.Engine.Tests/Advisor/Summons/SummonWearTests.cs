using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Tests.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// A summon that retaliate may have killed (docs/phase-3-plan.md §3j, A5): what it does after counts for the chance it is still there, since
/// it can't lose a card instead as a character can.
/// </summary>
public sealed class SummonWearTests
{
    private const string Hound = "HoundEliteID";

    private static readonly BoardMap Row = Map(".......");

    /// <summary>17 cards that add nothing and 3 that double: an attack 2 kills a monster on 4 health 15 times in 100.</summary>
    private static readonly ImmutableArray<DeckGroup> RarelyDouble =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 17),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 2), false), 3),
    ];

    /// <summary>Hounds retaliate 3 on the figures next to them.</summary>
    private static readonly MonsterDefences Retaliating =
        new(figure => figure.ClassId == Hound ? new MonsterDefence(0, [new Retaliation(3, 1)]) : MonsterDefence.None);

    private static BoardFigure Bear(int x, int health, int most = 8) => Summon("BeastTyrantBearID", x) with { Health = health, MaxHealth = most };

    private static BoardFigure Foe(string classId, int x, int health) => Monster(classId, x) with { Health = health, MaxHealth = health };

    /// <summary>The bear on tile 1 with a retaliating hound on tile 0 and another figure on tile 2; the bear is figure 0.</summary>
    private static TurnState BearBetween(int bearHealth, int houndHealth, BoardFigure other) =>
        State(Row, Bear(1, bearHealth), Foe(Hound, 0, houndHealth), other).WithDefences(Retaliating);

    private static TargetStep Strike(int amount, params int[] targets) => new("Attack", amount, [.. targets]);

    private static CardEffect AttackOf(int amount, int? targets = null, bool multiPass = true) =>
        Effect("Attack", amount, targets: targets) with { MultiPass = multiPass };

    private static PlayValue Of(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck, params PlayStep[] steps) =>
        PlayValues.Of(state, half, new Play([.. steps], state.ActorHex), deck);

    /// <summary>The state after the bear on tile 1 has attacked each hound beside it once with the deck: it is there 0.2775 of the time.</summary>
    private static TurnState AfterTwoRetaliates()
    {
        var state = BearBetween(4, 4, Foe(Hound, 2, 4));
        var between = HypotheticalBoard.Next(state, Of(state, [AttackOf(2)], RarelyDouble, Strike(2, 1)));
        return HypotheticalBoard.Next(between, Of(between, [AttackOf(2)], RarelyDouble, Strike(2, 2)));
    }

    // ---- the mark on a card ----

    private static readonly AbilityCard Marked = AbilityCardParser.Parse(Samples.Root("""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Marked$
        Character: KnightID
        ID: 906
        Level: 1
        Initiative: 30
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TPlain:
                        Attack: 2
                    TAtOnce:
                        Attack: 2
                        MultiPassAttack: False
                    TAlly:
                        ControlActor:
                            Abilities:
                                TAllyAttack:
                                    Attack:
                                        Amount: 2
                                    MultiPassAttack: false
                            ControlActorType: Player
            Bottom:
                Abilities:
                    BMerged:
                        MergedMoveAttack:
                            Abilities:
                                BMove:
                                    Move: 4
                                BAttack:
                                    Attack: 2
        """));

    [Fact]
    public void An_attack_is_multi_pass_unless_its_card_says_otherwise_or_it_is_part_of_a_merged_ability()
    {
        var top = CardEffects.Of(Marked.Top);
        var merged = Assert.Single(CardEffects.Of(Marked.Bottom));

        Assert.Equal([true, false], top.Take(2).Select(effect => effect.MultiPass));
        Assert.False(Assert.Single(top[2].Parts).MultiPass);
        Assert.False(merged.Parts.Single(part => part.Type == "Attack").MultiPass);
    }

    // ---- the chance it is still there ----

    [Fact]
    public void Each_retaliate_that_would_take_the_last_of_its_health_takes_it_out_for_the_chance_it_comes()
    {
        var wear = SummonWear.Unhurt.Struck(3, 0.85, 4).After.Struck(3, 0.85, 4).After;

        Assert.Equal(0.2775, wear.Alive, precision: 9);
    }

    [Fact]
    public void What_it_loses_to_a_retaliate_is_never_more_than_it_had_left()
    {
        var (once, first) = SummonWear.Unhurt.Struck(3, 0.85, 4);
        var (_, second) = once.Struck(3, 0.85, 4);

        Assert.Equal((2.55, 1.105), (Math.Round(first, 9), Math.Round(second, 9)));
    }

    [Fact]
    public void A_summon_whose_health_is_not_known_is_never_taken_out_and_pays_the_whole_retaliate()
    {
        var (wear, lost) = SummonWear.Unhurt.Struck(3, 0.5, 0);

        Assert.Equal((1.0, 1.5), (wear.Alive, lost));
    }

    [Fact]
    public void What_a_summon_does_after_two_retaliates_counts_for_the_chance_it_lived_through_them()
    {
        var state = BearBetween(4, 4, Foe(Hound, 2, 4));
        ImmutableArray<CardEffect> half = [AttackOf(2), AttackOf(2), Effect("Shield", 1, filter: ["Self"])];

        var value = Of(state, half, RarelyDouble, Strike(2, 1), Strike(2, 2), new TargetStep("Shield", 1, [0]));

        Assert.Equal(0.2775, Assert.Single(value.Shields).Share, precision: 9);
        Assert.Equal(0.2775, value.Wear!.Alive, precision: 9);
        Assert.Equal(value.Hits[0].Damage, value.Hits[1].Damage, precision: 9); // on 4 it lives through one retaliate for sure
        Assert.Equal(3.655, value.RetaliateTaken, precision: 9);
    }

    [Fact]
    public void A_later_play_of_the_turn_counts_for_the_chance_the_earlier_ones_left_it()
    {
        var after = AfterTwoRetaliates();

        // The first hound is on 2 by now: an attack 1 kills it only when doubled.
        var third = Of(after, [AttackOf(1)], RarelyDouble, Strike(1, 1));

        Assert.Equal(0.2775, after.ShareAlive(0), precision: 9);
        Assert.Equal(0.2775 * 0.15, third.Hits[0].KillChance, precision: 9);
    }

    // ---- the attacks that come while it lives (§3k) ----

    [Theory]
    [InlineData(1, 9.0, 3.0, 1.0 / 3)] // one of the three takes its 1
    [InlineData(4, 6.0, 2.0, 11.0 / 12)] // 4 health over 3 an attack, plus a half, is 1.83 of the 2
    [InlineData(4, 19.91, 5.4, 0.2935)]
    [InlineData(4, 5.0, 2.0, 1.0)] // nothing is passed on below 4 × 2 / 1.5, which is 5.33
    public void An_unhurt_summon_takes_the_attacks_its_health_lasts_for_and_half_of_one_more(int health, double damage, double attacks, double share)
    {
        Assert.Equal(share, SummonWear.Unhurt.LivingShare(damage, attacks, health), tolerance: 0.0005);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.5)]
    public void With_one_attack_or_less_to_come_nothing_is_passed_on(double attacks)
    {
        Assert.Equal(1.0, SummonWear.Unhurt.LivingShare(50.0, attacks, 3), precision: 9);
    }

    [Fact]
    public void A_summon_that_is_gone_or_has_nothing_left_passes_on_every_attack_even_a_single_one()
    {
        Assert.Equal(0.0, SummonWear.Gone.LivingShare(9.0, 3.0, 5), precision: 9);
        Assert.Equal(0.0, SummonWear.Spent(1).LivingShare(9.0, 1.0, 1), precision: 9);
    }

    [Fact]
    public void A_summon_whose_health_is_not_known_lives_through_them_all()
    {
        Assert.Equal(1.0, SummonWear.Unhurt.LivingShare(90.0, 3.0, 0), precision: 9);
    }

    [Fact]
    public void Each_way_retaliate_may_have_left_it_takes_the_share_its_health_then_lasts_for()
    {
        // On 4: unhurt 0.0225 of the time, taking 0.65 of the 2 attacks, and left with 1 0.255 of the time, taking half of them.
        var wear = AfterTwoRetaliates().WearOf(0);

        Assert.Equal(0.0225 * 0.65 + 0.255 * 0.5, wear.LivingShare(10.0, 2.0, 4), precision: 9);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(2.0)]
    [InlineData(3.5)]
    [InlineData(6.0)]
    public void The_share_never_rises_with_the_damage_nor_falls_with_the_health(double attacks)
    {
        var damages = Enumerable.Range(0, 301).Select(step => step * 0.1).ToList();

        foreach (var health in Enumerable.Range(1, 12))
        {
            var shares = damages.Select(damage => SummonWear.Unhurt.LivingShare(damage, attacks, health)).ToList();
            var healthier = damages.Select(damage => SummonWear.Unhurt.LivingShare(damage, attacks, health + 1)).ToList();

            Assert.All(shares.Zip(shares.Skip(1)), pair => Assert.True(pair.Second <= pair.First + 1e-12));
            Assert.All(shares.Zip(healthier), pair => Assert.True(pair.Second >= pair.First - 1e-12));
        }
    }

    [Theory]
    [InlineData(4, 3.0)]
    [InlineData(7, 5.4)]
    public void The_share_has_no_step_where_passing_on_starts(int health, double attacks)
    {
        var start = health * attacks / (attacks - 0.5);

        Assert.Equal(1.0, SummonWear.Unhurt.LivingShare(start - 1e-6, attacks, health), precision: 9);
        Assert.Equal(1.0, SummonWear.Unhurt.LivingShare(start + 1e-6, attacks, health), precision: 5);
    }

    // ---- one attack on several ----

    [Fact]
    public void By_default_each_target_counts_for_the_chance_the_ones_before_it_leave()
    {
        var state = BearBetween(3, 10, Foe(Hound, 2, 10));

        var value = Of(state, [AttackOf(2, targets: 2)], [], Strike(2, 1, 2));

        Assert.Equal([2.0, 0.0], value.Hits.Select(hit => hit.Damage));
        Assert.Equal(3.0, value.RetaliateTaken, precision: 9);
        Assert.Equal(0.0, value.Wear!.Alive, precision: 9);
    }

    [Fact]
    public void An_attack_that_hits_all_at_once_counts_every_target_before_any_retaliate()
    {
        var state = BearBetween(3, 10, Foe(Hound, 2, 10));

        var value = Of(state, [AttackOf(2, targets: 2, multiPass: false)], [], Strike(2, 1, 2));

        Assert.Equal([2.0, 2.0], value.Hits.Select(hit => hit.Damage));
        Assert.Equal(3.0, value.RetaliateTaken, precision: 9);
        Assert.Equal(0.0, value.Wear!.Alive, precision: 9);
    }

    [Fact]
    public void Of_targets_you_pick_the_one_that_cant_retaliate_is_attacked_first()
    {
        var state = BearBetween(3, 10, Foe("OozeID", 2, 10));

        var value = Of(state, [AttackOf(2, targets: 2)], [], Strike(2, 1, 2));

        Assert.Equal([2, 1], value.Hits.Select(hit => hit.Figure));
        Assert.Equal([2.0, 2.0], value.Hits.Select(hit => hit.Damage));
    }

    [Fact]
    public void Of_targets_you_pick_that_can_retaliate_the_likeliest_kill_is_attacked_first()
    {
        // The attack 4 surely kills the hound on 4, which then can't retaliate; the one on 10 retaliates after both have been hit.
        var state = BearBetween(3, 10, Foe(Hound, 2, 4));

        var value = Of(state, [AttackOf(4, targets: 2)], [], Strike(4, 1, 2));

        Assert.Equal([2, 1], value.Hits.Select(hit => hit.Figure));
        Assert.Equal([4.0, 4.0], value.Hits.Select(hit => hit.Damage));
    }

    [Fact]
    public void An_attack_on_all_takes_them_in_the_games_order_lower_initiative_first_when_as_near()
    {
        // The hound is listed second and has the lower initiative, so it comes first though it retaliates.
        var state = State(Row, Bear(1, 3), Foe("OozeID", 0, 10), Foe(Hound, 2, 10))
            .WithDefences(Retaliating)
            .WithInitiatives(figure => figure.ClassId == Hound ? 10 : 50);

        var value = Of(state, [AttackOf(2, targets: -1)], [], Strike(2, 1, 2));

        Assert.Equal([2, 1], value.Hits.Select(hit => hit.Figure));
        Assert.Equal([2.0, 0.0], value.Hits.Select(hit => hit.Damage));
    }

    [Fact]
    public void An_attack_on_all_takes_the_nearer_one_first()
    {
        // From tile 1 the hound is next to the bear and the ooze two tiles off.
        var state = State(Row, Bear(1, 3), Foe("OozeID", 3, 10), Foe(Hound, 2, 10))
            .WithDefences(Retaliating)
            .WithInitiatives(figure => figure.ClassId == Hound ? 90 : 5);

        var value = Of(state, [AttackOf(2, targets: -1) with { Range = 2 }], [], Strike(2, 1, 2));

        Assert.Equal([2, 1], value.Hits.Select(hit => hit.Figure));
        Assert.Equal([2.0, 0.0], value.Hits.Select(hit => hit.Damage));
    }

    // ---- what else it does ----

    [Theory]
    [InlineData(3, false)] // on 3 health the retaliate that comes 85 times in 100 takes it out
    [InlineData(4, true)] // on 4 it is surely still there
    public void It_puts_a_condition_on_only_when_it_is_likelier_there_than_not(int health, bool put)
    {
        var state = BearBetween(health, 4, Foe("OozeID", 2, 10));

        var value = Of(state, [AttackOf(2), AttackOf(1)], RarelyDouble, Strike(2, 1), Strike(1, 2) with { Inflicts = [CardConditions.Poison] });

        Assert.Equal(put, value.Inflicted.Any(on => on.Figure == 2));
    }

    [Fact]
    public void Its_healing_counts_for_the_chance_it_is_there_and_the_board_gets_that_much()
    {
        // The attack 2 doubles to a kill 15 times in 100; otherwise the hound's retaliate takes the bear's last 3.
        var state = State(Row, Bear(1, 3), Foe(Hound, 0, 4), Player("KnightID", 2) with { Health = 2, MaxHealth = 10 }).WithDefences(Retaliating);
        ImmutableArray<CardEffect> half = [AttackOf(2), Effect("Heal", 6, filter: ["Ally"])];

        var value = Of(state, half, RarelyDouble, Strike(2, 1), new TargetStep("Heal", 6, [2]));

        Assert.Equal(6 * 0.15, value.Healing, precision: 9);
        Assert.Equal(3, HypotheticalBoard.Next(state, value).Live.Figures[2].Health); // 2 and 0.9, rounded
    }

    [Fact]
    public void Its_shield_counts_for_the_chance_it_is_there()
    {
        var state = BearBetween(3, 4, Foe("OozeID", 2, 10));
        ImmutableArray<CardEffect> half = [AttackOf(2), Effect("Shield", 2, filter: ["Self"])];
        var value = Of(state, half, RarelyDouble, Strike(2, 1), new TargetStep("Shield", 2, [0]));

        var shields = GreedyTurn.Shielded(ImmutableDictionary<string, double>.Empty, state, value);

        Assert.Equal(2 * 0.15, shields["BeastTyrantBearID"], precision: 9);
    }

    [Fact]
    public void A_characters_plays_are_counted_in_full_after_any_retaliate()
    {
        var state = State(Row, Player("BruteID", 1) with { Health = 3, MaxHealth = 8 }, Foe(Hound, 0, 10), Foe(Hound, 2, 10)).WithDefences(Retaliating);

        var value = Of(state, [AttackOf(2), AttackOf(2)], [], Strike(2, 1), Strike(2, 2));

        Assert.Equal([2.0, 2.0], value.Hits.Select(hit => hit.Damage));
        Assert.Null(value.Wear);
    }

    // ---- who can be commanded, and what the monsters do to it ----

    [Fact]
    public void A_command_does_not_pick_a_summon_that_is_surely_gone()
    {
        var rules = new CommandRules(
            new Dictionary<string, HeroSummon> { ["WolfID"] = RecordedHalvesTests.Wolf },
            new Dictionary<string, string> { ["WolfID"] = "KnightID" });
        var state = State(Row, Player("KnightID", 4), Summon("WolfID", 1) with { Health = 3, MaxHealth = 6 }, Foe(Hound, 0, 10))
            .WithDefences(Retaliating);
        var wolf = state.WithLive(state.Live, 1);

        var after = HypotheticalBoard.Next(wolf, Of(wolf, [AttackOf(2)], [], Strike(2, 2)));

        Assert.Equal(0.0, after.ShareAlive(1), precision: 9);
        Assert.Empty(rules.PickedBy(CommandOfAll(), after.WithLive(after.Live, 0)).Figures);
        Assert.Equal([1], rules.PickedBy(CommandOfAll(), state).Figures);
    }

    // ---- a summon has no more to take than the health it has left ----

    /// <summary>The hound makes two attacks, <paramref name="bear"/> damage in all, on the bear, and does 2 to the knight.</summary>
    private static MonsterReply OnTheBear(double bear) =>
        new(ImmutableDictionary<string, double>.Empty.Add("BeastTyrantBearID", bear).Add("KnightID", 2.0))
        {
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty.Add(
                "HoundEliteID@0,0",
                ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty.Add("BeastTyrantBearID", ImmutableDictionary<int, double>.Empty.Add(1, 2.0))),
        };

    private static double LeftToTake(TurnState state, double onTheBear, ImmutableDictionary<string, double>? shields = null) =>
        GreedyTurn.NetExposure(
            new GreedyTurn.ExposureCache(_ => OnTheBear(onTheBear)).ComingAfter(state),
            state,
            shields ?? ImmutableDictionary<string, double>.Empty);

    /// <summary>The state after the bear on tile 1 attacks the hound beside it, whose retaliate surely takes the last of its health.</summary>
    private static TurnState AfterTheRetaliateThatKills(TurnState state) =>
        HypotheticalBoard.Next(state, Of(state, [AttackOf(2)], [], Strike(2, 1)));

    [Theory]
    [InlineData(8.0, 3.0)] // it has 3 to lose, however much comes at it
    [InlineData(2.0, 2.0)]
    public void What_the_monsters_have_for_a_summon_stops_at_its_health(double onTheBear, double stillOnIt)
    {
        var state = BearBetween(3, 10, Foe("OozeID", 2, 10));

        Assert.Equal(stillOnIt + 2.0, LeftToTake(state, onTheBear), precision: 9);
    }

    [Fact]
    public void A_summon_retaliate_hurt_takes_no_more_than_what_it_has_left()
    {
        // On 4: unhurt 0.0225 of the time, left with 1 0.255 of the time, and gone otherwise.
        Assert.Equal(0.0225 * 4 + 0.255 * 1 + 2.0, LeftToTake(AfterTwoRetaliates(), 10.0), precision: 9);
    }

    [Theory]
    [InlineData(2.0, 3.0)] // 8 less 2 on each of the 2 attacks is 4, and it has 3 to lose
    [InlineData(3.0, 2.0)]
    public void Its_shield_comes_off_what_the_monsters_had_for_it_before_its_health_caps_it(double shield, double stillOnIt)
    {
        var shields = ImmutableDictionary<string, double>.Empty.Add("BeastTyrantBearID", shield);

        Assert.Equal(stillOnIt + 2.0, LeftToTake(BearBetween(3, 10, Foe("OozeID", 2, 10)), 8.0, shields), precision: 9);
    }

    [Fact]
    public void A_summon_whose_health_the_line_does_not_give_is_not_capped()
    {
        Assert.Equal(8.0 + 2.0, LeftToTake(BearBetween(0, 10, Foe("OozeID", 2, 10)), 8.0), precision: 9);
    }

    [Fact]
    public void Two_summons_of_one_class_each_stop_at_their_own_health()
    {
        // The forecast has 10 for the class, 5 each: one has 2 to lose, the other more than its 5.
        var state = State(Row, Bear(1, 2), Bear(5, 8), Foe(Hound, 0, 10));

        Assert.Equal(2.0 + 5.0 + 2.0, LeftToTake(state, 10.0), precision: 9);
    }

    [Theory]
    [InlineData(3, 8.0, 5.0, 5.0)] // retaliate takes the last of it, and the monsters had more for it than it has
    [InlineData(3, 2.0, 4.0, 5.0)] // less than it has
    [InlineData(8, 8.0, 10.0, 10.0)] // it lives, with 5 left
    public void Retaliate_never_leaves_less_to_lose_than_not_attacking(int health, double onTheBear, double waiting, double attacking)
    {
        var state = BearBetween(health, 10, Foe("OozeID", 2, 10));
        var attack = Of(state, [AttackOf(2)], [], Strike(2, 1));

        var struck = attack.RetaliateTaken + LeftToTake(HypotheticalBoard.Next(state, attack), onTheBear);

        Assert.Equal((waiting, attacking), (Math.Round(LeftToTake(state, onTheBear), 9), Math.Round(struck, 9)));
    }

    [Fact]
    public void Health_healed_this_turn_is_charged_when_retaliate_then_takes_it()
    {
        // The bear starts on 1, is healed to 3, and attacks into the retaliate: the 3 it loses are charged, not the 1 it started on.
        var start = State(Row, Bear(1, 1), Foe(Hound, 0, 10), Player("KnightID", 2) with { Health = 8, MaxHealth = 8 }).WithDefences(Retaliating);
        var knight = start.WithLive(start.Live, 2);
        var heal = Of(knight, [Effect("Heal", 2, filter: ["Ally"])], [], new TargetStep("Heal", 2, [0]));
        var healed = HypotheticalBoard.Next(knight, heal);
        var bear = healed.WithLive(healed.Live, 0);
        var attack = Of(bear, [AttackOf(2)], [], Strike(2, 1));

        var turn = GreedyTurn.Finish(
            [Half(heal), Half(attack)],
            HypotheticalBoard.Next(bear, attack),
            ImmutableDictionary<string, double>.Empty,
            new GreedyTurn.ExposureCache(_ => OnTheBear(8)),
            null);

        Assert.Equal(3.0 + 2.0, turn.Exposure, precision: 9); // 3 to the retaliate, none left for the monsters, and the knight's 2
    }

    private static TurnHalf Half(PlayValue value) => new(0, HalfSlot.Top, false, false, [], new Play([], value.EndHex), value, []);

    [Theory]
    [InlineData(8.0, 0.0)] // the monsters have 8 for it: the 3 healed go to them too
    [InlineData(4.0, 1.0)] // 4 are coming at its 2, so 2 of the 3 healed go to them
    [InlineData(1.0, 3.0)]
    public void Healing_a_summon_is_worth_what_the_monsters_do_not_then_take_of_it(double onTheBear, double worth)
    {
        var state = State(Row, Bear(1, 2), Player("KnightID", 2) with { Health = 8, MaxHealth = 8 }, Foe(Hound, 0, 10));
        var knight = state.WithLive(state.Live, 1);
        var heal = Of(knight, [Effect("Heal", 3, filter: ["Ally"])], [], new TargetStep("Heal", 3, [0]));
        var expected = new GreedyTurn.ExposureCache(_ => OnTheBear(onTheBear)).On(knight.Live);

        Assert.Equal(worth, GreedyTurn.Benefit(knight, heal, expected, ImmutableDictionary<string, double>.Empty), precision: 9);
    }

    [Fact]
    public void A_heal_goes_to_a_character_rather_than_a_summon_the_monsters_will_take_it_from()
    {
        // The bear is missing 4 and the singer 2; the monsters have 8 for the bear.
        var state = State(
            Row,
            Bear(1, 2, most: 6),
            Player("KnightID", 2) with { Health = 8, MaxHealth = 8 },
            Player("BruteID", 3) with { Health = 6, MaxHealth = 8 },
            Foe(Hound, 0, 10));
        var knight = state.WithLive(state.Live, 1);

        var (_, value) = GreedyTurn.BestPlay(
            knight, [Effect("Heal", 4, filter: ["Ally"])], [], new GreedyTurn.ExposureCache(_ => OnTheBear(8)), ImmutableDictionary<string, double>.Empty, () => true);

        Assert.Equal(2, Assert.Single(value.Heals).Figure);
    }

    // ---- help for a doomed summon is worth nothing here, but is never skipped ----

    [Theory]
    [InlineData("Heal", false)]
    [InlineData("Heal", true)] // with no time to ask which tile is safest
    [InlineData("Shield", false)]
    [InlineData("Shield", true)]
    public void Help_that_only_ties_for_a_summon_is_taken_rather_than_skipped(string type, bool hurried)
    {
        // The monsters have 8 for the bear on 2, so neither a heal nor a shield of 2 changes what the turn is worth.
        var state = State(Row, Player("KnightID", 2) with { Health = 8, MaxHealth = 8 }, Bear(1, 2), Foe(Hound, 6, 10));

        var (_, value) = GreedyTurn.BestPlay(
            state, [Effect(type, 2, filter: ["Ally"])], [], new GreedyTurn.ExposureCache(_ => OnTheBear(8)), ImmutableDictionary<string, double>.Empty, () => hurried);

        Assert.Equal(1, Assert.Single(type == "Heal" ? value.Heals : value.Shields).Figure);
    }

    [Fact]
    public void A_tie_between_healing_a_character_and_a_summon_is_not_settled_for_the_summon()
    {
        // Each is missing 3, and nothing is coming to the bear, so the two heals are worth the same: the order they are listed in settles it.
        var state = State(
            Row,
            Player("KnightID", 2) with { Health = 8, MaxHealth = 8 },
            Player("BruteID", 1) with { Health = 5, MaxHealth = 8 },
            Bear(3, 5),
            Foe(Hound, 6, 10));

        var (_, value) = GreedyTurn.BestPlay(
            state, [Effect("Heal", 3, filter: ["Ally"])], [], new GreedyTurn.ExposureCache(_ => OnTheBear(0)), ImmutableDictionary<string, double>.Empty, () => false);

        Assert.Equal(1, Assert.Single(value.Heals).Figure);
    }

    [Fact]
    public void A_tie_between_a_cure_and_more_health_is_not_settled_for_the_health()
    {
        // Curing the poisoned brute takes 1 off the one attack on it; the bear would get 1 health back, with nothing coming to it.
        var state = State(
            Row,
            Player("KnightID", 2) with { Health = 8, MaxHealth = 8 },
            Player("BruteID", 1, 0, CardConditions.Poison) with { Health = 5, MaxHealth = 8 },
            Bear(3, 7),
            Foe(Hound, 6, 10));
        var reply = new MonsterReply(ImmutableDictionary<string, double>.Empty.Add("BruteID", 2.0))
        {
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty.Add(
                "HoundEliteID@6,0",
                ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty.Add("BruteID", ImmutableDictionary<int, double>.Empty.Add(1, 1.0))),
        };

        var (_, value) = GreedyTurn.BestPlay(
            state, [Effect("Heal", 3, filter: ["Ally"])], [], new GreedyTurn.ExposureCache(_ => reply), ImmutableDictionary<string, double>.Empty, () => false);

        Assert.Equal([1], value.Cleansed);
    }

    [Fact]
    public void The_turn_search_keeps_a_heal_that_only_ties_for_a_summon()
    {
        var state = State(Row, Player("KnightID", 2) with { Health = 8, MaxHealth = 8 }, Bear(1, 2), Foe(Hound, 6, 10));
        var heals = Card(1, Half("Heal", 4), Half("Move", 1));
        var waits = Card(2, Half("Move", 1), Half("Move", 1));

        var best = TurnSearch.Rank(state, heals, waits, [], _ => OnTheBear(8))[0];

        Assert.Contains(best.Halves, half => half.Value.Heals.Any(heal => heal.Figure == 1));
    }

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, type == "Heal" ? (YMapping)YamlReader.Parse("Filter: [Ally]").Root : YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", "$card$", "1", 50, CardPile.Discard, CardPile.Discard, top, bottom);

    [Theory]
    [InlineData(8.0, 0.0)] // 8 less the song's 1 on each attack is still more than the 3 it has to lose
    [InlineData(4.0, 1.0)]
    public void Next_round_a_song_saves_a_summon_only_what_it_has_to_lose(double onTheBear, double saved)
    {
        var state = State(Row, Bear(1, 3), Player(SongCards.Singer, 5) with { Health = 8, MaxHealth = 8 }, Foe(Hound, 0, 10));
        var singer = state.WithLive(state.Live, 1).WithAhead(new RoundAhead(_ => OnTheBear(onTheBear), state.Live));
        var sung = SongBoard.Of([new BoardSong(SongCards.Singer, SongReader.Of(SongCards.Ditty)!)]);

        Assert.Equal(saved, singer.Ahead.Change(singer, sung, singer.Live, singer.Applied), precision: 9);
    }

    [Fact]
    public void Next_round_caps_a_summon_at_the_health_it_had_when_asked_whatever_the_turn_does()
    {
        var state = BearBetween(2, 10, Foe("OozeID", 2, 10));
        state = state.WithAhead(new RoundAhead(_ => OnTheBear(8), state.Live));
        var healed = state.WithLive(state.Live with { Figures = state.Live.Figures.SetItem(0, state.Live.Figures[0] with { Health = 5 }) }, 0);

        Assert.Equal(0.0, state.Ahead.Worth(healed, []), precision: 9);
        Assert.Equal(0.0, state.Ahead.Worth(AfterTheRetaliateThatKills(state), []), precision: 9);
    }

    [Fact]
    public void A_summon_that_is_gone_for_another_reason_counts_nothing_the_monsters_had_for_it()
    {
        var gone = BearBetween(3, 10, Foe("OozeID", 2, 10)).WithWear(0, SummonWear.Gone);

        Assert.Equal(2.0, LeftToTake(gone, 8.0), precision: 9);
    }

    [Fact]
    public void A_summon_whose_health_is_spent_is_still_there_with_nothing_left_to_take()
    {
        // The damage expected before your turn takes all it has, and the board keeps it on 1.
        var spent = BearBetween(1, 10, Foe("OozeID", 2, 10)).WithWear(0, SummonWear.Spent(1));

        Assert.Equal(1.0, spent.ShareAlive(0), precision: 9);
        Assert.Equal(2.0, LeftToTake(spent, 8.0), precision: 9);
    }

    [Fact]
    public void The_wear_stays_with_the_summon_when_a_monster_listed_before_it_is_taken_off()
    {
        var state = State(Row, Player("KnightID", 6), Foe("OozeID", 4, 2), Bear(1, 3), Foe(Hound, 0, 10)).WithDefences(Retaliating);
        var bear = state.WithLive(state.Live, 2);
        var worn = HypotheticalBoard.Next(bear, Of(bear, [AttackOf(2)], [], Strike(2, 3)));
        var knight = worn.WithLive(worn.Live, 0);

        var after = HypotheticalBoard.Next(knight, new PlayValue([new AttackHit(1, 2.0, 1.0)], [], [], knight.ActorHex, []));

        Assert.Equal("BeastTyrantBearID", after.Live.Figures[1].ClassId);
        Assert.Equal(0.0, after.ShareAlive(1), precision: 9);
        Assert.Equal(1.0, after.ShareAlive(2), precision: 9);
    }

    [Fact]
    public void Two_states_that_differ_only_in_a_summons_wear_are_told_apart()
    {
        var state = BearBetween(4, 4, Foe(Hound, 2, 4));

        var worn = state.WithWear(0, SummonWear.Unhurt.Struck(3, 0.85, 4).After);

        Assert.NotEqual(state.WearKey(), worn.WearKey());
    }

    private static CardEffect CommandOfAll() =>
        Effect(Command.Type, 0, rawYaml: "Filter:\n    ActorType: Summon\n    TargetType: Ally") with { Targets = -1 };
}
