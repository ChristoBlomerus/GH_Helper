using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The summon a class always brings is placed after round 1's cards are chosen (<c>PhaseManager.cs:114-131</c>), so at that choice it is not
/// on the board. The advice puts it there (docs/phase-3-plan.md §3i, Step 1).
/// </summary>
public sealed class CompanionsTests
{
    private const string Tamer = "TamerID";
    private const string Pup = "PupID";

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty
                .Add(Tamer, new CharacterClass(Tamer, "$tamer$", 10, [], null, Pup))
                .Add("BruteID", new CharacterClass("BruteID", "$brute$", 10, [], null)),
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty,
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add(Pup, new HeroSummon(Pup, "$pup$", [8, 9, 11], null, 3, 2, 1, YMapping.Empty)),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static BoardFigure Owner(int x, int y = 0) => Player(Tamer, x, y) with { Level = 3, Health = 6, MaxHealth = 6 };

    /// <summary>The name the note gives the pup, from these rules, which have no text for it.</summary>
    private static string PupName => ActorNames.OfSummon(Rules(), Pup);

    private static (LiveBoard Board, ImmutableArray<PlacedCompanion> Placed) At(BoardMap map, int round, params BoardFigure[] figures) =>
        Companions.At(map, new LiveBoard(round, "SelectAbilityCardsOrLongRest", [.. figures]), round, Rules());

    private static BoardFigure PupOn(LiveBoard board) => Assert.Single(board.Figures, figure => figure.ClassId == Pup);

    [Fact]
    public void At_round_one_the_companion_stands_next_to_its_owner_on_the_side_of_the_nearest_enemy()
    {
        var (board, placed) = At(Map("......."), 1, Owner(2), Monster("OozeID", 6));

        var pup = PupOn(board);
        Assert.Equal((3, 0), (pup.X, pup.Y));
        Assert.Equal(new PlacedCompanion(Pup, Tamer, 3, 0), Assert.Single(placed));
    }

    [Fact]
    public void It_has_full_health_at_its_owners_level_and_is_a_summon()
    {
        var (board, _) = At(Map("......."), 1, Owner(2), Monster("OozeID", 6));

        var pup = PupOn(board);
        Assert.Equal((FigureRole.HeroSummon, 11, 11, 3), (pup.Role, pup.Health, pup.MaxHealth, pup.Level));
        Assert.Empty(pup.Conditions);
    }

    [Fact]
    public void It_is_listed_after_the_party_and_before_the_monsters_so_the_others_keep_their_places()
    {
        var (board, _) = At(Map("......."), 1, Owner(2), Player("BruteID", 0), Monster("OozeID", 6));

        Assert.Equal([Tamer, "BruteID", Pup, "OozeID"], board.Figures.Select(figure => figure.ClassId));
    }

    [Fact]
    public void A_hex_with_a_figure_a_trap_or_an_obstacle_on_it_is_not_free()
    {
        // Ahead of the owner is a trap, behind it an ally; only the hexes of the other rows are left.
        var (board, _) = At(Map(".......", "...T...", "......."), 1, Owner(2, 1), Player("BruteID", 1, 1), Monster("OozeID", 6, 1));

        var pup = PupOn(board);
        Assert.NotEqual(1, pup.Y);
    }

    [Fact]
    public void Of_hexes_as_near_an_enemy_the_first_on_the_board_is_taken()
    {
        var (board, _) = At(Map("....."), 1, Owner(2), Monster("OozeID", 0), Monster("OozeID", 4));

        Assert.Equal((1, 0), (PupOn(board).X, PupOn(board).Y));
    }

    [Fact]
    public void With_no_enemy_in_sight_the_first_free_hex_next_to_the_owner_is_taken()
    {
        var (board, _) = At(Map("....."), 1, Owner(2));

        Assert.Equal((1, 0), (PupOn(board).X, PupOn(board).Y));
    }

    [Fact]
    public void After_round_one_the_board_is_as_it_is()
    {
        var (board, placed) = At(Map("......."), 2, Owner(2), Monster("OozeID", 6));

        Assert.Empty(placed);
        Assert.DoesNotContain(board.Figures, figure => figure.ClassId == Pup);
    }

    [Fact]
    public void A_companion_already_on_the_board_is_not_placed_again()
    {
        var (board, placed) = At(Map("......."), 1, Owner(2), Summon(Pup, 3), Monster("OozeID", 6));

        Assert.Empty(placed);
        Assert.Single(board.Figures, figure => figure.ClassId == Pup);
    }

    [Fact]
    public void A_party_with_no_companion_class_gets_no_one_placed()
    {
        var (board, placed) = At(Map("......."), 1, Player("BruteID", 2), Monster("OozeID", 6));

        Assert.Empty(placed);
        Assert.Equal(2, board.Figures.Length);
    }

    [Fact]
    public void The_note_says_where_it_was_placed_and_that_it_can_still_change()
    {
        var note = Companions.Note([new PlacedCompanion(Pup, Tamer, 4, 6)], Rules());

        Assert.Equal($"Round 1: the {PupName} is placed at (4,6) for this advice. You place it after choosing cards, and the starting hexes can still change.", note);
    }

    [Fact]
    public void With_two_companions_the_note_names_both()
    {
        var note = Companions.Note([new PlacedCompanion(Pup, Tamer, 4, 6), new PlacedCompanion("CubID", "HunterID", 1, 2)], Rules());

        Assert.Equal($"Round 1: the {PupName} is placed at (4,6) and the CubID at (1,2) for this advice. You place them after choosing cards, and the starting hexes can still change.", note);
    }

    [Fact]
    public void Nothing_placed_has_no_note()
    {
        Assert.Null(Companions.Note([], Rules()));
    }

    [Fact]
    public void A_card_choice_at_round_one_is_advised_with_the_companion_on_the_board_and_says_so()
    {
        static string J(string text) => text.Replace('\'', '"');
        string[] lines =
        [
            J("{'v':1,'kind':'map','round':1,'width':7,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1]],'props':[]}"),
            J($"{{'v':1,'kind':'live','phase':'SelectAbilityCardsOrLongRest','round':1,'players':[{{'class':'{Tamer}','level':3,'health':6,'maxHealth':6,'tile':[0,0],'conditions':[],'longResting':false,'hand':[11,12],'round':[]}}],'heroSummons':[],'monsters':[{{'faction':'enemy','class':'OozeID','level':1,'tile':[6,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}}]}}"),
        ];
        var rules = Rules() with
        {
            AbilityCards = ImmutableDictionary<int, AbilityCard>.Empty
                .Add(11, Card(11, "Move", 2))
                .Add(12, Card(12, "Move", 1)),
        };
        var history = JournalReader.Read(lines).Events;
        var selection = new GhCoach.Engine.Advisor.Recorded.RecordedSelection(
            1, history[1], LiveBoard.From(history[1]), BoardMap.From(history[0]), 1, ImmutableDictionary<string, ImmutableArray<int>>.Empty, []);

        var advice = CardSelectionAdvisor.For(selection, Tamer, rules, history, _ => MonsterReply.Total(ImmutableDictionary<string, double>.Empty));

        Assert.Null(advice.Unavailable);
        Assert.StartsWith($"Round 1: the {PupName} is placed at (1,0)", advice.Note, StringComparison.Ordinal);
    }

    private static AbilityCard Card(int id, string type, int amount)
    {
        var half = new CardHalf([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);
        return new AbilityCard(id, Tamer, $"$card{id}$", "1", 10 * id, CardPile.Discard, CardPile.Discard, half, half);
    }
}
