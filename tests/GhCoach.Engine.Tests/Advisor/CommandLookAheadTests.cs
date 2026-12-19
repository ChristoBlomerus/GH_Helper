using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The search looks ahead through what the commands do (docs/phase-3-plan.md §3j, B2 and B3).</summary>
public sealed class CommandLookAheadTests
{
    private const int MoveAndAttackId = 910;
    private const int BigAttackId = 911;

    private static readonly BoardMap TwoRows = BoardSketch.Map("........", "........");

    private static readonly string[] OneSummon = ["Range: 5", "Filter:", "    ActorType: Summon", "    TargetType: Ally"];

    private static readonly string[] EverySummon = ["Targeting: All", "Filter:", "    ActorType: Summon", "    TargetType: Ally"];

    /// <summary>Top: a summon moves and attacks at its own stats (the wolf: move 3, attack 2). Bottom: the knight moves 1.</summary>
    private static AbilityCard MoveAndAttack(string[] targeting) => AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_MoveAndAttack$
        Character: KnightID
        ID: {MoveAndAttackId}
        Level: 1
        Initiative: 20
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAlly:
                        ControlActor:
                            Abilities:
                                TAllyMove:
                                    Move: +0
                                TAllyAttack:
                                    Attack: +0
                            ControlActorType: Player
        {string.Join('\n', targeting.Select(line => new string(' ', 16) + line))}
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """));

    /// <summary>Top: the knight attacks 1. Bottom: every summon attacks for 4 from where it stands.</summary>
    private static readonly AbilityCard BigAttack = AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_BigAttack$
        Character: KnightID
        ID: {BigAttackId}
        Level: 1
        Initiative: 40
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAttack:
                        Attack: 1
            Bottom:
                Abilities:
                    BAlly:
                        ControlActor:
                            Abilities:
                                BAllyAttack:
                                    Attack: 4
                                    StrengthIsBase: True
                            ControlActorType: Player
                        Targeting: All
                        Filter:
                            ActorType: Summon
                            TargetType: Ally
        """));

    private static readonly CommandRules WithPack = new(
        new[] { "WolfID", "HawkID" }.ToDictionary(id => id, _ => RecordedHalvesTests.Wolf),
        new[] { "WolfID", "HawkID" }.ToDictionary(id => id, _ => "KnightID"));

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Pet(string classId, int x, int y = 0) => BoardSketch.Summon(classId, x, y) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze(int x, int health) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 10 };

    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    [Fact]
    public void A_command_takes_the_hex_that_sets_up_the_command_after_it()
    {
        // The wolf stands next to the weak ooze. Staying there kills it, but then the big attack reaches nothing; from (5,0), three
        // steps round, it can kill it too and the big attack then reaches the other ooze.
        var state = BoardSketch.State(TwoRows, Knight(0), Pet("WolfID", 3), Ooze(4, health: 2), Ooze(6, health: 10));

        var best = TurnSearch.Rank(state, MoveAndAttack(OneSummon), BigAttack, [], ThreeEach, WithPack)[0];

        Assert.Equal(6.0, best.Damage, precision: 9);
        var first = best.Halves[0];
        Assert.Equal(MoveAndAttackId, first.CardId);
        Assert.Contains("move to (5,0)", Assert.Single(first.Commanded).Steps);
    }

    [Fact]
    public void With_two_summons_and_a_command_that_picks_one_both_are_weighed()
    {
        var state = BoardSketch.State(TwoRows, Knight(0), Pet("WolfID", 3), Pet("HawkID", 5), Ooze(4, health: 10));

        var ways = Ways(state, MoveAndAttack(OneSummon));

        var picked = ways.Select(way => Assert.Single(way.Moves).From.Actor.ClassId).Distinct().Order(StringComparer.Ordinal);
        Assert.Equal(["HawkID", "WolfID"], picked);
    }

    [Fact]
    public void A_command_keeps_no_more_ways_than_the_limit_and_the_greedy_one_first()
    {
        var state = BoardSketch.State(TwoRows, Knight(0), Pet("WolfID", 3), Pet("HawkID", 5), Ooze(4, health: 10));

        var card = MoveAndAttack(EverySummon);
        var greedy = Greedy(state, card);
        var ways = Ways(state, card, greedy: greedy);

        Assert.InRange(ways.Length, 2, CommandChoices.Kept + 1);
        Assert.Same(greedy, ways[0]);
    }

    [Fact]
    public void A_half_with_no_command_has_the_one_way_of_doing_nothing()
    {
        var state = BoardSketch.State(TwoRows, Knight(0), Pet("WolfID", 3), Ooze(4, health: 10));

        var way = Assert.Single(Ways(state, BigAttack, HalfSlot.Top));

        Assert.Empty(way.Moves);
    }

    private static CommandWay Greedy(TurnState state, AbilityCard card, HalfSlot slot = HalfSlot.Top) =>
        GreedyTurn.CommandedAfter(state, new GreedyTurn.Slot(card, slot, false), Standing(state, card, slot), state.OpeningShields, [], Cache(), WithPack);

    /// <summary>The ways the half's commands can go, after the half's own abilities have done nothing.</summary>
    private static ImmutableArray<CommandWay> Ways(TurnState state, AbilityCard card, HalfSlot slot = HalfSlot.Top, CommandWay? greedy = null)
    {
        var half = new GreedyTurn.Slot(card, slot, false);
        var exposure = Cache();
        return CommandChoices.Of(
            state, half.Effects, WithPack, [], state.OpeningShields, new Lazy<Expected>(() => exposure.On(state.Live)), greedy ?? Greedy(state, card, slot));
    }

    /// <summary>A play of the half that does nothing itself, so that what follows is only the commands.</summary>
    private static PlayValue Standing(TurnState state, AbilityCard card, HalfSlot slot)
    {
        var effects = new GreedyTurn.Slot(card, slot, false).Effects;
        var play = LegalPlays.Of(state, effects).First(candidate => candidate.EndHex == state.ActorHex);
        return PlayValues.Of(state, effects, play, []);
    }

    private static GreedyTurn.ExposureCache Cache() => new(MonsterReply.Totals(ThreeEach));
}
