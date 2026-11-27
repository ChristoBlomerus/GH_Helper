using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Summons;

/// <summary>
/// Both advisors weigh your cards after what another character's summon may do first (docs/phase-3-plan.md §3j, A7): at a card choice by
/// the share of its owner's hand below each pair's lead, and in a turn by whether its owner acts before you.
/// </summary>
public sealed class OtherSummonsAdviceTests
{
    private const string Knight = "KnightID";
    private const string Beast = "BeastID";
    private const string Wolf = "WolfID";

    private const int Strike = 11; // initiative 30, attack 3 on top
    private const int Step = 12; // 40
    private const int Bump = 13; // 50
    private const int Howl = 21; // the other's, 35; it makes the wolf
    private const int Prowl = 22; // 45

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Character(string classId, int x, string hand, string round) =>
        $"{{'class':'{classId}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'hand':{hand},'round':{round}}}";

    /// <summary>The ooze, on 3 health, is next to the knight on 0 and to the other character's wolf on 2, whose attack 3 kills it.</summary>
    private static string Live(string phase, string knight, string beast) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{knight},{beast}],"
            + $"'heroSummons':[{{'class':'{Wolf}','health':8,'maxHealth':8,'tile':[2,0],'conditions':[]}}],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}]}");

    private static CardHalf Half(string type, int amount, string raw = "{}") =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], raw == "{}" ? YMapping.Empty : (YMapping)YamlReader.Parse(raw).Root);

    private static AbilityCard Card(int id, string classId, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, classId, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[]
            {
                Card(Strike, Knight, 30, Half("Attack", 3), Half("Move", 1)),
                Card(Step, Knight, 40, Half("Attack", 1), Half("Move", 2)),
                Card(Bump, Knight, 50, Half("Attack", 1), Half("Move", 1)),
                Card(Howl, Beast, 35, Half("Attack", 1, $"Summon: {Wolf}"), Half("Move", 1)),
                Card(Prowl, Beast, 45, Half("Attack", 1), Half("Move", 1)),
            }.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add(Wolf, CatalogueParser.ParseHeroSummon(Samples.Root($"""
                Parser: HeroSummon
                ID: {Wolf}
                LocKey: $Wolf$
                Model: Wolf
                Health: 8
                Move: 2
                Attack: 3
                Range: 1
                """))),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    [Fact]
    public void At_a_card_choice_a_pair_that_leads_late_counts_what_the_others_summon_may_take_first()
    {
        var history = JournalReader.Read(
        [
            Corridor,
            Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
            Live("MonsterClassesSelectAbilityCards", Character(Knight, 0, "[13]", "[11,12]"), Character(Beast, 7, "[]", "[21,22]")),
        ]).Events;
        var selection = Assert.Single(RecordedSelections.Of(history));

        var advice = CardSelectionAdvisor.For(selection, Knight, Rules(), history, NoReply, TimeSpan.MaxValue);

        double ScoreOf(int first, int second) => advice.Ranked.Pairs.Single(pair => pair.First.Id == first && pair.Second.Id == second).Score;
        Assert.Equal(3.0, ScoreOf(Strike, Step), precision: 9); // leads at 30: none of the other's cards is below it
        Assert.Equal(1.0, ScoreOf(Step, Bump), precision: 9); // leads at 40: half of them are, and the wolf surely kills
    }

    // ---- the monsters' reply, split by when each monster's cards come (docs/phase-3-plan.md §3i, items 11 to 12a) ----

    /// <summary>Each living ooze draws a card at <paramref name="initiative"/> that does <paramref name="damage"/> to <paramref name="whom"/>.</summary>
    private static Func<LiveBoard, MonsterReply> OozeCard(int initiative, string whom = Knight, double damage = 4) => board =>
    {
        var does = ImmutableDictionary<string, double>.Empty.Add(whom, damage);
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        return new MonsterReply(ImmutableDictionary<string, double>.Empty.Add(whom, damage * oozes.Count))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => does),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", [new CardPart(901, initiative, does)])),
        };
    };

    private static IReadOnlyList<JournalEvent> AtChoice() => JournalReader.Read(
    [
        Corridor,
        Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
        Live("MonsterClassesSelectAbilityCards", Character(Knight, 0, "[13]", "[11,12]"), Character(Beast, 7, "[]", "[21,22]")),
    ]).Events;

    private static CardPair PairOf(SelectionAdvice advice, int first, int second) =>
        advice.Ranked.Pairs.Single(pair => pair.First.Id == first && pair.Second.Id == second);

    [Theory]
    [InlineData(30, 4.0)] // both of the other's cards are above it: the monster does all it would
    [InlineData(35, 2.0)] // the other's 35 counts as before it: a player goes first on a tie
    [InlineData(40, 2.0)]
    [InlineData(50, 0.0)] // both come before it, and the wolf surely kills
    public void The_others_summon_takes_a_monster_out_of_the_reply_card_by_card_whatever_you_lead(int card, double expected)
    {
        var history = AtChoice();

        var advice = CardSelectionAdvisor.For(Assert.Single(RecordedSelections.Of(history)), Knight, Rules(), history, OozeCard(card), TimeSpan.MaxValue);

        var pair = PairOf(advice, Step, Bump); // neither can kill it
        Assert.Equal(expected, pair.Best.Exposure, precision: 9);
    }

    [Fact]
    public void Your_own_certain_kill_takes_the_whole_share_off_whether_or_not_theirs_might_get_there_first()
    {
        var history = AtChoice();

        var advice = CardSelectionAdvisor.For(Assert.Single(RecordedSelections.Of(history)), Knight, Rules(), history, OozeCard(40), TimeSpan.MaxValue);

        var pair = PairOf(advice, Strike, Step);
        Assert.Equal((Strike, 0.0, 0.0), (pair.Lead.Id, pair.TakenBefore, pair.Best.Exposure));
        Assert.Equal(3.0, pair.Score, precision: 9);
    }

    [Fact]
    public void With_every_lead_the_reply_for_a_board_you_dont_touch_adds_up_to_the_same()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeCard(40)));

        foreach (var lead in new[] { 30, 40, 41, 50 })
        {
            var start = starts(lead);
            Assert.Equal(2.0, start.TakenBefore + start.Reply(start.Start.Live).ToParty.Values.Sum(), precision: 9);
        }
    }

    [Fact]
    public void Leads_that_split_the_cards_and_the_others_cards_the_same_way_share_a_start()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeCard(60)));

        Assert.Same(starts(50), starts(55)); // both after the other's 35 and 45, and before the ooze's 60
        Assert.NotSame(starts(40), starts(50));
    }

    [Fact]
    public void What_comes_before_the_lead_comes_off_your_health_and_the_ooze_counts_as_having_acted()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeCard(20, damage: 3)));

        var start = starts(30);

        Assert.Equal(3.0, start.TakenBefore, precision: 9); // the wolf's owner leads after the ooze's 20, so the wolf can't stop it
        Assert.Contains("OozeID@1,0", start.Start.Acted);
        Assert.Equal(8 - 3, start.Start.Actor.Health);
    }

    [Theory]
    [InlineData(10, 0)] // 9 comes to the wolf, which has 8 health, before you: it does not act
    [InlineData(99, 1)]
    public void Your_summon_that_the_monsters_are_expected_to_kill_first_does_not_act(int card, int turns)
    {
        var history = AtChoice();

        var advice = CardSelectionAdvisor.For(Assert.Single(RecordedSelections.Of(history)), Beast, Rules(), history, OozeCard(card, Wolf, 9), TimeSpan.MaxValue);

        Assert.All(advice.Ranked.Pairs, pair => Assert.Equal(turns, pair.Best.Opening.Length));
    }

    /// <summary>Each living ooze draws one of two cards, at 10 or 90, either of which does <paramref name="damage"/> to the wolf.</summary>
    private static Func<LiveBoard, MonsterReply> TwoOozeCardsOnTheWolf(double damage) => board =>
    {
        var does = ImmutableDictionary<string, double>.Empty.Add(Wolf, damage);
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        return new MonsterReply(ImmutableDictionary<string, double>.Empty.Add(Wolf, damage * oozes.Count))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => does),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", [new CardPart(901, 10, does), new CardPart(902, 90, does)])),
        };
    };

    [Theory]
    [InlineData(8.0, 4.0, 4.0)] // half comes before you and half after: the wolf loses all 8
    [InlineData(16.0, 8.0, 0.0)] // its 8 are gone before you, so nothing more can come to it
    [InlineData(18.0, 8.0, 0.0)]
    public void A_summon_the_damage_before_your_lead_takes_out_has_no_more_to_take_after_it(double perCard, double takenBefore, double after)
    {
        var choice = Choice(Beast, TwoOozeCardsOnTheWolf(perCard));
        var start = LeadStarts.AtChoice(choice)(50);

        // Asked on the choice's board: a wolf that lives to act kills the Ooze, which would leave nothing coming to either case.
        var left = SongPricing.Taken(
            Coming.Of(start.Reply(choice.Board), start.Start.Live), start.Start.Songs, start.Start, ImmutableDictionary<string, double>.Empty);

        Assert.Equal((takenBefore, after), (Math.Round(start.TakenBefore, 9), Math.Round(left, 9)));
    }

    /// <summary>The card choice of the corridor, as the advisor reads it for one character.</summary>
    private static CardChoice Choice(string classId, Func<LiveBoard, MonsterReply> reply)
    {
        var rules = Rules();
        var history = AtChoice();
        var selection = Assert.Single(RecordedSelections.Of(history));
        var actor = selection.Board.Figures.ToList().FindIndex(figure => figure.Role == FigureRole.Player && figure.ClassId == classId);
        return new CardChoice(
            selection.Map!, selection.Board, actor, rules, LiveState.From(selection.Line).Players, CommandRules.From(rules), [], [], selection.Round, reply, null, reply(selection.Board));
    }

    [Fact]
    public void The_answers_steps_start_with_your_summon_and_name_one_of_anothers_that_may_kill_first()
    {
        var answer = LiveAdvisor.Ask(
            JournalReader.Read(
            [
                Corridor,
                Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
            ]).Events,
            Rules(), TimeSpan.FromSeconds(30), NoReply);

        var theirs = answer.Characters.Single(character => character.ClassId == Beast);
        Assert.Equal("Your Wolf acts first: attacks the OozeID at (1,0), killing it.", theirs.Plays[0].Steps[0]);
        var knight = answer.Characters.Single(character => character.ClassId == Knight);
        Assert.Contains(
            knight.Plays.SelectMany(play => play.Steps),
            step => step.Contains("; the Wolf may kill it first (50%)", StringComparison.Ordinal));
    }

    [Fact]
    public void A_summon_that_acted_in_a_try_the_player_replayed_still_has_its_turn()
    {
        var selection = Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]"));
        var turns = Live("ActionSelection", Character(Knight, 0, "[11]", "[12,13]"), Character(Beast, 7, "[]", "[22,21]"));
        var wolfStarts = J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','ActorType':'HeroSummon','ActorClassID':'{Wolf}','CurrentPhaseActorGuid':'w1','Round':1}}}}");
        var history = JournalReader.Read([Corridor, selection, turns, wolfStarts, selection, turns]).Events;

        var answer = LiveAdvisor.Ask(history, Rules(), TimeSpan.FromSeconds(30), NoReply);

        var theirs = answer.Characters.Single(character => character.ClassId == Beast);
        Assert.Equal("Your Wolf acts first: attacks the OozeID at (1,0), killing it.", theirs.Plays[0].Steps[0]);
    }

    // ---- in a turn, the monsters' reply by whether the owner has acted by each card (docs/phase-3-plan.md §3i, items 12a and 13) ----

    /// <summary>The knight's turn, leading with its 40, with the other's round cards listed as given and any lines before it.</summary>
    private static IReadOnlyList<JournalEvent> InTheTurn(string theirRound, params string[] before) => JournalReader.Read(
    [
        Corridor,
        Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
        .. before,
        Live("ActionSelection", Character(Knight, 0, "[11]", "[12,13]"), Character(Beast, 7, "[]", theirRound)),
    ]).Events;

    private static double TakenInTheKnightsBestPlay(IReadOnlyList<JournalEvent> history, Func<LiveBoard, MonsterReply> reply) =>
        LiveAdvisor.Ask(history, Rules(), TimeSpan.FromSeconds(30), reply)
            .Characters.Single(character => character.ClassId == Knight)
            .Plays[0].DamageTaken;

    [Theory]
    [InlineData("[21,22]", 45, 0.0)] // it leads with 35, before the ooze's 45: the wolf surely kills first
    [InlineData("[22,21]", 41, 4.0)] // it leads with 45, after the ooze's 41
    [InlineData("[22,21]", 45, 0.0)] // equal: a player goes first on a tie
    [InlineData("[]", 99, 4.0)] // its cards are not shown, so it is not known to act before any card
    public void In_a_turn_the_others_summon_takes_a_monster_out_of_the_cards_its_owner_acts_by(string theirRound, int card, double taken)
    {
        Assert.Equal(taken, TakenInTheKnightsBestPlay(InTheTurn(theirRound), OozeCard(card)), precision: 9);
    }

    [Fact]
    public void In_a_turn_a_summon_that_has_had_its_turn_takes_nothing_out_of_the_reply()
    {
        var wolfStarts = J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','ActorType':'HeroSummon','ActorClassID':'{Wolf}','CurrentPhaseActorGuid':'w1','Round':1}}}}");

        var nextTurn = J("{'v':1,'kind':'event','data':{'$type':'SEventPhase','SubType':'StartTurn','Type':'Phase','Round':1,'CurrentPhaseActorGuid':'k'}}");

        Assert.Equal(4.0, TakenInTheKnightsBestPlay(InTheTurn("[21,22]", wolfStarts, nextTurn), OozeCard(45)), precision: 9);
    }

    [Fact]
    public void In_the_second_half_the_others_waiting_summon_still_takes_a_monster_out_of_the_reply()
    {
        var topPlayed = J($"{{'v':1,'kind':'event','t':2,'data':{{'$type':'SEventAbilityAttack','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{Step},'AbilityType':'Attack','ActorClassID':'{Knight}','ActorType':'Player','Round':1,'CurrentPhaseActorGuid':'k'}}}}");
        var history = JournalReader.Read(
        [
            Corridor,
            Live("ActionSelection", Character(Knight, 0, "[11]", "[12,13]"), Character(Beast, 7, "[]", "[21,22]")),
            topPlayed,
            Live("ActionSelection", Character(Knight, 0, "[11]", "[13]"), Character(Beast, 7, "[]", "[21,22]")),
        ]).Events;

        Assert.Equal(0.0, TakenInTheKnightsBestPlay(history, OozeCard(45)), precision: 9);
    }

    [Theory]
    [InlineData("[21,22]", 0.0)] // it leads with 35, before the knight's 40: the ooze is gone first
    [InlineData("[22,21]", 2.0)] // the lead is the card listed first: it leads with 45, after the knight
    [InlineData("[]", 2.0)] // its cards are not shown
    public void In_a_turn_the_others_summon_acts_first_when_its_owner_leads_before_you(string theirRound, double damage)
    {
        var history = JournalReader.Read(
        [
            Corridor,
            Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
            Live("ActionSelection", Character(Knight, 0, "[11]", "[12,13]"), Character(Beast, 7, "[]", theirRound)),
        ]).Events;

        var answer = LiveAdvisor.Ask(history, Rules(), TimeSpan.FromSeconds(30), NoReply);

        var knight = answer.Characters.Single(character => character.ClassId == Knight);
        Assert.Equal(damage, knight.Plays[0].Damage, precision: 9);
    }
}
