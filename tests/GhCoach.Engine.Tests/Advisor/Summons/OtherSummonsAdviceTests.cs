using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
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
        $"{{'class':'{classId}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'hand':{hand},'round':{round},'modifierDeck':{{'available':{{}},'discarded':{{}}}}}}";

    /// <summary>The ooze, on 3 health, is next to the knight on 0 and to the other character's wolf on 2, whose attack 3 kills it.</summary>
    private static string Live(string phase, string knight, string beast, bool withWolf = true)
    {
        var wolf = withWolf ? $"{{'class':'{Wolf}','health':8,'maxHealth':8,'tile':[2,0],'conditions':[]}}" : "";
        return J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{knight},{beast}],"
            + $"'heroSummons':[{wolf}],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}]}");
    }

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

    [Fact]
    public void At_a_card_choice_an_ally_whose_cards_are_hidden_may_lead_with_any_of_its_classs_cards()
    {
        // In co-op the line only counts the other's cards. Its class's are the same two, so the scores are those above, not a flat half.
        var hidden = $"{{'class':'{Beast}','health':8,'maxHealth':8,'tile':[7,0],'conditions':[],'longResting':false,'handCount':2,'roundCount':0,'level':1}}";
        var history = JournalReader.Read(
        [
            Corridor,
            Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), hidden),
            Live("MonsterClassesSelectAbilityCards", Character(Knight, 0, "[13]", "[11,12]"), hidden),
        ]).Events;
        var selection = Assert.Single(RecordedSelections.Of(history));

        var advice = CardSelectionAdvisor.For(selection, Knight, Rules(), history, NoReply, TimeSpan.MaxValue);

        double ScoreOf(int first, int second) => advice.Ranked.Pairs.Single(pair => pair.First.Id == first && pair.Second.Id == second).Score;
        Assert.Equal(3.0, ScoreOf(Strike, Step), precision: 9);
        Assert.Equal(1.0, ScoreOf(Step, Bump), precision: 9);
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

    private static IReadOnlyList<JournalEvent> AtChoice(bool withWolf = true) => JournalReader.Read(
    [
        Corridor,
        Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]"), withWolf),
        Live("MonsterClassesSelectAbilityCards", Character(Knight, 0, "[13]", "[11,12]"), Character(Beast, 7, "[]", "[21,22]"), withWolf),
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
            var start = Assert.Single(starts(lead));
            Assert.Equal(2.0, start.TakenBefore + start.Reply(start.Start.Live).ToParty.Values.Sum(), precision: 9);
        }
    }

    [Fact]
    public void Leads_that_split_the_cards_and_the_others_cards_the_same_way_share_a_start()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeCard(60)));

        Assert.Same(Assert.Single(starts(50)), Assert.Single(starts(55))); // both after the other's 35 and 45, and before the ooze's 60
        Assert.NotSame(Assert.Single(starts(40)), Assert.Single(starts(50)));
    }

    [Fact]
    public void What_comes_before_the_lead_comes_off_your_health_and_the_ooze_counts_as_having_acted()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeCard(20, damage: 3)));

        var start = Assert.Single(starts(30));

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
        var start = Assert.Single(LeadStarts.AtChoice(choice)(50));

        // Asked on the choice's board: a wolf that lives to act kills the Ooze, which would leave nothing coming to either case.
        var left = SongPricing.Taken(
            Coming.Of(start.Reply(choice.Board), start.Start.Live), start.Start.Songs, start.Start, ImmutableDictionary<string, double>.Empty);

        Assert.Equal((takenBefore, after), (Math.Round(start.TakenBefore, 9), Math.Round(left, 9)));
    }

    /// <summary>
    /// Each living ooze draws one of two cards, at 10 or 90, either of which does <paramref name="damage"/> in 3 attacks to the wolf, or to
    /// the knight when the wolf isn't there.
    /// </summary>
    private static Func<LiveBoard, MonsterReply> TwoOozeCardsThatFollowTheWolf(double damage) => board =>
    {
        var whom = board.Figures.Any(figure => figure.ClassId == Wolf) ? Wolf : Knight;
        var does = ImmutableDictionary<string, double>.Empty.Add(whom, damage);
        var attacks = ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty.Add(whom, ImmutableDictionary<int, double>.Empty.Add(1, 3.0));
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        ImmutableArray<CardPart> cards = [new CardPart(901, 10, does) { Attacks = attacks }, new CardPart(902, 90, does) { Attacks = attacks }];
        return new MonsterReply(ImmutableDictionary<string, double>.Empty.Add(whom, damage * oozes.Count))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => does),
            Attacks = oozes.ToImmutableDictionary(key => key, _ => attacks),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", cards)),
        };
    };

    [Fact]
    public void A_summon_the_damage_before_your_lead_takes_out_passes_its_later_attacks_on_before_and_after_it()
    {
        var start = Assert.Single(LeadStarts.AtChoice(Choice(Beast, TwoOozeCardsThatFollowTheWolf(36)))(50));

        var after = GreedyTurn.NetExposure(
            new GreedyTurn.ExposureCache(start.Reply).ComingAfter(start.Start), start.Start, ImmutableDictionary<string, double>.Empty);

        // Before: 18 in 1.5 attacks at the wolf, whose 8 health lasts 8 × 1.5 / 18 + ½ = 7/6 of them, so the knight gets 2/9 of the 18.
        // After: the wolf has nothing left, and all 18 go to the knight.
        Assert.Equal((8.0 + 4.0, 18.0), (Math.Round(start.TakenBefore, 9), Math.Round(after, 9)));
        Assert.Equal(8 - 4, start.Start.Live.Figures.Single(figure => figure.ClassId == Knight).Health);
    }

    // ---- one start for each case of a deck that may or may not come first (§3l, L4) ----

    /// <summary>
    /// Each living ooze draws one of these cards, each of which does its damage to <paramref name="whom"/> and takes the ooze to its tile.
    /// </summary>
    private static Func<LiveBoard, MonsterReply> OozeDeck(string whom, params (int Initiative, double Damage, int EndsOn)[] deck) => board =>
    {
        static ImmutableDictionary<string, double> Dealt(string whom, double damage) =>
            damage > 0 ? ImmutableDictionary<string, double>.Empty.Add(whom, damage) : ImmutableDictionary<string, double>.Empty;

        ImmutableArray<CardPart> cards =
            [.. deck.Select(card => new CardPart(900 + card.Initiative, card.Initiative, Dealt(whom, card.Damage)) { Ends = [new EndTile(card.EndsOn, 0, 1.0)] })];
        var does = Dealt(whom, deck.Average(card => card.Damage));
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        return new MonsterReply(Dealt(whom, oozes.Count * deck.Average(card => card.Damage)))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => does),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", cards)),
        };
    };

    private static double Total(MonsterReply reply) => reply.ToParty.Values.Sum();

    [Fact]
    public void A_deck_that_would_move_makes_a_start_for_each_case_with_its_own_cards()
    {
        var choice = Choice(Knight, OozeDeck(Knight, (10, 4, 3), (20, 2, 3), (90, 0, 1), (95, 0, 1)));

        var starts = LeadStarts.AtChoice(choice)(50);

        Assert.Equal(
            [(0.5, new DeckSide("OozeID", false), 0.0), (0.5, new DeckSide("OozeID", true), 3.0)],
            starts.Select(start => (start.Weight, Assert.Single(start.Splits), Math.Round(start.TakenBefore, 9))));
        Assert.NotEqual(starts[0].Signature, starts[1].Signature);
        Assert.All(starts, start => Assert.Equal(new DeckSplit(2, 4), start.Timing["OozeID"])); // the deck as it is, in both
    }

    [Fact]
    public void Weighted_what_comes_before_and_after_the_lead_is_what_it_was_on_one_board()
    {
        var choice = Choice(Knight, OozeDeck(Knight, (10, 4, 3), (90, 6, 1)), withWolf: false);
        var lead = GhCoach.Engine.Advisor.Timing.Lead.At(50, choice.Forecast);

        var starts = LeadStarts.AtChoice(choice)(50);

        var (later, first) = (starts[0], starts[1]);
        Assert.Equal(Total(choice.Forecast.Before(lead)), starts.Sum(start => start.Weight * start.TakenBefore), precision: 9);
        Assert.Equal(Total(choice.Forecast.After(lead)), starts.Sum(start => start.Weight * Total(start.Reply(choice.Board))), precision: 9);
        // Came first, the deck has nothing more to do; didn't, it has done nothing yet and its 90 is still to come.
        Assert.Equal((4.0, 0.0), (first.TakenBefore, Total(first.Reply(choice.Board))));
        Assert.Equal((0.0, 6.0), (later.TakenBefore, Total(later.Reply(choice.Board))));
        Assert.Equal((8 - 4, 8), (first.Start.Actor.Health, later.Start.Actor.Health));
        Assert.Contains("OozeID@1,0", first.Start.Acted); // the Ooze read on (1,0), now on (3,0), keeps its key
        Assert.Empty(later.Start.Acted);
    }

    [Fact]
    public void A_summon_that_only_one_cases_damage_takes_out_is_spent_in_that_case_alone()
    {
        var choice = Choice(Beast, OozeDeck(Wolf, (10, 9, 3), (90, 0, 1)));

        var starts = LeadStarts.AtChoice(choice)(50);

        var wolf = choice.Board.Figures.ToList().FindIndex(figure => figure.ClassId == Wolf);
        var (later, first) = (starts[0], starts[1]);
        Assert.Equal(SummonWear.Spent(1).Key(), first.Start.WearOf(wolf).Key()); // the board keeps it on 1, with nothing left to lose
        Assert.Empty(first.Start.Openings);
        Assert.Equal(SummonWear.Unhurt.Key(), later.Start.WearOf(wolf).Key());
        Assert.Single(later.Start.Openings);
    }

    [Fact]
    public void Another_characters_summon_acts_on_each_cases_own_board()
    {
        var choice = Choice(Knight, OozeDeck(Knight, (40, 4, 6), (90, 5, 1)));

        var starts = LeadStarts.AtChoice(choice)(50);

        var (later, first) = (starts[0], starts[1]);
        // Where it was, the ooze is next to the wolf, which kills it before its 90; moved to 6 it is out of the wolf's reach.
        Assert.Equal("OozeID@1,0", Assert.Single(later.Start.OtherKills).Monster);
        Assert.Equal(0.0, Total(later.Reply(choice.Board)), precision: 9);
        Assert.Empty(first.Start.OtherKills);
        Assert.Equal(4.0, first.TakenBefore, precision: 9); // all of it, though the wolf's owner may lead before the ooze's 40
    }

    [Fact]
    public void Leads_that_come_to_the_same_case_share_its_start()
    {
        var starts = LeadStarts.AtChoice(Choice(Knight, OozeDeck(Knight, (40, 4, 6), (90, 5, 1))));

        var (at50, at55) = (starts(50), starts(55));

        Assert.Equal(2, at50.Length);
        Assert.Same(at50[0], at55[0]);
        Assert.Same(at50[1], at55[1]);
    }

    [Fact]
    public void Each_monster_is_solved_once_on_each_board_whatever_leads_and_cases_come_to_it()
    {
        var solves = new System.Collections.Concurrent.ConcurrentBag<string>();
        var choice = Choice(Knight, OozeDeck(Knight, (10, 4, 3), (40, 4, 3), (90, 5, 1)));
        MonsterByCard? Solved(LiveBoard board, int figure)
        {
            solves.Add($"{TurnAdvisor.ForecastKey(board)}#{figure}");
            return choice.Forecast.Cards![MonsterReply.KeyOf(choice.Board.Figures[figure])];
        }

        var starts = LeadStarts.AtChoice(choice with { Solve = Solved });
        Assert.Equal(4, new[] { 30, 50 }.Sum(lead => starts(lead).Length)); // both leads have both cases

        Assert.NotEmpty(solves);
        Assert.Equal(solves.Distinct().Count(), solves.Count);
    }

    [Fact]
    public void A_board_that_differs_only_in_a_monsters_conditions_is_forecast_as_itself()
    {
        // As a disadvantage song is priced: the same board is asked about again with its monsters muddled.
        var choice = Choice(Knight, board =>
            MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add(Knight, board.Figures.Any(figure => figure.Has("Muddle")) ? 2 : 4)));
        var muddled = choice.Board with
        {
            Figures = [.. choice.Board.Figures.Select(figure => figure.Role == FigureRole.Monster ? figure with { Conditions = ["Muddle"] } : figure)],
        };

        var start = Assert.Single(LeadStarts.AtChoice(choice)(50));

        Assert.Equal((4.0, 2.0), (Total(start.Reply(choice.Board)), Total(start.Reply(muddled))));
    }

    [Fact]
    public void The_asked_card_choice_says_its_figures_average_two_boards_and_gives_the_other_boards_turn()
    {
        var answer = LiveAdvisor.Ask(
            JournalReader.Read(
            [
                Corridor,
                Live("SelectAbilityCardsOrLongRest", Character(Knight, 0, "[11,12,13]", "[]"), Character(Beast, 7, "[21,22]", "[]")),
            ]).Events,
            Rules(), TimeSpan.FromSeconds(30), OozeDeck(Knight, (10, 4, 3), (90, 0, 1)));

        // The Ooze may come first at any of the knight's leads, and then stands on 3 instead of next to it.
        var play = answer.Characters.Single(character => character.ClassId == Knight).Plays[0];
        Assert.EndsWith(" The figures average 2 boards; the steps are for the likeliest.", play.Why, StringComparison.Ordinal);
        Assert.StartsWith("If the OozeIDs act before you (50% of the time): ", play.Steps[^1], StringComparison.Ordinal);
        Assert.Equal(2, play.Boards);
    }

    /// <summary>The card choice of the corridor, as the advisor reads it for one character.</summary>
    private static CardChoice Choice(string classId, Func<LiveBoard, MonsterReply> reply, bool withWolf = true)
    {
        var rules = Rules();
        var history = AtChoice(withWolf);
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
