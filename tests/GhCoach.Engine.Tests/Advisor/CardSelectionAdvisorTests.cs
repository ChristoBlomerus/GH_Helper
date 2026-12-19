using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Advising on a card selection the journal recorded: the hand the selection line lists, the board of the map line, the modifier deck, and
/// the monsters' decks from before the selection (docs/phase-3-plan.md, P3-M5).
/// </summary>
public sealed class CardSelectionAdvisorTests
{
    private const int Strike = 11;
    private const int Step = 12;
    private const int Bump = 13;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase, string hand, string round = "[]", string player = "KnightID") =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'{player}','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],"
            + $"'longResting':false,'hand':{hand},'round':{round}}}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}]}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Attack 3 on top: enough to kill the ooze, which has 3 health, where the default attack of 2 any card may play is not.</summary>
    private static readonly AbilityCard StrikeCard = Card(Strike, 30, Half("Attack", 3), Half("Move", 1));

    private static readonly AbilityCard StepCard = Card(Step, 40, Half("Attack", 1), Half("Move", 2));

    private static readonly AbilityCard BumpCard = Card(Bump, 50, Half("Attack", 1), Half("Move", 1));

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

    private static string[] Journal(string hand = "[11,12,13]") =>
        [Corridor, Live("SelectAbilityCardsOrLongRest", hand), Live("MonsterClassesSelectAbilityCards", "[13]", "[11,12]")];

    private static IReadOnlyList<JournalEvent> History(params string[] lines) => JournalReader.Read(lines).Events;

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static SelectionAdvice Advise(string[] lines, RulesDatabase rules, string classId = "KnightID")
    {
        var history = History(lines);
        return CardSelectionAdvisor.For(Assert.Single(RecordedSelections.Of(history)), classId, rules, history, NoReply);
    }

    [Fact]
    public void A_character_is_advised_from_the_hand_the_selection_line_lists()
    {
        var advice = Advise(Journal(), Rules(StrikeCard, StepCard, BumpCard));

        Assert.Null(advice.Unavailable);
        Assert.Equal([Strike, Step, Bump], advice.Hand.Select(card => card.Id));
        Assert.Equal(3, advice.Ranked.Possible);
        Assert.True(advice.Ranked.Complete);
        // The Strike card kills the ooze (damage 3); without it the best a pair does is the default attack of 2.
        var best = advice.Ranked.Pairs[0];
        Assert.Contains(Strike, new[] { best.First.Id, best.Second.Id });
        var without = advice.Ranked.Pairs.Last();
        Assert.DoesNotContain(Strike, new[] { without.First.Id, without.Second.Id });
        Assert.True(advice.Ranked.Pairs[0].Score > without.Score);
    }

    [Fact]
    public void A_hand_the_line_does_not_list_is_not_advised_and_it_says_why()
    {
        var advice = Advise(Journal(hand: "[]"), Rules(StrikeCard, StepCard, BumpCard));

        Assert.Empty(advice.Ranked.Pairs);
        Assert.Contains("hand", advice.Unavailable);
    }

    [Fact]
    public void A_card_the_rules_do_not_have_leaves_out_its_pairs_and_is_named_in_the_note()
    {
        var advice = Advise(Journal(), Rules(StrikeCard, StepCard));

        // The other cards are still advised (docs/phase-4-plan.md §4d D7); the card the rules lack is only left out of the pairs.
        Assert.Null(advice.Unavailable);
        var pair = Assert.Single(advice.Ranked.Pairs);
        Assert.Equal([Strike, Step], new[] { pair.First.Id, pair.Second.Id }.Order());
        Assert.Contains($"Card {Bump} is not in the rules", advice.Note);
    }

    [Fact]
    public void A_hand_with_too_few_known_cards_to_make_a_pair_names_the_card_the_rules_lack()
    {
        var advice = Advise(Journal(hand: "[11,13]"), Rules(StrikeCard));

        Assert.Empty(advice.Ranked.Pairs);
        Assert.Contains($"card {Bump}", advice.Unavailable);
    }

    [Fact]
    public void Without_a_map_line_there_is_no_advice_and_it_says_why()
    {
        var advice = Advise([Live("SelectAbilityCardsOrLongRest", "[11,12,13]"), Live("MonsterClassesSelectAbilityCards", "[13]", "[11,12]")], Rules(StrikeCard, StepCard, BumpCard));

        Assert.Empty(advice.Ranked.Pairs);
        Assert.Contains("map", advice.Unavailable);
    }

    [Fact]
    public void A_character_who_is_not_on_the_board_is_not_advised()
    {
        var advice = Advise(Journal(), Rules(StrikeCard, StepCard, BumpCard), classId: "GhostID");

        Assert.Empty(advice.Ranked.Pairs);
        Assert.Contains("GhostID", advice.Unavailable);
    }
}
