using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>
/// Pace with a card that brings lost cards back (docs/phase-4-play-plan.md §4m M4): the figure under the turns is there when such a card is
/// in hand, among this round's cards or in the discard pile, and there is something to bring back, and it is higher than the plain one.
/// </summary>
public sealed class PaceRecoveryBuilderTests
{
    private const int Ether = 63;
    private const int Twin = 82;
    private const int Plain = 7;

    private static YMapping Map(string key, YNode value) => new([KeyValuePair.Create<string, YNode>(key, value)]);

    /// <summary>A half whose one ability recovers <paramref name="amount"/> lost cards: the shape of Reviving Ether's top ("All") and Twin Restoration's.</summary>
    private static CardHalf Recovering(string amount) => new([], 0, [], Map("Abilities", Map("TRecover", Map("RecoverLostCards", new YScalar(amount)))));

    private static AbilityCard Card(int id, string key, CardHalf top, CardPile topPile, CardPile bottomPile = CardPile.Discard) =>
        new(id, "SpellweaverID", key, "1", 40, topPile, bottomPile, top, CardHalf.Empty);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add("SpellweaverID", new CharacterClass("SpellweaverID", "$Spell$", 10, [], null)),
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty
                .Add(Ether, Card(Ether, "RevivingEther", Recovering("All"), CardPile.PermanentlyLost))
                .Add(Twin, Card(Twin, "TwinRestoration", Recovering("2"), CardPile.PermanentlyLost))
                .Add(Plain, Card(Plain, "Plain", CardHalf.Empty, CardPile.Discard)),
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
            Text: LocalizationTable.Empty.With([KeyValuePair.Create("Spell", "Spellweaver"), KeyValuePair.Create("RevivingEther", "Reviving Ether"), KeyValuePair.Create("TwinRestoration", "Twin Restoration")]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static string Cards(params int[] ids) => string.Join(",", ids);

    private static string Listed(int[] hand, int[] round, int[] discard, int[] lost, bool longResting = false) =>
        $"{{\"class\":\"SpellweaverID\",\"health\":8,\"maxHealth\":10,\"longResting\":{(longResting ? "true" : "false")},\"hand\":[{Cards(hand)}],\"round\":[{Cards(round)}],\"modifierDeck\":{{\"available\":{{}},\"discarded\":{{}}}},\"discard\":[{Cards(discard)}],\"lost\":[{Cards(lost)}],\"active\":[],\"activeLost\":[]}}";

    private static string Hidden(int hand, int[] discard, int[] lost) =>
        $"{{\"class\":\"SpellweaverID\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"handCount\":{hand},\"roundCount\":0,\"modifierDeckCount\":9,\"discard\":[{Cards(discard)}],\"lost\":[{Cards(lost)}]}}";

    private static PaceRow Row(string player)
    {
        var segmenter = new ScenarioSegmenter();
        var live = $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"Action\",\"round\":3,\"players\":[{player}],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}";
        foreach (var entry in JournalReader.Read([live]).Events)
            segmenter.Add(entry);
        return OverlayStateBuilder.Build(segmenter.Current!, Rules(), RulesState.Loaded).Tiles.Pace.Rows.Single();
    }

    private static readonly CardRecovery RevivingEther = new(RecoveryCards.AllLost, CardPile.PermanentlyLost, CardPile.Discard);

    [Fact]
    public void Shows_the_turns_with_the_card_when_it_is_in_hand_and_cards_are_lost()
    {
        var row = Row(Listed(hand: [Ether, 11, 12, 13, 14], round: [], discard: [21, 22], lost: [31, 32, 33]));

        Assert.Equal(StaminaMath.TurnsLeft(5, 2), row.TurnsLeft);
        Assert.Equal(new PaceRecovery("Reviving Ether", StaminaRecovery.TurnsWithRecovery(5, 2, 3, RecoveryCardAt.InHand, RevivingEther)), row.Recovery);
        Assert.True(row.Recovery!.Turns > row.TurnsLeft);
    }

    [Fact]
    public void Takes_the_card_among_this_rounds_cards_as_played_for_its_recovery()
    {
        var row = Row(Listed(hand: [11, 12, 13, 14], round: [Ether, 15], discard: [21, 22], lost: [31, 32, 33]));

        // This round's cards count as discarded (4 hand, 4 discard).
        Assert.Equal(StaminaRecovery.TurnsWithRecovery(4, 4, 3, RecoveryCardAt.ThisRound, RevivingEther), row.Recovery?.Turns);
    }

    [Fact]
    public void Takes_the_card_in_the_discard_pile_as_coming_back_with_a_long_rest()
    {
        var row = Row(Listed(hand: [11], round: [], discard: [Ether, 21, 22], lost: [31, 32]));

        Assert.Equal(StaminaRecovery.TurnsWithRecovery(1, 3, 2, RecoveryCardAt.InDiscard, RevivingEther), row.Recovery?.Turns);
    }

    [Fact]
    public void Shows_nothing_when_the_card_is_lost_or_there_is_none()
    {
        // The card is in the lost pile, where it is lost for good: nothing else in hand brings cards back.
        Assert.Null(Row(Listed(hand: [11, 12, 13, 14], round: [], discard: [21, 22], lost: [Ether, 31, 32])).Recovery);
        Assert.Null(Row(Listed(hand: [11, 12, 13, 14], round: [], discard: [21, 22], lost: [31, 32])).Recovery);
    }

    [Fact]
    public void Shows_nothing_when_no_card_can_come_back()
    {
        // The only lost card is one that goes there for good: Reviving Ether itself, so Twin Restoration has nothing to bring back.
        Assert.Null(Row(Listed(hand: [Twin, 11, 12], round: [], discard: [21, 22], lost: [Ether])).Recovery);
        Assert.Null(Row(Listed(hand: [Ether, 11, 12], round: [], discard: [21, 22], lost: [])).Recovery);
    }

    [Fact]
    public void Shows_nothing_for_a_character_whose_cards_are_hidden()
    {
        // The hand isn't listed, so the card might be in it, or not; the discard pile and the lost pile are listed but hold no such card.
        Assert.Null(Row(Hidden(hand: 5, discard: [21, 22], lost: [31, 32, 33])).Recovery);
    }

    [Fact]
    public void Still_finds_the_card_in_a_hidden_characters_discard_pile()
    {
        var row = Row(Hidden(hand: 1, discard: [Ether, 21, 22], lost: [31, 32]));

        Assert.Equal(StaminaRecovery.TurnsWithRecovery(1, 3, 2, RecoveryCardAt.InDiscard, RevivingEther), row.Recovery?.Turns);
    }

    [Fact]
    public void Gives_the_best_of_two_cards_and_names_it()
    {
        // Twin Restoration brings two back; Reviving Ether brings every lost card back, which is more with five lost.
        var row = Row(Listed(hand: [Ether, Twin, 11, 12], round: [], discard: [21, 22], lost: [31, 32, 33, 34, 35]));

        Assert.Equal("Reviving Ether", row.Recovery?.Card);
    }

    [Fact]
    public void Shows_nothing_when_it_would_add_no_turn()
    {
        // Two cards in hand (the card and one more) and one lost: playing it for the recovery changes nothing about how long the cards last.
        var row = Row(Listed(hand: [Ether, 11], round: [], discard: [], lost: [31]));

        Assert.Equal(1, row.TurnsLeft);
        Assert.Null(row.Recovery);
    }
}
