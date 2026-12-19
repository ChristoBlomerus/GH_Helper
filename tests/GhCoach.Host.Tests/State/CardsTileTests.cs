using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The Cards tile (docs/phase-3-plan.md, P3-M2): every card a character holds, each half priced.</summary>
public sealed class CardsTileTests
{
    private const string Select = "SelectAbilityCardsOrLongRest";

    /// <summary>Card 1: attack 2 (discarded) or move 3 (lost). Card 2: heal 3 or shield 1, both discarded.</summary>
    private const string StrikeYaml = "Parser: AbilityCard\nName: $Strike$\nCharacter: AxeID\nID: 1\nLevel: 1\nInitiative: 20\nDiscard: [Discard,Lost]\nData:\n    Top:\n        Abilities:\n            TAttack:\n                Attack: 2\n    Bottom:\n        Abilities:\n            BMove:\n                Move: 3\n";

    private const string MendYaml = "Parser: AbilityCard\nName: $Mend$\nCharacter: AxeID\nID: 2\nLevel: 1\nInitiative: 75\nDiscard: [Discard,Discard]\nData:\n    Top:\n        Abilities:\n            THeal:\n                Heal: 3\n    Bottom:\n        Abilities:\n            BShield:\n                Shield: 1\n";

    /// <summary>A deck of one +0 and one +2, so an attack of 2 averages 3.</summary>
    private const string KnownDeck = "{\"available\":{\"P0\":1,\"P2\":1},\"discarded\":{}}";

    private const string EmptyDeck = "{\"available\":{},\"discarded\":{}}";

    private static string Player(string hand, string round = "", string discard = "", string deck = KnownDeck, string lost = "", string active = "") =>
        $"{{\"class\":\"AxeID\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"hand\":[{hand}],\"round\":[{round}],\"modifierDeck\":{deck},\"discard\":[{discard}],\"active\":[{active}],\"lost\":[{lost}]}}";

    private const string HiddenPlayer =
        "{\"class\":\"AxeID\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"handCount\":8,\"roundCount\":0,\"modifierDeckCount\":20,\"discard\":[],\"lost\":[]}";

