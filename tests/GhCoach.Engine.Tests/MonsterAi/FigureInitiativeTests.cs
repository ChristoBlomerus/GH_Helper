using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.MonsterAi;

/// <summary>
/// The initiative a monster's focus tie-break sees for a player or a hero summon. A player acts at the initiative of the first card
/// chosen this round (99 when long resting); a hero summon acts right beside its owner's turn, so it takes the owner's initiative.
/// Checked against a real journal: the Bear acted next to its owner every round.
/// </summary>
public sealed class FigureInitiativeTests
{
    private static AbilityCard Card(int id, string classId, int initiative) =>
        AbilityCardParser.Parse(YamlReader.Parse(
            $"Parser: AbilityCard\nID: {id}\nCharacter: {classId}\nName: $Card{id}$\nLevel: 1\nInitiative: {initiative}\nDiscard: [Discard, Lost]\nData:\n    Top:\n        Abilities:\n    Bottom:\n        Abilities:\n").Root);

    private static RulesDatabase Rules(params AbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: cards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static BoardFigure Player(string classId, bool longResting = false, params int[] cards) =>
        new(FigureRole.Player, classId, "", 0, 0, 1, [], longResting, [.. cards]);

    private static BoardFigure Summon(string classId) =>
        new(FigureRole.HeroSummon, classId, "", 1, 0, 1, [], false, []);

    private static readonly RulesDatabase Known = Rules(Card(490, "BeastTyrantID", 29), Card(492, "BeastTyrantID", 86), Card(308, "PlagueheraldID", 43));

    [Fact]
    public void A_player_has_the_initiative_of_the_first_card_chosen_this_round()
    {
        var tyrant = Player("BeastTyrantID", cards: [490, 492]);

        Assert.Equal(29, FigureInitiative.Of(Known, [tyrant], tyrant));
    }

    [Fact]
    public void A_long_resting_player_acts_last()
    {
        var herald = Player("PlagueheraldID", longResting: true, cards: [308]);

        Assert.Equal(99, FigureInitiative.Of(Known, [herald], herald));
    }

    [Fact]
    public void A_player_with_no_card_chosen_yet_has_no_initiative()
    {
        var herald = Player("PlagueheraldID");

        Assert.Equal(99, FigureInitiative.Of(Known, [herald], herald));
    }

    [Fact]
    public void A_hero_summon_takes_the_initiative_of_its_owner()
    {
        var tyrant = Player("BeastTyrantID", cards: [490, 492]);
        var herald = Player("PlagueheraldID", cards: [308]);
        var bear = Summon("BeastTyrantBearID");

        Assert.Equal(29, FigureInitiative.Of(Known, [herald, tyrant, bear], bear));
    }

    [Fact]
    public void A_hero_summon_follows_its_owner_to_the_end_when_the_owner_long_rests()
    {
        var tyrant = Player("BeastTyrantID", longResting: true, cards: [490]);
        var bear = Summon("BeastTyrantBearID");

        Assert.Equal(99, FigureInitiative.Of(Known, [tyrant, bear], bear));
    }

    [Fact]
    public void A_hero_summon_whose_owner_is_not_on_the_board_acts_last()
    {
        var herald = Player("PlagueheraldID", cards: [308]);
        var bear = Summon("BeastTyrantBearID");

        Assert.Equal(99, FigureInitiative.Of(Known, [herald, bear], bear));
    }

    [Fact]
    public void A_summon_made_by_a_card_takes_the_initiative_of_the_class_whose_card_made_it()
    {
        // Real export: Summoner's Endless Spikes (253) makes the Nail Sphere, whose name says nothing about its owner. A monster that chose it
        // over the Summoner herself did so on a tie at the Summoner's initiative, not at 99.
        var spikes = AbilityCardParser.Parse(YamlReader.Parse(
            "Parser: AbilityCard\nID: 253\nCharacter: SummonerID\nName: $Spikes$\nLevel: 1\nInitiative: 61\nDiscard: [Discard, Lost]\nData:\n    Top:\n        Abilities:\n            TSummon:\n                Summon: NailSphereID\n    Bottom:\n        Abilities:\n").Root);
        var rules = Rules(spikes, Card(240, "SummonerID", 25));
        var summoner = Player("SummonerID", cards: [240, 253]);
        var sphere = Summon("NailSphereID");

        Assert.Equal(25, FigureInitiative.Of(rules, [summoner, sphere], sphere));
    }

    [Fact]
    public void When_two_class_names_could_own_a_summon_the_longest_wins()
    {
        var beast = Player("BeastID", cards: [308]);
        var tyrant = Player("BeastTyrantID", cards: [490]);
        var bear = Summon("BeastTyrantBearID");

        Assert.Equal(29, FigureInitiative.Of(Known, [beast, tyrant, bear], bear));
    }
}
