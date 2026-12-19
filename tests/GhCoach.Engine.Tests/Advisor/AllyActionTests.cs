using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A card that has an ally perform an action: that character plays it, from where it stands (docs/phase-3-completion-plan.md §3q).</summary>
public sealed class AllyActionTests
{
    private const int CallCardId = 906;
    private const int PlainCardId = 12;

    private static readonly BoardMap Row = Map("..........");

    private static readonly CommandRules NoSummons = new(new Dictionary<string, HeroSummon>(), new Dictionary<string, string>());

    /// <summary>A deck of nothing but ×2, so that whose deck was drawn from shows.</summary>
    private static readonly ImmutableArray<DeckGroup> Doubling = [new DeckGroup(new ModifierCardKind(new ModifierMath(ModifierOperation.Multiply, 2), false), 1)];

    /// <summary>Top: an ally within 3 performs Attack 2, melee (the Soothsinger's Commanding Presence). Bottom: move 1.</summary>
    private static readonly AbilityCard CallCard = AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Call$
        Character: SoothsingerID
        ID: {CallCardId}
        Level: 1
        Initiative: 59
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    BAllyMove:
                        ControlActor:
                            Abilities:
                                TAllyAttack:
                                    Attack:
                                        Amount: 2
                                    StrengthIsBase: True
                                    RangeIsBase: True
                        Range: 3
                        Filter: Ally
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """));

    private static readonly AbilityCard PlainCard =
        new(PlainCardId, "SoothsingerID", "$plain$", "1", 40, CardPile.Discard, CardPile.Discard, Half("Heal", 1), Half("Move", 1));

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static BoardFigure Singer(int x = 0) => Player("SoothsingerID", x) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Tamer(int x) => Player("BeastTyrantID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Hound(int x) => Monster("HoundID", x) with { Health = 5, MaxHealth = 5 };

    private static ImmutableDictionary<string, double> NothingComing(LiveBoard board) => ImmutableDictionary<string, double>.Empty;

    private static TurnOption Best(TurnState state) => GreedyTurn.Rank(state, CallCard, PlainCard, [], NothingComing, NoSummons)[0];

    [Fact]
    public void The_ally_attacks_the_enemy_next_to_it_and_the_turn_counts_it()
    {
        var best = Best(State(Row, Singer(), Tamer(2), Hound(3)));

        var half = Assert.Single(best.Halves, half => half.CardId == CallCardId && half.Slot == HalfSlot.Top && !half.IsDefault);
        var ally = Assert.Single(half.Commanded);
        Assert.Equal(("BeastTyrantID", FigureRole.Player), (ally.SummonClassId, ally.Role));
        Assert.Equal(2.0, ally.Value.Damage);
        Assert.False(half.CommandsOthers);
    }

    [Fact]
    public void Nothing_is_done_when_no_ally_is_within_the_range()
    {
        var best = Best(State(Row, Singer(), Tamer(5), Hound(6)));

        Assert.All(best.Halves, half => Assert.Empty(half.Commanded));
    }

    [Fact]
    public void An_ally_draws_from_its_own_modifier_deck()
    {
        var state = State(Row, Singer(), Tamer(2), Hound(3)).WithDecks(classId => classId == "BeastTyrantID" ? Doubling : []);

        var best = Best(state);

        Assert.Equal(4.0, Assert.Single(best.Halves.SelectMany(half => half.Commanded)).Value.Damage);
    }

    [Fact]
    public void An_attack_the_card_adds_to_the_figures_own_cannot_be_given_to_a_character()
    {
        var command = new CardEffect("C", Command.Type, 0, 3, null, 0, false, false, ["Ally"], null,
            [Effect("Attack", 2)], YamlReader.Parse("Filter: Ally").Root);

        var pick = NoSummons.PickedBy(command, State(Row, Singer(), Tamer(2), Hound(3)));

        Assert.False(Command.IsWhole(command));
        Assert.Empty(pick.Figures);
        Assert.True(pick.CanPickOthers);
    }
}
