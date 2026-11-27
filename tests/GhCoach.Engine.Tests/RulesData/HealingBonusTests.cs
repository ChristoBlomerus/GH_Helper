using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Which ability cards leave a persistent bonus that heals. The game logs such a bonus firing as a heal with no card, so the stats need to
/// know from the rules which active cards can be behind one. Shapes are the ones in the real export: a song carries its heal under
/// <c>Song</c>, other persistent cards under <c>AddActiveBonus</c>; a card that only heals once, or whose bonus is something else, does not count.
/// </summary>
public sealed class HealingBonusTests
{
    private static AbilityCard Card(int id, string classId, string top, string bottom = "BMove:\n                Move: 3") =>
        AbilityCardParser.Parse(YamlReader.Parse(
            $"Parser: AbilityCard\nID: {id}\nCharacter: {classId}\nName: $Card{id}$\nLevel: 1\nInitiative: 10\nDiscard: [Discard, Lost]\nData:\n    Top:\n        Abilities:\n            {top}\n    Bottom:\n        Abilities:\n            {bottom}\n").Root);

    private const string SongTop =
        "TPlaySong:\n                PlaySong: 1\n                Song:\n                    Filter: Ally\n                    SongEffect:\n                        Abilities:\n                            THeal:\n                                Heal: 1\n                                Filter: Self\n                ActiveBonus:\n                    Duration: Persistent";

    private const string AuraTop =
        "TActive:\n                AddActiveBonus:\n                    Heal: 2\n                    Range: 1\n                    Filter: Ally\n                ActiveBonus:\n                    Duration: Persistent\n                    Behaviour: EndTurnAbility";

    private const string OneOffHealTop = "THeal:\n                Heal: 3\n                Range: 2";

    private const string OtherBonusTop =
        "TActive:\n                AddActiveBonus:\n                    Shield: 1\n                ActiveBonus:\n                    Duration: Persistent";

    private const string HealPlusBonusOfAnotherKindTop =
        "TActive:\n                Heal: 2\n                AddActiveBonus:\n                    Shield: 1\n                ActiveBonus:\n                    Duration: Persistent";

    [Fact]
    public void A_song_that_heals_is_a_healing_bonus() =>
        Assert.True(HealingBonus.Has(Card(360, "BardID", SongTop)));

    [Fact]
    public void A_persistent_bonus_that_heals_allies_is_a_healing_bonus() =>
        Assert.True(HealingBonus.Has(Card(230, "QuarterID", AuraTop)));

    [Fact]
    public void A_bonus_on_the_other_half_counts_for_the_card() =>
        Assert.True(HealingBonus.Has(Card(1, "AxeID", OneOffHealTop, AuraTop.Replace("TActive", "BActive", StringComparison.Ordinal))));

    [Fact]
    public void A_heal_that_happens_once_is_not_a_bonus() =>
        Assert.False(HealingBonus.Has(Card(2, "AxeID", OneOffHealTop)));

    [Fact]
    public void A_persistent_bonus_of_another_kind_is_not_a_healing_bonus() =>
        Assert.False(HealingBonus.Has(Card(3, "AxeID", OtherBonusTop)));

    [Fact]
    public void An_immediate_heal_next_to_a_bonus_of_another_kind_is_not_a_healing_bonus() =>
        Assert.False(HealingBonus.Has(Card(4, "AxeID", HealPlusBonusOfAnotherKindTop)));

    [Fact]
    public void Ownership_lists_the_cards_with_a_healing_bonus()
    {
        var song = Card(360, "BardID", SongTop);
        var plain = Card(2, "AxeID", OneOffHealTop);
        var rules = new RulesDatabase(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[] { song, plain }.ToImmutableDictionary(card => card.Id),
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

        var cards = CardOwnership.From(rules);

        Assert.Equal([360], cards.HealingBonusCards);
    }
}
