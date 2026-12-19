using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>The long and the short rest, ranked beside the pairs of a card choice (docs/phase-3-completion-plan.md §3r).</summary>
public sealed class RestOptionTests
{
    private const int Strike = 11;
    private const int Step = 12;
    private const int Bump = 13;
    private const int Idle = 14;
    private const int Wait = 15;
    private const int Pause = 16;
    private const int Rest = 17;
    private const int Halt = 18;
    private const int Shield = 7;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private const string Ooze = "{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}";

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, "KnightID", $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Attack 3 on top: enough to kill the ooze, which has 3 health, where the default attack of 2 any card may play is not.</summary>
    private static readonly AbilityCard StrikeCard = Card(Strike, 30, Half("Attack", 3), Half("Move", 1));

    private static readonly AbilityCard StepCard = Card(Step, 40, Half("Attack", 1), Half("Move", 2));

    private static readonly AbilityCard BumpCard = Card(Bump, 50, Half("Attack", 1), Half("Move", 1));

    private static readonly AbilityCard IdleCard = Card(Idle, 60, Half("Move", 1), Half("Move", 1));

    private static readonly AbilityCard WaitCard = Card(Wait, 70, Half("Move", 1), Half("Move", 1));

    private static readonly AbilityCard PauseCard = Card(Pause, 75, Half("Move", 1), Half("Move", 1));

    private static readonly AbilityCard RestCard = Card(Rest, 80, Half("Move", 1), Half("Move", 1));

    private static readonly AbilityCard HaltCard = Card(Halt, 85, Half("Move", 1), Half("Move", 1));

    private static readonly ItemCard TowerShield = CatalogueParser.ParseItem(YamlReader.Parse(
        "ID: 7\nStringID: TowerShieldID\nName: n\nArt: Tower Shield\nUsage: Spent\nTrigger: OnAttacked\n"
        + "Data:\n  ShieldValue: 2\n  CompareAbility:\n    AbilityType: Attack").Root);

