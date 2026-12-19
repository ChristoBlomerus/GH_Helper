using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Plays that push monsters, what they are worth and the board they leave (docs/phase-3-plan.md §3j, C6).</summary>
public sealed class PushPlaysTests
{
    private const int JawsId = 920;
    private const int LashId = 921;

    /// <summary>Half the cards add nothing, half are ×0: a coin flip between the attack and a miss.</summary>
    private static readonly ImmutableArray<DeckGroup> CoinFlip =
    [
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), false), 1),
        new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 0), false), 1),
    ];

    private static CardEffect AttackPushing(int amount, int distance, int? range = null, int? targets = null) =>
        Effect("Attack", amount, range, targets) with { Forced = new ForcedMove(distance, Pulls: false) };

    private static CardEffect PushAlone(int distance, int? targets = null) =>
        Effect("Push", distance, range: 1, targets: targets) with { Forced = new ForcedMove(distance, Pulls: false) };

    private static BoardFigure Knight(int x = 0, int y = 0) => Player("KnightID", x, y) with { Health = 10, MaxHealth = 10 };

    private static BoardFigure Ooze(int x, int y = 0, int health = 10) => Monster("OozeID", x, y) with { Health = health, MaxHealth = 10 };

    private static TurnState Ground(TurnState state, int trap = 8, int hazard = 4) =>
        state.WithGround(new GroundRules(_ => false, trap, hazard));

    private static IEnumerable<TargetStep> Aimed(Play play) => play.Steps.OfType<TargetStep>();

    /// <summary>Where the play's pushes leave their figures, as "figure>x,y", in push order; "none" when it pushes nothing.</summary>
    private static string Pushes(TurnState state, Play play)
    {
        var pushes = Aimed(play).SelectMany(step => step.Pushes).Select(push =>
        {
            var (x, y) = state.Board.TileOf(push.To);
            return $"{push.Figure}>{x},{y}";
        }).ToList();
        return pushes.Count == 0 ? "none" : string.Join(' ', pushes);
    }

    /// <summary>The play whose one push ends on the tile.</summary>
    private static PlayValue Pushing(TurnState state, ImmutableArray<CardEffect> half, ImmutableArray<DeckGroup> deck, int x, int y = 0)
    {
        var end = state.Board.HexOf(x, y);
        var play = LegalPlays.Of(state, half).First(candidate => Aimed(candidate).SelectMany(step => step.Pushes).Any(push => push.To == end));
        return PlayValues.Of(state, half, play, deck);
    }

    // ---- the plays ----

    [Fact]
    public void An_attack_with_a_push_offers_not_pushing_first_then_every_end_farthest_from_the_party_first()
    {
        var state = State(Map("......"), Knight(), Ooze(1));

        var attacks = LegalPlays.Of(state, [AttackPushing(2, 2)]).Where(play => Aimed(play).Any(step => !step.Targets.IsEmpty));

        Assert.Equal(["none", "1>3,0", "1>2,0"], attacks.Select(play => Pushes(state, play)));
    }

    [Fact]
    public void A_push_on_its_own_moves_each_it_hits_one_at_a_time_and_never_two_onto_one_hex()
    {
        var state = State(Map(".....", ".....", "....."), Knight(1, 1), Ooze(2, 1), Ooze(1, 0));

        var plays = LegalPlays.Of(state, [PushAlone(1, targets: -1)]);

        var both = plays.Where(play => Aimed(play).Sum(step => step.Pushes.Length) == 2).ToList();
        Assert.NotEmpty(both);
        Assert.All(both, play => Assert.Equal(2, Aimed(play).SelectMany(step => step.Pushes).Select(push => push.To).Distinct().Count()));
        Assert.All(plays, play => Assert.All(Aimed(play), step => Assert.Equal(step.Targets, step.Pushes.Select(push => push.Figure))));
        Assert.Contains(plays, play => Pushes(state, play) == "none");
    }

    [Fact]
    public void A_push_on_several_keeps_no_more_ways_than_the_limit()
    {
        var state = State(Map(".......", ".......", ".......", "......."), Knight(2, 1), Ooze(3, 1), Ooze(2, 0), Ooze(2, 2));

        var plays = LegalPlays.Of(state, [PushAlone(2, targets: -1)]);

        Assert.InRange(plays.Length, 2, CommandChoices.Kept + 1);
        Assert.Equal(plays.Length, plays.Select(play => Pushes(state, play)).Distinct().Count());
    }

    [Fact]
    public void The_abilities_after_a_push_see_where_it_left_the_monster()
    {
        var state = State(Map("......"), Knight(), Ooze(1));

        var plays = LegalPlays.Of(state, [PushAlone(2), Effect("Attack", 2)]);

        var pushedAway = plays.Where(play => Pushes(state, play) != "none").ToList();
        Assert.NotEmpty(pushedAway);
        Assert.All(pushedAway, play => Assert.Empty(Aimed(play).Last().Targets));
    }

    // ---- what they are worth ----

    [Fact]
    public void An_attack_then_a_push_through_a_trap_kills_as_the_table_says()
    {
        var state = Ground(State(Map("..T..."), Knight(), Ooze(1, health: 5)), trap: 3);

        var value = Pushing(state, [AttackPushing(2, 1)], CoinFlip, x: 2);

        // The attack does 2 or nothing; the trap's 3 then makes it 5, a kill, or 3.
        Assert.Equal(4.0, value.Damage, precision: 9);
        Assert.Equal(0.5, value.Kills, precision: 9);
    }

    [Theory]
    [InlineData(5, 5.0, 1.0)]
    [InlineData(10, 8.0, 0.0)]
    public void A_push_alone_through_a_trap_does_its_damage_up_to_the_health(int health, double damage, double kills)
    {
        var state = Ground(State(Map("..T..."), Knight(), Ooze(1, health: health)));

        var value = Pushing(state, [PushAlone(1)], [], x: 2);

        Assert.Equal((damage, kills), (value.Damage, value.Kills));
    }

    [Theory]
    [InlineData(1, 3.0)]
    [InlineData(2, 0.0)]
    public void Retaliate_is_checked_from_where_a_push_leaves_the_target(int endX, double taken)
    {
        var defences = new MonsterDefences(_ => new MonsterDefence(0, [new Retaliation(3, 1)]));
        var state = State(Map("......"), Knight(), Ooze(1)).WithDefences(defences);
        var half = ImmutableArray.Create(AttackPushing(2, 1));

        var play = LegalPlays.Of(state, half).First(candidate =>
            Aimed(candidate).Any(step => !step.Targets.IsEmpty)
            && (endX == 1 ? Pushes(state, candidate) == "none" : Pushes(state, candidate) == $"1>{endX},0"));

        Assert.Equal(taken, PlayValues.Of(state, half, play, []).RetaliateTaken);
    }

    [Fact]
    public void A_push_through_hazardous_terrain_adds_its_damage()
    {
        var state = Ground(State(Map("...H.."), Knight(), Ooze(1)));

        var value = Pushing(state, [AttackPushing(4, 3, range: 4)], [], x: 4);

        Assert.Equal(8.0, value.Damage);
        Assert.Empty(Assert.Single(value.Pushed).Sprung); // hazardous terrain stays
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(3, false)]
    public void A_traps_conditions_go_on_a_monster_that_lives_and_its_reach_around_is_named(int health, bool lives)
    {
        var map = Map("..T...") with { Traps = [new BoardTrap(2, 0, 3, ["Immobilize"], 1)] };
        var state = Ground(State(map, Knight(), Ooze(1, health: health)));

        var value = Pushing(state, [PushAlone(1)], [], x: 2);

        Assert.Equal(3.0, value.Damage);
        Assert.Equal(lives, value.Inflicted.Contains(new ConditionPut(1, "Immobilize", false)));
        Assert.Contains("Trap blast", value.Unpriced);
    }

    [Fact]
    public void A_way_stops_at_the_trap_that_kills()
    {
        var state = Ground(State(Map("..TT.."), Knight(), Ooze(1, health: 5)));

        var value = Pushing(state, [PushAlone(2)], [], x: 3);

        Assert.Equal((5.0, 1.0), (value.Damage, value.Kills));
        Assert.Equal([state.Board.HexOf(2, 0)], Assert.Single(value.Pushed).Sprung);
    }

    [Fact]
    public void A_monster_a_push_killed_counts_nothing_more()
    {
        var state = Ground(State(Map("..T..."), Knight(), Ooze(1, health: 5)));
        var half = ImmutableArray.Create(PushAlone(1), Effect("Attack", 2, range: 3));

        var play = LegalPlays.Of(state, half).First(candidate =>
            Pushes(state, candidate) == "1>2,0" && Aimed(candidate).Last().Targets.Contains(1));
        var value = PlayValues.Of(state, half, play, []);

        Assert.Equal((5.0, 1.0), (value.Damage, value.Kills));
    }

    // ---- the board they leave ----

    [Fact]
    public void A_pushed_monster_stands_where_it_ends_and_the_trap_it_set_off_is_gone()
    {
        var state = Ground(State(Map("..T..."), Knight(), Ooze(1)));

        var next = HypotheticalBoard.Next(state, Pushing(state, [PushAlone(1)], [], x: 2));

        var ooze = next.Live.Figures[1];
        Assert.Equal((2, 0, 2), (ooze.X, ooze.Y, ooze.Health));
        Assert.Equal("OozeID@1,0", MonsterReply.KeyOf(ooze));
        Assert.Equal([(2, 0)], next.Live.SprungTraps);
        Assert.Null(next.GroundAt(1, next.Board.HexOf(2, 0)));
    }

    [Fact]
    public void A_used_trap_is_floor_to_the_monsters_and_tells_boards_apart()
    {
        var map = Map("..T...");
        var live = new LiveBoard(1, "ActionSelection", [Knight(), Ooze(5)]);
        var used = live.WithSprung([(2, 0)]);
        var action = new MonsterAction(2, 1, 1, false, false, false, false, new bool[MonsterAction.AoeSize]);

        var built = SituationBuilder.Build(map, used, 1, action, MonsterRules.Observed, _ => 99);

        Assert.Equal(BoardGrid.Floor, built.Situation.Contents[built.HexOf(2, 0)]);
        Assert.NotEqual(GreedyTurn.ExposureCache.KeyOf(live), GreedyTurn.ExposureCache.KeyOf(used));
        Assert.NotEqual(TurnAdvisor.ForecastKey(live), TurnAdvisor.ForecastKey(used));
    }

    // ---- the words ----

    private static string Said(TurnState state, ImmutableArray<CardEffect> half, Func<Play, bool> pick)
    {
        var play = LegalPlays.Of(state, half).First(pick);
        return string.Join(" / ", GreedyTurn.Describe(state, play, PlayValues.Of(state, half, play, [])));
    }

    [Theory]
    [InlineData("..T...", 2, "attack OozeID at (1,0) and push it to (2,0) through a trap (8)")]
    [InlineData("...H..", 4, "attack OozeID at (1,0) and push it to (4,0) through hazardous terrain (4)")]
    [InlineData("..TH..", 4, "attack OozeID at (1,0) and push it to (4,0) through a trap and hazardous terrain (12)")]
    [InlineData("..TT..", 4, "attack OozeID at (1,0) and push it to (4,0) through 2 traps (16)")]
    [InlineData("......", 3, "attack OozeID at (1,0) and push it to (3,0)")]
    public void A_pushing_attacks_step_says_where_it_pushes_and_what_is_on_the_way(string row, int to, string said)
    {
        var state = Ground(State(Map(row), Knight(), Ooze(1, health: 30)));

        var steps = Said(state, [AttackPushing(2, 3, range: 3)], play => Pushes(state, play) == $"1>{to},0");

        Assert.Equal(said, steps);
    }

    [Fact]
    public void Pushes_on_their_own_are_said_in_the_order_they_are_made()
    {
        var state = State(Map("....."), Knight(2), Ooze(1), Ooze(3));

        var steps = Said(state, [PushAlone(1, targets: -1)], play => Aimed(play).Sum(step => step.Pushes.Length) == 2);

        Assert.Equal("push OozeID at (1,0) to (0,0), then OozeID at (3,0) to (4,0)", steps);
    }

    [Fact]
    public void A_step_after_a_push_names_the_monster_where_the_push_left_it()
    {
        var state = State(Map("......"), Knight(), Ooze(1));

        var steps = Said(state, [PushAlone(1), Effect("Attack", 2, range: 3)], play => Pushes(state, play) == "1>2,0" && !Aimed(play).Last().Targets.IsEmpty);

        Assert.Equal("push OozeID at (1,0) to (2,0) / attack OozeID at (2,0)", steps);
    }

    // ---- the search ----

    /// <summary>
    /// The two oozes are three apart, so no hex is next to both. The wolf's first attack can push one next to the other, and its move then
    /// takes it beside both, for the other card's attack on every adjacent enemy.
    /// </summary>
    private static TurnState OozesApart(params BoardFigure[] more) =>
        State(
            Map("........", "........", "........"),
            [Knight(0, 2), Summon("WolfID", 1, 0) with { Health = 6, MaxHealth = 6 }, Ooze(2, 0), Ooze(5, 0), .. more]);

    [Fact]
    public void A_command_keeps_the_way_that_pushes_a_foe_next_to_another_for_the_summon_to_stand_between()
    {
        // A third ooze beside the wolf gives it many plays that do as much without a push: the one that sets up both must still be kept.
        var state = OozesApart(Ooze(0, 1));
        var half = new GreedyTurn.Slot(Jaws, HalfSlot.Bottom, false);
        var exposure = new GreedyTurn.ExposureCache(MonsterReply.Totals(_ => ImmutableDictionary<string, double>.Empty));
        var nothing = PlayValues.Of(state, half.Effects, LegalPlays.Of(state, half.Effects)[0], []);
        var greedy = GreedyTurn.CommandedAfter(state, half, nothing, state.OpeningShields, [], exposure, WithWolf);

        var ways = CommandChoices.Of(state, half.Effects, WithWolf, [], state.OpeningShields, new Lazy<Expected>(() => exposure.On(state.Live)), greedy);

        Assert.Contains(ways, way => NextTo(way.State, 1, 2) && NextTo(way.State, 1, 3));
    }

    private static bool NextTo(TurnState state, int one, int other) => state.Grid.IsAdjacent(state.HexOf(one), state.HexOf(other));

    [Fact]
    public void A_command_still_weighs_not_pushing_when_many_pushes_each_do_more_at_the_moment()
    {
        // Pushed away, the ooze can't retaliate, so each of the many hexes it can be pushed to does 1 more now than not pushing it. What
        // not pushing keeps, such as the ooze beside the others for the next card, shows only later.
        var defences = new MonsterDefences(_ => new MonsterDefence(0, [new Retaliation(1, 1)]));
        var state = State(
            Map(".......", ".......", ".......", ".......", "......."),
            [Knight(0, 4), Summon("WolfID", 2, 2) with { Health = 6, MaxHealth = 6 }, Ooze(3, 2)]).WithDefences(defences);
        var half = new GreedyTurn.Slot(Jaws, HalfSlot.Bottom, false);
        var exposure = new GreedyTurn.ExposureCache(MonsterReply.Totals(_ => ImmutableDictionary<string, double>.Empty));
        var nothing = PlayValues.Of(state, half.Effects, LegalPlays.Of(state, half.Effects)[0], []);
        var greedy = GreedyTurn.CommandedAfter(state, half, nothing, state.OpeningShields, [], exposure, WithWolf);

        var ways = CommandChoices.Of(state, half.Effects, WithWolf, [], state.OpeningShields, new Lazy<Expected>(() => exposure.On(state.Live)), greedy);

        Assert.Contains(ways, way => Aimed(way.Moves.Single().Play).First() is { Targets.IsEmpty: false, Pushes.IsEmpty: true });
        Assert.Contains(ways, way => way.Moves.Single().Value.Pushed.Length > 0);
    }

    [Fact]
    public void The_search_takes_the_push_that_sets_up_a_command_that_hits_all_adjacent()
    {
        var state = OozesApart();

        var best = TurnSearch.Rank(state, Jaws, Lash, [], board => ImmutableDictionary<string, double>.Empty, WithWolf)[0];

        Assert.Equal(12.0, best.Damage, precision: 9);
        Assert.Contains(best.Halves.SelectMany(half => half.Commanded).SelectMany(command => command.Value.Pushed), push => push.Figure >= 2);
    }

    /// <summary>Bottom: the wolf attacks for 2 and pushes 3, moves 4 and attacks for 2. Top: the knight moves 1.</summary>
    private static readonly AbilityCard Jaws = AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_TestJaws$
        Character: KnightID
        ID: {JawsId}
        Level: 1
        Initiative: 48
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TMove:
                        Move: 1
            Bottom:
                Abilities:
                    BAlly:
                        ControlActor:
                            Abilities:
                                BAllyAttack1:
                                    Attack: 2
                                    StrengthIsBase: True
                                    RangeIsBase: True
                                    SubAbilities:
                                        BAllyAttack1SubPush:
                                            Push: 3
                                BAllyMove:
                                    Move: 4
                                    StrengthIsBase: True
                                BAllyAttack2:
                                    Attack: 2
                                    StrengthIsBase: True
                                    RangeIsBase: True
                            ControlActorType: Player
                        Targeting: All
                        Filter:
                            ActorType: Summon
                            TargetType: Ally
        """));

    /// <summary>Top: the wolf attacks every adjacent enemy for 4. Bottom: the knight moves 1.</summary>
    private static readonly AbilityCard Lash = AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_TestLash$
        Character: KnightID
        ID: {LashId}
        Level: 1
        Initiative: 18
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAlly:
                        ControlActor:
                            Abilities:
                                TAllyAttack:
                                    Attack: 4
                                    Range: 1
                                    Target: -1
                                    StrengthIsBase: True
                                    RangeIsBase: True
                                    TargetIsBase: True
                                    MultiPassAttack: false
                            ControlActorType: Player
                        Targeting: All
                        Filter:
                            ActorType: Summon
                            TargetType: Ally
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """));

    private static readonly CommandRules WithWolf = new(
        new Dictionary<string, HeroSummon> { ["WolfID"] = RecordedHalvesTests.Wolf },
        new Dictionary<string, string> { ["WolfID"] = "KnightID" });
}
