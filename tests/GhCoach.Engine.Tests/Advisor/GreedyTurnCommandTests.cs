using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>A card that commands the character's summons: they move and attack from their own hexes, and the turn counts what they do (docs/phase-3-plan.md, P3-M4).</summary>
public sealed class GreedyTurnCommandTests
{
    private const int CommandCardId = 903;
    private const int PlainCardId = 12;

    private static readonly BoardMap Row = BoardSketch.Map("........");

    /// <summary>Top: the wolf moves 3 and attacks 3 (its own attack 2 and the card's 1). Bottom: the wolf attacks 4 at two targets.</summary>
    private static readonly AbilityCard CommandCard = AbilityCardParser.Parse(Samples.Root(RecordedHalvesTests.CommandCard));

    private static readonly AbilityCard PlainCard =
        new(PlainCardId, "KnightID", "$plain$", "1", 40, CardPile.Discard, CardPile.Discard, Half("Attack", 1), Half("Move", 1));

    private static readonly CommandRules WithWolf = new(
        new Dictionary<string, HeroSummon> { ["WolfID"] = RecordedHalvesTests.Wolf },
        new Dictionary<string, string> { ["WolfID"] = "KnightID" })
    {
        Companions = new Dictionary<string, string> { ["KnightID"] = "WolfID" },
    };

    /// <summary>Three summons of the knight's with the wolf's stats, the wolf its companion.</summary>
    private static readonly CommandRules WithPack = new(
        new[] { "WolfID", "HawkID", "OwlID" }.ToDictionary(id => id, _ => RecordedHalvesTests.Wolf),
        new[] { "WolfID", "HawkID", "OwlID" }.ToDictionary(id => id, _ => "KnightID"))
    {
        Companions = new Dictionary<string, string> { ["KnightID"] = "WolfID" },
    };

    private const int PackCardId = 905;

    private static readonly string[] AllSummons = ["Targeting: All", "Target: -1", "Filter:", "    ActorType: Summon", "    TargetType: Ally"];

