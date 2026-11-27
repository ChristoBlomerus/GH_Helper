using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// Your summons' turns come before yours, and your cards are weighed on the board they leave (docs/phase-3-plan.md §3j, A6): the AI plays each
/// summon that has a turn to come, and what it may kill is there only for the chance it lived.
/// </summary>
public sealed class OpeningSummonsTests
{
    private const string Tyrant = "BeastTyrantID";
    private const string Bear = "BeastTyrantBearID";
    private const string Rat = "RatSwarmID";
    private const string MageSummon = "MageWispID";

    private static readonly BoardMap Row = Map("........");

    /// <summary>13 cards that add nothing and 7 that miss: an attack 2 kills a monster on 2 health 65 times in 100.</summary>
    private static readonly ImmutableArray<DeckGroup> MostlyHits =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 13),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 7),
    ];

    private static HeroSummon Stats(string stats) =>
        CatalogueParser.ParseHeroSummon(Samples.Root($"""
            Parser: HeroSummon
            ID: BeastID
            LocKey: $Beast$
            Model: Beast
            Health: 8
            {stats}
            """));

    private static CommandRules Rules(string bearStats = "Move: 3\nAttack: 2\nRange: 1") =>
        new(
            new Dictionary<string, HeroSummon> { [Bear] = Stats(bearStats), [Rat] = Stats("Move: 2\nAttack: 1\nRange: 1"), [MageSummon] = Stats("Move: 2\nAttack: 1\nRange: 1") },
            new Dictionary<string, string> { [Bear] = Tyrant, [Rat] = Tyrant, [MageSummon] = "MageID" })
        {
            Companions = new Dictionary<string, string> { [Tyrant] = Bear },
        };

    private static BoardFigure Master(int x) => Player(Tyrant, x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Beast(string classId, int x, int health = 8, params string[] conditions) =>
        Summon(classId, x) with { Health = health, MaxHealth = 8, Conditions = [.. conditions] };

    private static BoardFigure Foe(string classId, int x, int health) => Monster(classId, x) with { Health = health, MaxHealth = health };

    private static GreedyTurn.ExposureCache Quiet() => new(_ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

    private static TurnState Opened(TurnState state, CommandRules rules, ImmutableArray<DeckGroup> deck) =>
        OpeningSummons.Play(state, OpeningSummons.BeforeChoice(state, rules), rules, deck, Quiet());

    private static int IndexOf(TurnState state, string classId) => state.Live.Figures.ToList().FindIndex(figure => figure.ClassId == classId);

    /// <summary>The Beast Tyrant on 0 can only reach the figure on 1, which is next to the bear on 2; the figure on 4 is two off the bear.</summary>
    private static TurnState TwoFoes(int weakHealth = 2) =>
        State(Row, Master(0), Beast(Bear, 2), Foe("WeakID", 1, weakHealth), Foe("StrongID", 4, 10));

    // ---- who acts ----

    private static JournalEvent Line(string json) => JournalReader.Read([json]).Events.Single();

    private static JournalEvent AtChoice(int round, params string[] summons)
    {
        var listed = string.Join(',', summons.Select((classId, index) => $"{{\"class\":\"{classId}\",\"tile\":[{index},0]}}"));
        return Line($"{{\"v\":1,\"kind\":\"live\",\"phase\":\"SelectAbilityCardsOrLongRest\",\"round\":{round},\"players\":[],\"monsters\":[],\"heroSummons\":[{listed}],\"elements\":{{}}}}");
    }

    private static JournalEvent Started(string actorType, string classId, int round) =>
        Line($"{{\"v\":1,\"kind\":\"event\",\"data\":{{\"$type\":\"SEventAbilityMove\",\"AbilitySubType\":\"AbilityStart\",\"ActorType\":\"{actorType}\",\"ActorClassID\":\"{classId}\",\"Round\":{round}}}}}");

    [Fact]
    public void At_a_card_choice_each_of_your_summons_has_a_turn_to_come_and_another_characters_do_not_count()
    {
        var state = State(Row, Master(0), Beast(Bear, 2), Beast(MageSummon, 3), Beast(Rat, 4));

        Assert.Equal([1, 3], OpeningSummons.BeforeChoice(state, Rules()));
    }

    [Fact]
    public void In_a_turn_a_summon_made_this_round_does_not_act()
    {
        var state = State(Row, Master(0), Beast(Bear, 2), Beast(Rat, 4));

        var waiting = OpeningSummons.BeforeTurn(state, Rules(), [AtChoice(2, Bear)], 2);

        Assert.Equal([1], waiting);
    }

    [Fact]
    public void In_the_first_round_your_companion_acts_though_the_choice_did_not_show_it()
    {
        var state = State(Row, Master(0), Beast(Bear, 2), Beast(Rat, 4));

        var waiting = OpeningSummons.BeforeTurn(state, Rules(), [AtChoice(1)], 1);

        Assert.Equal([1], waiting);
    }

    [Fact]
    public void Of_two_summons_of_a_class_those_beyond_the_choices_count_were_made_this_round()
    {
        var state = State(Row, Master(0), Beast(Rat, 2), Beast(Rat, 4));

        Assert.Equal([1], OpeningSummons.BeforeTurn(state, Rules(), [AtChoice(3, Rat)], 3));
    }

    [Theory]
    [InlineData("Player", Tyrant, 2, false)] // your own first half has been played
    [InlineData("HeroSummon", Bear, 2, false)] // the bear has had its turn
    [InlineData("Player", Tyrant, 1, true)] // that was last round
    [InlineData("Player", "MageID", 2, true)] // someone else's turn
    public void In_a_turn_a_summon_acts_only_before_it_or_you_have_started_anything_this_round(string actorType, string classId, int round, bool acts)
    {
        var state = State(Row, Master(0), Beast(Bear, 2));

        var waiting = OpeningSummons.BeforeTurn(state, Rules(), [AtChoice(2, Bear), Started(actorType, classId, round)], 2);

        Assert.Equal(acts ? [1] : [], waiting);
    }

    [Fact]
    public void A_round_of_the_same_number_in_an_earlier_scenario_of_the_journal_does_not_count()
    {
        var state = State(Row, Master(0), Beast(Bear, 2));
        IReadOnlyList<JournalEvent> before = [Started("HeroSummon", Bear, 2), Started("Enemy", Rat, 1), AtChoice(2, Bear)];

        Assert.Equal([1], OpeningSummons.BeforeTurn(state, Rules(), before, 2));
    }

    // ---- its turn ----

    [Fact]
    public void A_summons_turn_attacks_with_your_deck_and_leaves_what_it_may_kill_for_your_plays_to_weigh()
    {
        var after = Opened(TwoFoes(), Rules(), MostlyHits);

        var weak = IndexOf(after, "WeakID");
        Assert.Equal(2, after.Live.Figures[weak].Health);
        Assert.Equal(0.65, after.Casualties.Values.Single().TakenBefore, precision: 9);
        Assert.Equal(Tyrant, after.Actor.ClassId);
        var opening = Assert.Single(after.Openings);
        Assert.Equal((Bear, "(2,0)"), (opening.SummonClassId, opening.From));
        Assert.Equal(["attacks the WeakID at (1,0), killing it 65% of the time"], opening.Steps);
    }

    [Fact]
    public void Your_command_counts_a_monster_the_summon_may_have_killed_for_the_chance_it_lived_and_reaches_no_other()
    {
        var rules = Rules();
        var command = AbilityCardParser.Parse(Samples.Root("""
            Parser: AbilityCard
            Name: $ABILITY_CARD_Strike$
            Character: BeastTyrantID
            ID: 908
            Level: 1
            Initiative: 29
            Discard: [Discard,Discard]
            Data:
                Top:
                    Abilities:
                        TAlly:
                            ControlActor:
                                Abilities:
                                    TAllyAttack:
                                        Attack: 4
                                        StrengthIsBase: True
                                        RangeIsBase: True
                                ControlActorType: Player
                            Target: -1
                            Targeting: All
                            Filter: Companion
                Bottom:
                    Abilities:
                        BHeal:
                            Heal: 1
                            Target: -1
                            Targeting: All
                            Filter: Ally
            """));
        var state = Opened(TwoFoes(), rules, MostlyHits);
        var slot = new GreedyTurn.Slot(command, HalfSlot.Top, false);
        var play = LegalPlays.Of(state, slot.Effects).Single();

        var reached = GreedyTurn.Advance(
            state, slot, play, PlayValues.Of(state, slot.Effects, play, []), ImmutableDictionary<string, double>.Empty, [], Quiet(), rules);

        var hit = Assert.Single(Assert.Single(reached.Half.Commanded).Value.Hits);
        Assert.Equal("WeakID", state.Live.Figures[hit.Figure].ClassId);
        Assert.Equal(0.35, hit.KillChance, precision: 9);
    }

    [Fact]
    public void A_melee_attack_on_a_monster_the_summon_will_likely_kill_ranks_below_one_on_another()
    {
        // The bear's attack 3 kills the weak one 65 times in 100. Nobody takes damage, so the heals and the shield are worth nothing.
        var rules = Rules("Move: 3\nAttack: 3\nRange: 1");
        var state = TwoFoes(weakHealth: 3);
        ImmutableArray<AbilityCard> hand =
        [
            Card(1, Top: ("Attack", 4, null), Bottom: ("Heal", 1, null)),
            Card(2, Top: ("Attack", 2, 4), Bottom: ("Heal", 1, null)),
            Card(3, Top: ("Shield", 1, null), Bottom: ("Heal", 4, null)),
        ];
        static MonsterReply NothingComing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

        var without = CardSelection.RankWithin(state, hand, [], NothingComing, TimeSpan.MaxValue, rules);
        var with = CardSelection.RankWithin(Opened(state, rules, MostlyHits), hand, [], NothingComing, TimeSpan.MaxValue, rules);

        Assert.True(ScoreOf(without, 1, 3) > ScoreOf(without, 2, 3));
        Assert.True(ScoreOf(with, 1, 3) < ScoreOf(with, 2, 3));
    }

    private static AbilityCard Card(int id, (string Type, int Amount, int? Range) Top, (string Type, int Amount, int? Range) Bottom)
    {
        static CardHalf Half((string Type, int Amount, int? Range) half) =>
            new([new Ability("A", half.Type, half.Amount, half.Range is { } range ? YamlReader.Parse($"Range: {range}").Root : YMapping.Empty)], 0, [], YMapping.Empty);

        return new(id, Tyrant, "$card$", "1", 10 * id, CardPile.Discard, CardPile.Discard, Half(Top), Half(Bottom));
    }

    private static double ScoreOf(RankedPairs ranked, int first, int second) =>
        ranked.Pairs.Single(pair => pair.First.Id == first && pair.Second.Id == second).Score;

    [Fact]
    public void The_turns_figures_include_what_your_summons_did_before_it()
    {
        var state = Opened(State(Row, Master(0), Beast(Bear, 2), Foe("StrongID", 3, 10)), Rules(), []);
        var wait = Card(1, Top: ("Shield", 1, null), Bottom: ("Move", 1, null));
        var rest = Card(2, Top: ("Shield", 1, null), Bottom: ("Move", 1, null));

        var best = TurnSearch.Rank(state, wait, rest, [], _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty), Rules())[0];

        Assert.Equal(2.0, best.Damage, precision: 9);
        Assert.Equal(Bear, Assert.Single(best.Opening).SummonClassId);
    }

    [Theory]
    [InlineData("Wound", 1, 0.0, 0)] // its wound takes its last health before it acts
    [InlineData("Wound", 3, 2.0, 2)] // it acts with the health the wound leaves
    [InlineData("Stun", 8, 0.0, 8)]
    [InlineData("Sleep", 8, 0.0, 8)]
    public void A_wounded_stunned_or_sleeping_summon_has_its_turn_as_the_game_gives_it(string condition, int health, double damage, int healthAfter)
    {
        var state = State(Row, Master(0), Beast(Bear, 2, health, condition), Foe("StrongID", 3, 10));

        var after = Opened(state, Rules(), []);

        Assert.Equal(damage, after.Openings.Sum(opening => opening.Value.Damage), precision: 9);
        if (healthAfter > 0)
            Assert.Equal(healthAfter, after.Live.Figures[1].Health);
        else
            Assert.Equal(0.0, after.ShareAlive(1), precision: 9);
    }

    [Fact]
    public void An_immobilized_summon_does_not_move_to_its_attack()
    {
        var state = State(Row, Master(0), Beast(Bear, 2, 8, "Immobilize"), Foe("StrongID", 4, 10));

        var after = Opened(state, Rules(), []);

        Assert.Equal(0.0, after.Openings.Sum(opening => opening.Value.Damage), precision: 9);
        Assert.Equal((2, 0), (after.Live.Figures[1].X, after.Live.Figures[1].Y));
    }

    [Fact]
    public void A_disarmed_summon_moves_and_does_not_attack()
    {
        var state = State(Row, Master(0), Beast(Bear, 2, 8, "Disarm"), Foe("StrongID", 5, 10));

        var after = Opened(state, Rules(), []);

        Assert.Equal(0.0, after.Openings.Sum(opening => opening.Value.Damage), precision: 9);
        Assert.Equal((4, 0), (after.Live.Figures[1].X, after.Live.Figures[1].Y));
    }

    [Fact]
    public void Where_the_AIs_plays_tie_each_target_counts_for_its_share_of_them()
    {
        var state = State(Row, Master(6), Beast(Bear, 2), Foe("LeftID", 1, 10), Foe("RightID", 3, 10));

        var opening = Assert.Single(Opened(state, Rules(), []).Openings);

        Assert.Equal([1.0, 1.0], opening.Value.Hits.Select(hit => hit.Damage));
    }

    [Theory]
    [InlineData(new[] { 3 }, new[] { 5, 3 }, new[] { 5 }, 3)] // 3 and 5 twice each: the lower
    [InlineData(new[] { 5 }, new[] { 5, 3 }, new[] { 4 }, 5)] // 5 twice
    public void The_board_takes_the_end_hex_most_of_the_AIs_plays_have(int[] first, int[] second, int[] third, int expected)
    {
        var state = State(Row, Beast(Bear, 2), Master(0));
        int Hex(int x) => state.Board.HexOf(x, 0);
        ImmutableArray<SummonOption> options = [.. new[] { first, second, third }.Select(ends => new SummonOption(-1, [.. ends.Select(Hex)], []))];

        var value = OpeningSummons.Weigh(state, options, attack: null, []);

        Assert.Equal(Hex(expected), value.EndHex);
    }

    [Fact]
    public void A_summons_special_ability_is_played_after_its_attack_and_its_shield_counts_for_the_round()
    {
        var rules = Rules("""
            Move: 3
            Attack: 2
            Range: 1
            SpecialAbilities:
                SShield:
                    Shield: 1
                    Filter: Self
            """);

        var after = Opened(State(Row, Master(0), Beast(Bear, 2), Foe("StrongID", 3, 10)), rules, []);

        Assert.Equal(1.0, after.OpeningShields[Bear], precision: 9);
    }

    [Theory]
    [InlineData(3, 0, 2, "has nothing to attack, so it comes back to you at (2,0) (skip its move to keep it where it is)")]
    [InlineData(1, 0, 0, "stays where it is")] // already next to you
    public void With_nothing_to_attack_and_the_house_rule_the_step_says_it_comes_back(int master, int bear, int endsAt, string step)
    {
        var state = State(MapWithRules("FrosthavenSummonFocus", "....111"), Master(master), Beast(Bear, bear), Foe("StrongID", 5, 10));

        var after = Opened(state, Rules(), []);

        Assert.Equal([step], Assert.Single(after.Openings).Steps);
        Assert.Equal(endsAt, after.Live.Figures[1].X);
    }

    [Fact]
    public void What_a_summons_turn_leaves_out_is_named_as_not_counted()
    {
        var rules = Rules("""
            Move: 3
            Attack: 2
            Range: 1
            AttackOverride:
                Push: 1
            """);

        var after = Opened(State(Row, Master(0), Beast(Bear, 2), Foe("StrongID", 3, 10)), rules, []);

        Assert.Contains(after.Openings.Single().Value.Unpriced, left => left.EndsWith("'s attack", StringComparison.Ordinal));
    }
}
