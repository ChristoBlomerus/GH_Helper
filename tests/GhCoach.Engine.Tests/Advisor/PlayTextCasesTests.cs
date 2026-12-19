using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// What a card choice says about the other boards a split deck leaves it with (docs/phase-3-plan.md §3l, L6): one more step line when the
/// best turn on another board reads differently, for the likeliest such board, naming each deck whose side differs.
/// </summary>
public sealed class PlayTextCasesTests
{
    private static readonly RulesDatabase Rules =
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty, // so a deck is named by its id
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty, // so a card is "Card 31"
            Diagnostics: new ImportDiagnostics(0, []));

    private static readonly ImmutableArray<AbilityCard> Cards = [Card(31), Card(32)];

    [Fact]
    public void One_board_adds_no_line()
    {
        Assert.Null(PlayText.OtherBoardLine(Rules, Cards, [Of(1.0, Turn("attack", "move"))]));
    }

    [Fact]
    public void Other_boards_that_read_the_same_add_no_line()
    {
        Assert.Null(PlayText.OtherBoardLine(
            Rules, Cards, [Of(0.75, Turn("attack", "move"), Later("Hound")), Of(0.25, Turn("attack", "move"), First("Hound"))]));
    }

    [Fact]
    public void The_likeliest_board_that_reads_differently_is_given_with_the_decks_that_differ_there_and_its_chance()
    {
        // 9/16, 3/16, 3/16 and 1/16: the first that reads otherwise is the third, where only the Hounds are on their other side.
        var line = PlayText.OtherBoardLine(
            Rules,
            Cards,
            [
                Of(0.5625, Turn("attack", "move"), First("Archer"), Later("Hound")),
                Of(0.1875, Turn("attack", "move"), Later("Archer"), Later("Hound")),
                Of(0.1875, Turn("shield", "move"), First("Archer"), First("Hound")),
                Of(0.0625, Turn("heal", "move"), Later("Archer"), First("Hound")),
            ]);

        Assert.Equal("If the Hounds act before you (19% of the time): Card 31 top: shield; Card 32 bottom: move", line);
    }

    [Fact]
    public void Each_deck_that_differs_is_named_with_its_side()
    {
        var line = PlayText.OtherBoardLine(
            Rules, Cards, [Of(0.75, Turn("attack", "move"), Later("Archer"), First("Hound")), Of(0.25, Turn("shield", "move"), First("Archer"), Later("Hound"))]);

        Assert.Equal("If the Archers act before you and the Hounds act after you (25% of the time): Card 31 top: shield; Card 32 bottom: move", line);
    }

    [Fact]
    public void A_summons_command_that_reads_differently_counts()
    {
        var commanding = Turn("command the summons", "move");
        TurnOption Commanded(string step) => commanding with
        {
            Halves = commanding.Halves.SetItem(0, commanding.Halves[0] with { Commanded = [new CommandedPlay("BearID", "(2,0)", new Play([], 0), Worth(), [step])] }),
        };

        var line = PlayText.OtherBoardLine(
            Rules, Cards, [Of(0.5, Commanded("attack (1,0)"), Later("Hound")), Of(0.5, Commanded("attack (3,0)"), First("Hound"))]);

        Assert.Equal("If the Hounds act before you (50% of the time): Card 31 top: command the summons; BearID at (2,0): attack (3,0); Card 32 bottom: move", line);
    }

    [Fact]
    public void The_sides_of_a_board_are_said_as_they_are()
    {
        Assert.Equal("the Archers act after you and the Hounds act before you", PlayText.Sides(Rules, [Later("Archer"), First("Hound")]));
    }

    [Fact]
    public void Every_board_is_listed_with_its_chance_sides_score_and_halves()
    {
        var lines = PlayText.BoardLines(
            Rules,
            Cards,
            [Of(0.75, Turn("attack", "move") with { Score = 1.5 }, Later("Hound")), Of(0.25, Turn("shield", "move") with { Score = -0.46 }, First("Hound"))]);

        Assert.Equal(
            [
                "board 1 of 2, 75% (the Hounds act after you): scores +1.5",
                "    Card 31 top: attack",
                "    Card 32 bottom: move",
                "board 2 of 2, 25% (the Hounds act before you): scores -0.5",
                "    Card 31 top: shield",
                "    Card 32 bottom: move",
            ],
            lines);
    }

    [Fact]
    public void One_board_is_not_listed_apart_from_the_pairs_own_turn()
    {
        Assert.Empty(PlayText.BoardLines(Rules, Cards, [Of(1.0, Turn("attack", "move"))]));
    }

    private static DeckSide First(string deck) => new(deck, true);

    private static DeckSide Later(string deck) => new(deck, false);

    private static PairCase Of(double weight, TurnOption turn, params DeckSide[] sides) => new(weight, [.. sides], turn, 0);

    private static TurnOption Turn(string top, string bottom) =>
        new([Half(31, HalfSlot.Top, top), Half(32, HalfSlot.Bottom, bottom)], 0, 0, 0, 0, 0, []);

    private static TurnHalf Half(int card, HalfSlot slot, string step) =>
        new(card, slot, false, false, [], new Play([], 0), Worth(), [step]);

    private static PlayValue Worth() => new([], [], [], 0, []);

    private static AbilityCard Card(int id)
    {
        var half = new CardHalf([], 0, [], YMapping.Empty);
        return new(id, "KnightID", "$card$", "1", id, CardPile.Discard, CardPile.Discard, half, half);
    }
}