    private static string Live(string player) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{Select}\",\"round\":2,\"players\":[{player}],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}";

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static AttackModifierCard Modifier(string name, int value) =>
        new(name, new ModifierMath(ModifierOperation.Add, value), Shuffle: false, Rolling: false, IsBless: false, IsCurse: false, AddTarget: false, YMapping.Empty);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty.Add("AxeID", new CharacterClass("AxeID", "$AxeName$", 10, [], null)),
            AbilityCards: new[] { StrikeYaml, MendYaml }.Select(yaml => AbilityCardParser.Parse(YamlReader.Parse(yaml).Root)).ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: new[] { Modifier("P0", 0), Modifier("P2", 2) }.ToImmutableDictionary(card => card.Name),
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty.With([KeyValuePair.Create("AxeName", "Axe Thrower"), KeyValuePair.Create("Strike", "Strike")]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static CardsTile Cards(ScenarioSegment segment, bool withRules = true) =>
        OverlayStateBuilder.Build(segment, withRules ? Rules() : null, withRules ? RulesState.Loaded : RulesState.Loading).Tiles.Cards;

    [Fact]
    public void The_cards_tile_waits_for_the_first_live_line()
    {
        var cards = Cards(Segment($"{{\"v\":1,\"kind\":\"phase\",\"phase\":\"{Select}\",\"round\":1}}"));

        Assert.Equal(("no-live", 0), (cards.Availability, cards.Characters.Length));
    }

    [Fact]
    public void The_cards_tile_waits_for_the_rules_data()
    {
        var cards = Cards(Segment(Live(Player("1,2"))), withRules: false);

        Assert.Equal(("loading", 0), (cards.Availability, cards.Characters.Length));
    }

    [Fact]
    public void Each_card_in_hand_is_priced_with_the_characters_own_modifier_deck()
    {
        var character = Assert.Single(Cards(Segment(Live(Player("1,2", discard: "7,8,9")))).Characters);

        // The discarded ids 7, 8 and 9 are not in this rules data, so they are counted and not shown (they still count for what a lost card costs).
        Assert.Equal(("AxeID", "Axe Thrower", false, true, 3), (character.Id, character.Name, character.Hidden, character.DeckKnown, character.UnknownCards));
        Assert.Equal([1, 2], character.Cards.Select(card => card.Id));
        var strike = character.Cards[0];
        Assert.Equal(("Strike", 20, false), (strike.Name, strike.Initiative, strike.InRound));
        Assert.Equal((3.0, "discard", 0), (strike.Top.Damage, strike.Top.Pile, strike.Top.LostTurns));
        // Losing a card with 2 in hand and 3 discarded takes away floor((2+3-1)/2) = 2 turns, as on the Pace tile.
        Assert.Equal((3, "lost", 2), (strike.Bottom.Move, strike.Bottom.Pile, strike.Bottom.LostTurns));
        var mend = character.Cards[1];
        Assert.Equal((3.0, 1.0), (mend.Top.Heal, mend.Bottom.Shield));
    }

    [Fact]
    public void A_card_without_a_name_in_the_rules_text_is_called_by_its_id()
    {
        var mend = Cards(Segment(Live(Player("2")))).Characters.Single().Cards.Single();

        Assert.Equal("Card 2", mend.Name);
    }

    [Fact]
    public void This_rounds_cards_come_first_and_are_marked()
    {
        var character = Cards(Segment(Live(Player(hand: "1", round: "2")))).Characters.Single();

        Assert.Equal([(2, true), (1, false)], character.Cards.Select(card => (card.Id, card.InRound)));
    }

    [Fact]
    public void Every_pile_is_listed_with_its_name_this_round_first_then_the_hand_the_discard_the_board_and_the_lost()
    {
        var character = Cards(Segment(Live(Player(hand: "2", round: "1", discard: "1,2", active: "2", lost: "1")))).Characters.Single();

        // The same two cards can be told apart by the pile they are in; each pile is in card ID order.
        Assert.Equal(
            [(1, "round", true), (2, "hand", false), (1, "discard", false), (2, "discard", false), (2, "board", false), (1, "lost", false)],
            character.Cards.Select(card => (card.Id, card.Pile, card.InRound)));
    }

    [Fact]
    public void A_discarded_card_is_priced_like_one_in_hand_and_says_where_it_is()
    {
        var character = Cards(Segment(Live(Player(hand: "2", discard: "1")))).Characters.Single();

        var strike = character.Cards.Single(card => card.Id == 1);
        Assert.Equal(("discard", 3.0), (strike.Pile, strike.Top.Damage));
    }

    [Fact]
    public void Without_a_known_deck_an_attack_is_worth_its_printed_number()
    {
        var character = Cards(Segment(Live(Player("1", deck: EmptyDeck)))).Characters.Single();

        Assert.False(character.DeckKnown);
        Assert.Equal(2.0, character.Cards.Single().Top.Damage);
    }

    [Fact]
    public void Cards_the_rules_do_not_have_are_counted_not_shown()
    {
        var character = Cards(Segment(Live(Player("1,40,41")))).Characters.Single();

        Assert.Equal([1], character.Cards.Select(card => card.Id));
        Assert.Equal(2, character.UnknownCards);
    }

    [Fact]
    public void A_character_whose_cards_are_hidden_says_so_and_lists_none()
    {
        var character = Cards(Segment(Live(HiddenPlayer))).Characters.Single();

        Assert.Equal((true, 0), (character.Hidden, character.Cards.Length));
    }

    [Fact]
    public void Effects_with_no_price_are_named_on_their_half()
    {
        var stun = StrikeYaml.Replace("Attack: 2", "Stun: 1", StringComparison.Ordinal);
        var rules = Rules() with { AbilityCards = Rules().AbilityCards.SetItem(1, AbilityCardParser.Parse(YamlReader.Parse(stun).Root)) };

        var top = OverlayStateBuilder.Build(Segment(Live(Player("1"))), rules, RulesState.Loaded).Tiles.Cards.Characters.Single().Cards.Single().Top;

        Assert.Equal(["Stun"], top.Unpriced);
    }
}
