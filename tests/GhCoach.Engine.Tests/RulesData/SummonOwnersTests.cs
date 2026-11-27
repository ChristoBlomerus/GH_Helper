using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Who owns a hero summon. The journal does not say, but the rules do: a card whose ability reads <c>Summon: NailSphereID</c> makes that
/// summon for its class, and a class's <c>CompanionSummonData</c> names its companion. Checked against the real export, where Endless Spikes
/// (a Summoner card) makes the Nail Sphere and a monster that picked it as its focus was found to rank it at the Summoner's initiative.
/// </summary>
public sealed class SummonOwnersTests
{
    private static AbilityCard Card(int id, string classId, string top, string bottom = "BMove:\n                Move: 3") =>
        AbilityCardParser.Parse(YamlReader.Parse(
            $"Parser: AbilityCard\nID: {id}\nCharacter: {classId}\nName: $Card{id}$\nLevel: 1\nInitiative: 10\nDiscard: [Discard, Lost]\nData:\n    Top:\n        Abilities:\n            {top}\n    Bottom:\n        Abilities:\n            {bottom}\n").Root);

    private static string SummonOf(string summonId, string key = "TSummon") => $"{key}:\n                Summon: {summonId}\n                Target: 3";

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

    [Fact]
    public void A_summon_made_by_a_top_ability_belongs_to_the_class_of_the_card()
    {
        var rules = Rules(Card(253, "SummonerID", SummonOf("NailSphereID")));

        Assert.Equal("SummonerID", SummonOwners.Of(rules)["NailSphereID"]);
    }

    [Fact]
    public void A_summon_made_by_a_bottom_ability_counts_too()
    {
        var rules = Rules(Card(7, "BardID", "TMove:\n                Move: 2", SummonOf("SpiritBannerID", "BSummon")));

        Assert.Equal("BardID", SummonOwners.Of(rules)["SpiritBannerID"]);
    }

    [Fact]
    public void Several_cards_of_one_class_making_the_same_summon_are_one_owner()
    {
        var rules = Rules(Card(1, "SummonerID", SummonOf("NailSphereID")), Card(2, "SummonerID", SummonOf("NailSphereID")));

        Assert.Equal("SummonerID", SummonOwners.Of(rules)["NailSphereID"]);
    }

    [Fact]
    public void A_summon_made_by_cards_of_two_classes_has_no_single_owner()
    {
        var rules = Rules(Card(1, "SummonerID", SummonOf("DecoyID")), Card(2, "BardID", SummonOf("DecoyID")));

        Assert.DoesNotContain("DecoyID", SummonOwners.Of(rules).Keys);
    }

    [Fact]
    public void A_card_that_makes_no_summon_adds_nothing()
    {
        var rules = Rules(Card(1, "AxeID", "TMove:\n                Move: 2"));

        Assert.Empty(SummonOwners.Of(rules));
    }

    [Fact]
    public void A_companion_belongs_to_its_class()
    {
        var tyrant = new CharacterClass("BeastTyrantID", "$BeastTyrant$", 10, [], null, "BeastTyrantBearID");
        var rules = Rules() with { Classes = ImmutableDictionary<string, CharacterClass>.Empty.Add(tyrant.Id, tyrant) };

        Assert.Equal("BeastTyrantID", SummonOwners.Of(rules)["BeastTyrantBearID"]);
    }

    [Fact]
    public void A_command_knows_each_classes_companion()
    {
        var tyrant = new CharacterClass("BeastTyrantID", "$BeastTyrant$", 10, [], null, "BeastTyrantBearID");
        var knight = new CharacterClass("KnightID", "$Knight$", 10, [], null);
        var rules = Rules() with
        {
            Classes = ImmutableDictionary<string, CharacterClass>.Empty.Add(tyrant.Id, tyrant).Add(knight.Id, knight),
        };

        var companion = Assert.Single(GhCoach.Engine.Advisor.CommandRules.From(rules).Companions);

        Assert.Equal(("BeastTyrantID", "BeastTyrantBearID"), (companion.Key, companion.Value));
    }

    [Fact]
    public void Ownership_lists_card_made_summons_beside_companions()
    {
        var rules = Rules(Card(253, "SummonerID", SummonOf("NailSphereID")));

        Assert.Equal("SummonerID", CardOwnership.From(rules).Companions["NailSphereID"]);
    }
}