    /// <summary>A card whose top has summons attack at their own stats, picked as <paramref name="targeting"/> says; its bottom is a move 1.</summary>
    private static AbilityCard PackCard(params string[] targeting) => AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Pack$
        Character: KnightID
        ID: {PackCardId}
        Level: 1
        Initiative: 30
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAlly:
                        ControlActor:
                            Abilities:
                                TAllyAttack:
                                    Attack: +0
                            ControlActorType: Player
        {string.Join('\n', targeting.Select(line => new string(' ', 16) + line))}
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """));

    private static ImmutableArray<TurnOption> RankPack(TurnState state, params string[] targeting) =>
        GreedyTurn.Rank(state, PackCard(targeting), PlainCard, [], ThreeEach, WithPack);

    private static bool PlaysPackTop(TurnOption option) =>
        option.Halves.Any(half => half.CardId == PackCardId && half.Slot == HalfSlot.Top && !half.IsDefault);

    private static IEnumerable<string> EveryoneCommanded(IEnumerable<TurnOption> options) =>
        options.SelectMany(option => option.Halves).SelectMany(half => half.Commanded).Select(commanded => commanded.SummonClassId).Distinct();

    private static string[] CommandedBy(TurnOption option) =>
        [.. EveryoneCommanded([option]).Order(StringComparer.Ordinal)];

    private static BoardFigure Beast(string classId, int x) => BoardSketch.Summon(classId, x) with { Health = 6, MaxHealth = 6 };

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static BoardFigure Knight(int x = 0) => BoardSketch.Player("KnightID", x) with { Health = 8, MaxHealth = 8 };

    private static BoardFigure Wolf(int x) => BoardSketch.Summon("WolfID", x) with { Health = 6, MaxHealth = 6 };

    private static BoardFigure Ooze(int x, int health = 3) => BoardSketch.Monster("OozeID", x) with { Health = health, MaxHealth = 5 };

    private static ImmutableDictionary<string, double> ThreeEach(LiveBoard board) =>
        ImmutableDictionary<string, double>.Empty.Add("KnightID", 3.0 * board.Figures.Count(figure => figure.Role == FigureRole.Monster));

    private static RankedTurns Rank(TurnState state, CommandRules? commands) =>
        GreedyTurn.RankWithin(state, CommandCard, PlainCard, [], ThreeEach, TimeSpan.MaxValue, commands);

    [Fact]
    public void A_commanded_summon_moves_and_attacks_from_its_own_hex_and_the_turn_counts_it()
    {
        // The knight is far from the ooze; the wolf is four hexes from it, and moves 3 and hits 3.
        var state = BoardSketch.State(Row, Knight(0), Wolf(2), Ooze(6));

        var best = Rank(state, WithWolf).Options[0];

        Assert.Equal((3.0, 1.0), (best.Damage, best.Kills));
        var command = Assert.Single(best.Halves, half => half.CardId == CommandCardId && half.Commanded.Length > 0);
        var wolf = Assert.Single(command.Commanded);
        Assert.Equal(("WolfID", "(2,0)"), (wolf.SummonClassId, wolf.From));
        Assert.Contains("move to (5,0)", wolf.Steps);
        Assert.Contains("attack OozeID at (6,0)", wolf.Steps);
    }

    [Fact]
    public void A_commanded_summons_line_names_the_summon_as_the_game_does()
    {
        var rules = ActorNamesTests.Rules with
        {
            Summons = ImmutableDictionary<string, HeroSummon>.Empty.Add("WolfID", RecordedHalvesTests.Wolf with { LocKey = "$Wolf$" }),
            Text = LocalizationTable.Empty.With([KeyValuePair.Create("Wolf", "Dire Wolf")]),
        };
        var best = Rank(BoardSketch.State(Row, Knight(0), Wolf(2), Ooze(6)), WithWolf).Options[0];
        var command = Assert.Single(best.Halves, half => half.Commanded.Length > 0);

        var line = Assert.Single(PlayText.CommandedLines(rules, command));

        Assert.StartsWith("Dire Wolf at (2,0): ", line);
    }

    [Fact]
    public void A_commanded_summons_attack_on_a_poisoned_enemy_is_one_stronger()
    {
        var poisoned = Ooze(6, health: 5) with { Conditions = ["Poison"] };
        var state = BoardSketch.State(Row, Knight(0), Wolf(2), poisoned);

        var best = Rank(state, WithWolf).Options[0];

        Assert.Equal(4.0, best.Damage, precision: 9); // the wolf's attack 3 and the poison's 1
    }

    [Fact]
    public void A_command_that_is_priced_is_not_listed_as_unpriced()
    {
        var state = BoardSketch.State(Row, Knight(0), Wolf(2), Ooze(6));

        var best = Rank(state, WithWolf).Options[0];

        Assert.DoesNotContain("ControlActor", best.Unpriced);
    }

    [Fact]
    public void Without_the_summons_rules_the_command_is_left_unpriced_as_before()
    {
        var state = BoardSketch.State(Row, Knight(0), Wolf(2), Ooze(6));

        var options = Rank(state, commands: null).Options;

        Assert.All(options.SelectMany(option => option.Halves), half => Assert.Empty(half.Commanded));
        Assert.Contains(options, option => option.Unpriced.Contains("ControlActor"));
        Assert.Equal(0.0, options.Max(option => option.Damage));
    }

    [Fact]
    public void A_summon_that_belongs_to_another_class_is_not_commanded()
    {
        var state = BoardSketch.State(Row, Knight(0), Wolf(2), Ooze(6));
        var other = new CommandRules(WithWolf.Summons, new Dictionary<string, string> { ["WolfID"] = "MageID" });

        var options = Rank(state, other).Options;

        Assert.All(options.SelectMany(option => option.Halves), half => Assert.Empty(half.Commanded));
        Assert.Equal(0.0, options.Max(option => option.Damage));
    }

    [Fact]
    public void A_command_with_no_summon_on_the_board_has_nothing_to_price_and_nothing_to_flag()
    {
        var state = BoardSketch.State(Row, Knight(0), Ooze(6));

        var options = Rank(state, WithWolf).Options;

        Assert.All(options.SelectMany(option => option.Halves), half => Assert.Empty(half.Commanded));
        Assert.All(options, option => Assert.DoesNotContain("ControlActor", option.Unpriced));
    }

    [Fact]
    public void The_summons_kill_takes_the_monster_off_the_board_the_next_half_is_played_on()
    {
        // The wolf kills the only ooze with the first half; the plain card's attack then has no one to hit.
        var state = BoardSketch.State(Row, Knight(0), Wolf(4), Ooze(6, health: 3));

        var best = Rank(state, WithWolf).Options[0];

        Assert.Equal(3.0, best.Damage, precision: 9);
        Assert.Equal(0.0, best.Exposure, precision: 9);
    }

    [Fact]
    public void Each_summon_a_command_on_all_of_them_reaches_is_commanded_in_turn()
    {
        // One ooze between two summons: each hits it where it stands for 2, and the second hit lands on what the first left.
        var state = BoardSketch.State(Row, Knight(0), Wolf(3), Beast("HawkID", 5), Ooze(4, health: 9));

        var best = RankPack(state, AllSummons)[0];

        Assert.Equal(["HawkID", "WolfID"], CommandedBy(best));
        Assert.Equal(4.0, best.Damage, precision: 9);
    }

    [Fact]
    public void A_command_on_the_companion_has_only_the_companion_play_it()
    {
        // The hawk is the knight's too and stands next to the ooze, but the game offers the command to the companion alone.
        var state = BoardSketch.State(Row, Knight(0), Wolf(3), Ooze(4, health: 9), Beast("HawkID", 5));

        var options = GreedyTurn.Rank(state, CommandCard, PlainCard, [], ThreeEach, WithPack);

        Assert.Equal(["WolfID"], EveryoneCommanded(options));
        Assert.Equal(4.0, options[0].Damage, precision: 9); // the wolf alone, with the bottom's attack 4
    }

    [Fact]
    public void A_command_with_a_range_leaves_out_the_summons_farther_off()
    {
        // The wolf is next to the knight; the hawk is five hexes off, and no move the knight has brings it next to the knight.
        var state = BoardSketch.State(Row, Knight(1), Wolf(2), Ooze(3, health: 9), Ooze(5, health: 9), Beast("HawkID", 6));

        var options = RankPack(state, "Range: 1", "Target: -1", "Filter:", "    ActorType: Summon", "    TargetType: Ally");

        Assert.Equal(["WolfID"], EveryoneCommanded(options));
        Assert.Equal(2.0, options[0].Damage, precision: 9);
    }

    [Fact]
    public void A_command_on_one_summon_has_the_one_that_does_the_most_play_it()
    {
        // The hawk is listed first and has no one to hit; the wolf is next to the ooze.
        var state = BoardSketch.State(Row, Knight(2), Beast("HawkID", 1), Wolf(4), Ooze(5, health: 9));

        var best = RankPack(state, "Range: 3", "Filter:", "    ActorType: Summon", "    TargetType: Ally")[0];

        Assert.Equal(["WolfID"], CommandedBy(best));
        Assert.Equal(2.0, best.Damage, precision: 9);
    }

    [Fact]
    public void A_command_on_two_summons_has_two_of_them_play_it()
    {
        var state = BoardSketch.State(Row, Knight(2), Beast("HawkID", 1), Wolf(4), Beast("OwlID", 6), Ooze(5, health: 9));

        var best = RankPack(state, "Range: 5", "Target: 2", "Filter:", "    ActorType: Summon", "    TargetType: Ally")[0];

        Assert.Equal(["OwlID", "WolfID"], CommandedBy(best));
        Assert.Equal(4.0, best.Damage, precision: 9);
    }

    [Fact]
    public void A_command_on_an_enemy_has_no_summon_play_it_and_is_listed_as_not_priced()
    {
        var state = BoardSketch.State(Row, Knight(0), Wolf(3), Ooze(4, health: 9));

        var options = RankPack(state, "Range: 4", "Filter: Enemy");

        Assert.Empty(EveryoneCommanded(options));
        Assert.All(options.Where(PlaysPackTop), option => Assert.Contains("ControlActor", option.Unpriced));
        Assert.Contains(options, PlaysPackTop);
    }

    [Theory]
    [InlineData("Range: 1", "command no one: nothing it can command is in reach")]
    [InlineData("Range: 5", "command the summons")]
    public void A_command_says_when_no_summon_is_in_reach(string range, string step)
    {
        // The wolf is four hexes off, and no move the knight has brings it next to the wolf.
        var state = BoardSketch.State(Row, Knight(1), Ooze(3, health: 9), Wolf(5));

        var options = RankPack(state, range, "Filter:", "    ActorType: Summon", "    TargetType: Ally");

        Assert.All(
            options.SelectMany(option => option.Halves).Where(half => half.CardId == PackCardId && half.Slot == HalfSlot.Top && !half.IsDefault),
            half => Assert.Contains(step, half.Steps));
    }

    [Fact]
    public void A_move_of_an_enemy_with_none_in_reach_is_skipped_in_words_not_by_its_name_in_the_rules()
    {
        // The top moves an enemy within 1 hex, and the only ooze is seven hexes off.
        var mindControl = AbilityCardParser.Parse(Samples.Root($"""
            Parser: AbilityCard
            Name: $ABILITY_CARD_Sway$
            Character: KnightID
            ID: {PackCardId}
            Level: 1
            Initiative: 30
            Discard: [Discard,Discard]
            Data:
                Top:
                    Abilities:
                        TControl:
                            ControlActor:
                                Abilities:
                                    EnemyWillDoThis:
                                        Move: 1
                                        StrengthIsBase: True
                                ControlActorType: Player
                            Range: 1
                            Target: 1
                            Filter: Enemy
                Bottom:
                    Abilities:
                        BMove:
                            Move: 1
            """));
        var state = BoardSketch.State(Row, Knight(0), Ooze(7, health: 9));

        var options = GreedyTurn.Rank(state, mindControl, PlainCard, [], ThreeEach);

        var steps = options.SelectMany(option => option.Halves).SelectMany(half => half.Steps).ToList();
        Assert.Contains("move no enemy", steps);
        Assert.DoesNotContain("skip the controlactor", steps);
    }

    [Fact]
    public void A_command_that_is_not_priced_says_it_is_played_as_printed()
    {
        var state = BoardSketch.State(Row, Knight(0), Wolf(3), Ooze(4, health: 9));

        var options = RankPack(state, "Range: 4", "Filter: Enemy");

        Assert.All(
            options.SelectMany(option => option.Halves).Where(half => half.CardId == PackCardId && half.Slot == HalfSlot.Top && !half.IsDefault),
            half => Assert.Contains("play the command as printed", half.Steps));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_command_on_an_ally_is_listed_as_not_priced_when_another_character_could_take_it(bool characterInReach)
    {
        BoardFigure[] figures = characterInReach
            ? [Knight(0), BoardSketch.Player("MageID", 1), Wolf(2), Ooze(3, health: 9)]
            : [Knight(0), Wolf(2), Ooze(3, health: 9)];

        var options = RankPack(BoardSketch.State(Row, figures), "Range: 3", "Filter: Ally");

        // The summon is an ally too, so it is still priced.
        Assert.Equal(["WolfID"], CommandedBy(options[0]));
        Assert.All(options.Where(PlaysPackTop), option => Assert.Equal(characterInReach, option.Unpriced.Contains("ControlActor")));
    }
}