    private static readonly RulesDatabase Rules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty,
        AbilityCards: new[] { StrikeCard, StepCard, BumpCard, IdleCard, WaitCard, PauseCard, RestCard, HaltCard }.ToImmutableDictionary(card => card.Id),
        SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
        Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
        ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
        Perks: ImmutableDictionary<string, Perk>.Empty,
        Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
        MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
        Summons: ImmutableDictionary<string, HeroSummon>.Empty,
        Items: ImmutableDictionary<string, ItemCard>.Empty.Add("TowerShieldID", TowerShield),
        Difficulties: [],
        Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
        Text: LocalizationTable.Empty,
        Diagnostics: new ImportDiagnostics(0, []));

    private sealed record Knight(string Hand, string Discard)
    {
        public int Health { get; init; } = 8;

        public string Conditions { get; init; } = "[]";

        public string Items { get; init; } = "[]";

        public bool ShortRested { get; init; }
    }

    private static string Live(string phase, Knight knight, string monsters) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'KnightID','health':{knight.Health},'maxHealth':8,'tile':[0,0],"
            + $"'conditions':{knight.Conditions},'longResting':false,'hand':{knight.Hand},'round':[],'modifierDeck':{{'available':{{}},'discarded':{{}}}},'discard':{knight.Discard},'items':{knight.Items},"
            + $"'shortRested':{(knight.ShortRested ? "true" : "false")}}}],'heroSummons':[],'monsters':[{monsters}]}}");

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static SelectionAdvice Advise(Knight knight, string monsters = "", RulesDatabase? rules = null)
    {
        var history = JournalReader.Read([Corridor, Live("SelectAbilityCardsOrLongRest", knight, monsters), Live("MonsterClassesSelectAbilityCards", knight, monsters)]).Events;
        return CardSelectionAdvisor.For(Assert.Single(RecordedSelections.Of(history)), "KnightID", rules ?? Rules, history, NoReply);
    }

    private static RestOption LongRest(SelectionAdvice advice) => Assert.Single(advice.Ranked.Rests, rest => rest.Kind == RestKind.Long);

    [Fact]
    public void A_long_rest_ranks_above_a_pair_that_does_nothing()
    {
        // Six discards: the cards last past the rounds the scenario needs whether the two in hand are played first or not.
        var advice = Advise(new Knight("[14,15]", "[11,12,13,16,17,18]") { Health = 6, Conditions = "['Wound']" });

        var rest = LongRest(advice);
        Assert.Equal((2.0, true), (rest.Heals, rest.CuresWound));
        Assert.Equal(2.0, rest.Best.Healing);
        Assert.True(rest.Score > advice.Ranked.Pairs[0].Score);
        Assert.Equal(RestOption.LongRestInitiative, rest.Initiative);
        Assert.Empty(rest.Best.Halves);
    }

    [Fact]
    public void A_long_rest_ranks_below_an_attack_that_kills()
    {
        var advice = Advise(new Knight("[11,12]", "[13,14]"), Ooze);

        Assert.True(advice.Ranked.Pairs[0].Score > LongRest(advice).Score);
    }

    [Fact]
    public void A_spent_item_a_long_rest_brings_back_adds_to_its_score()
    {
        var without = LongRest(Advise(new Knight("[11,12]", "[13,14]")));
        var with = LongRest(Advise(new Knight("[11,12]", "[13,14]") { Items = $"[[{Shield},'Spent']]" }));

        Assert.Equal(["Tower Shield"], with.Refreshes);
        Assert.Empty(without.Refreshes);
        Assert.True(with.Score > without.Score);
        Assert.Equal(with.Score - without.Score, with.Best.NextRound - without.Best.NextRound, 6);
    }

    [Fact]
    public void A_long_rest_loses_the_discarded_card_worth_least()
    {
        // Strike hits for 3; Step and Bump hit for 1, and Bump moves less, so it is the one to lose.
        var rest = LongRest(Advise(new Knight("[14,15]", "[11,12,13]")));

        Assert.Equal(Bump, rest.Loses?.Id);
    }

    [Fact]
    public void A_long_rest_keeps_a_card_whose_worth_has_no_price()
    {
        // A summon has no price of its own, which must not make its card the one worth least.
        var summon = Card(Pause, 75, Half("Summon", 0), Half("Move", 1));
        var rules = Rules with { AbilityCards = Rules.AbilityCards.SetItem(Pause, summon) };

        var rest = LongRest(Advise(new Knight("[14,15]", "[16,13]"), rules: rules));

        Assert.Equal(Bump, rest.Loses?.Id);
    }

    [Fact]
    public void A_rest_needs_two_discarded_cards()
    {
        var advice = Advise(new Knight("[11,12]", "[13]"), Ooze);

        Assert.Empty(advice.Ranked.Rests);
    }

    [Fact]
    public void A_long_rest_that_throws_away_turns_is_charged_for_them()
    {
        var rest = LongRest(Advise(new Knight("[14,15]", "[11,12]")));

        // Two cards in hand are one turn that could be played before resting.
        Assert.Equal(1, rest.StaminaTurns);
    }

    [Fact]
    public void A_best_pair_in_the_hand_offers_no_short_rest()
    {
        var advice = Advise(new Knight("[11,12]", "[14,15]"), Ooze);

        Assert.DoesNotContain(advice.Ranked.Rests, rest => rest.Kind == RestKind.Short);
    }

    [Fact]
    public void A_better_pair_through_the_discard_is_offered_as_a_short_rest_with_its_loss()
    {
        var advice = Advise(new Knight("[12,13]", "[11,14]"), Ooze);

        var rest = Assert.Single(advice.Ranked.Rests, option => option.Kind == RestKind.Short);
        var pair = Assert.IsType<CardPair>(rest.Pair);
        Assert.Contains(Strike, new[] { pair.First.Id, pair.Second.Id });
        Assert.Equal([Strike], rest.AtRisk.Select(card => card.Id));
        Assert.Equal(2, rest.DiscardSize);
        // One chance in two that Strike is the card lost, which the redraw's 1 damage limits, and the rounds resting now takes.
        var stamina = rest.Best.StaminaCost - pair.Best.StaminaCost;
        Assert.Equal(0.5 + stamina, pair.Score - rest.Score, 6);
        Assert.True(stamina >= 0);
    }

    [Fact]
    public void There_is_no_short_rest_after_one_this_round()
    {
        var advice = Advise(new Knight("[12,13]", "[11,14]") { ShortRested = true }, Ooze);

        Assert.Equal([RestKind.Long], advice.Ranked.Rests.Select(rest => rest.Kind));
    }

    [Fact]
    public void A_hand_of_one_card_is_advised_its_rests()
    {
        var advice = Advise(new Knight("[12]", "[11,13,14]"), Ooze);

        Assert.Null(advice.Unavailable);
        Assert.Empty(advice.Ranked.Pairs);
        Assert.Equal([RestKind.Long, RestKind.Short], advice.Ranked.Rests.Select(rest => rest.Kind).Order());
        // Resting is forced, so the long rest takes no turn away.
        Assert.Equal(0, LongRest(advice).StaminaTurns);
    }

    private static ImmutableArray<LivePlay> Asked(Knight knight, string monsters = "")
    {
        var events = JournalReader.Read([Corridor, Live("SelectAbilityCardsOrLongRest", knight, monsters)]).Events;
        return Assert.Single(LiveAdvisor.Ask(events, Rules, TimeSpan.FromSeconds(5), NoReply).Characters).Plays;
    }

    [Fact]
    public void The_live_answer_ranks_a_long_rest_with_the_pairs_and_says_what_it_does()
    {
        var plays = Asked(new Knight("[14,15]", "[11,12,13,16,17,18]") { Health = 6, Conditions = "['Wound']" });

        var rest = plays[0];
        Assert.Equal("Long rest", rest.Title);
        Assert.Equal("Long rest: every monster acts first; heals 2, takes off the Wound, loses Card 16 (least useful now).", rest.Steps[0]);
        Assert.Equal(2.0, rest.Healing);
        Assert.Equal(1, rest.StaminaTurns);
    }

    [Fact]
    public void A_long_rest_play_says_it_is_long_and_has_no_halves_and_no_lead()
    {
        var plays = Asked(new Knight("[14,15]", "[11,12,13,16,17,18]") { Health = 6, Conditions = "['Wound']" });

        var rest = plays[0];
        Assert.Equal("long", rest.Rest);
        Assert.Empty(rest.Cards);
        Assert.Null(rest.Lead);
    }

    [Fact]
    public void A_short_rest_play_says_it_is_short_and_carries_the_halves_and_lead_of_the_pair_after_it()
    {
        var plays = Asked(new Knight("[12,13]", "[11,14]"), Ooze);

        var rest = Assert.Single(plays, play => play.Title.StartsWith("Short rest, then ", StringComparison.Ordinal));
        Assert.Equal("short", rest.Rest);
        Assert.Equal([1, 2], rest.Cards.Select(card => card.Order));
        Assert.NotNull(rest.Lead);
        Assert.Contains(rest.Lead.CardId, rest.Cards.Select(card => card.CardId));
        Assert.All(plays.Where(play => play.Rest is null), play => Assert.NotEmpty(play.Cards));
    }

    [Fact]
    public void The_live_answer_opens_a_short_rest_with_the_chance_of_losing_the_card_it_needs()
    {
        var plays = Asked(new Knight("[12,13]", "[11,14]"), Ooze);

        var rest = Assert.Single(plays, play => play.Title.StartsWith("Short rest, then ", StringComparison.Ordinal));
        Assert.Equal("Short rest first: 1 in 2 that Card 11 is the card lost (take 1 damage to redraw).", rest.Steps[0]);
        Assert.True(rest.Steps.Length > 1);
    }

    [Fact]
    public void A_character_with_one_card_in_hand_is_asked_about_its_rests()
    {
        var plays = Asked(new Knight("[12]", "[11,13,14]"), Ooze);

        Assert.Contains(plays, play => play.Title == "Long rest");
    }
}
