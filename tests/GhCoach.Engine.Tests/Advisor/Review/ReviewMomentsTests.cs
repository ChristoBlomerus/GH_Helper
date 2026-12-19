using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Review;

/// <summary>Predicted against played: a choice of cards and a turn set against what the advisor would have said (docs/phase-4-plan.md §4f).</summary>
public sealed class ReviewMomentsTests
{
    private const int Strike = 11;
    private const int Step = 12;
    private const int Bump = 13;
    private const string Knight = "KnightID";

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase, string hand, string round = "[]", bool yours = true) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'{Knight}','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],"
            + $"'longResting':false,'yours':{(yours ? "true" : "false")},'hand':{hand},'round':{round}}}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}]}");

    private static string Started(int card, string abilityType) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{card},"
            + $"'ActorClassID':'{Knight}','ActorType':'Player','AbilityType':'{abilityType}','Round':1}}}}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, Knight, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    /// <summary>Attack 3 on top: enough to kill the ooze, which has 3 health, where the default attack of 2 any card may play is not.</summary>
    private static readonly AbilityCard StrikeCard = Card(Strike, 30, Half("Attack", 3), Half("Move", 1));

    private static readonly AbilityCard StepCard = Card(Step, 40, Half("Attack", 1), Half("Move", 2));

    private static readonly AbilityCard BumpCard = Card(Bump, 50, Half("Attack", 1), Half("Move", 1));

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[] { StrikeCard, StepCard, BumpCard }.ToImmutableDictionary(card => card.Id),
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

    private static IReadOnlyList<JournalEvent> History(params string[] lines) => JournalReader.Read(lines).Events;

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>A round's selection with <paramref name="taken"/> as the cards the knight took, which the next live line lists.</summary>
    private static string[] Selection(string taken, bool yours = true) =>
        [Corridor, Live("SelectAbilityCardsOrLongRest", "[11,12,13]", yours: yours), Live("MonsterClassesSelectAbilityCards", "[13]", taken, yours)];

    private static ReviewMoment? ChoiceOf(string[] lines, ImmutableArray<int> chosen)
    {
        var history = History(lines);
        return ReviewMoments.Choice(Assert.Single(RecordedSelections.Of(history)), Knight, chosen, Rules(), history, monstersReply: NoReply);
    }

    private static ReviewSide Side(double score) => new("play", [], null, null, score);

    /// <summary>A turn of two halves, each in the stretch the game opens with an action selection: both moves, so the ooze lives.</summary>
    private static string[] TwoHalves() =>
    [
        Corridor, Live("ActionSelection", "[]", "[11,12]"), Started(Strike, "Move"),
        Live("ActionSelection", "[]", "[11,12]"), Started(Step, "Move"), Live("EndTurn", "[]", "[11,12]"),
    ];

    [Fact]
    public void A_choice_of_the_cards_the_advisor_ranks_first_is_the_same_as_the_advice()
    {
        var best = ChoiceOf(Selection("[11,12]"), [11, 12])!.Advised;

        // Take the pair the advisor ranked first (its cards tell which), so the verdict is the advice agreeing with itself.
        var cards = best.Cards.Select(card => card.CardId).Distinct().ToImmutableArray();
        var moment = ChoiceOf(Selection($"[{string.Join(',', cards)}]"), cards)!;

        Assert.Equal(ReviewVerdict.Same, moment.Verdict);
        Assert.Equal((1, 3), (moment.Rank, moment.Of));
        Assert.Equal(0, moment.Gap, precision: 9);
        Assert.Equal(new MomentKey(1, Knight, ReviewKind.Choice), moment.Key);
    }

    [Fact]
    public void A_choice_without_the_card_that_kills_is_behind_the_advice_and_says_by_how_much()
    {
        var moment = ChoiceOf(Selection("[12,13]"), [12, 13])!;

        Assert.Equal(ReviewVerdict.Advice, moment.Verdict);
        Assert.Equal((3, 3), (moment.Rank, moment.Of));
        Assert.True(moment.Gap > ReviewMoments.Tie);
        Assert.Equal(moment.Advised.Score - moment.Played!.Score, moment.Gap, precision: 9);
        Assert.Contains(Strike, moment.Advised.Cards.Select(card => card.CardId));
        Assert.DoesNotContain(Strike, moment.Played.Cards.Select(card => card.CardId));
    }

    [Fact]
    public void A_pair_the_advisor_never_weighed_is_unweighed_not_a_loss()
    {
        // Card 99 is not in the hand the selection line lists, so no pair with it was ranked.
        var moment = ChoiceOf(Selection("[11,99]"), [11, 99])!;

        Assert.Equal(ReviewVerdict.Unweighed, moment.Verdict);
        Assert.Null(moment.Played);
        Assert.Equal((0, 0.0), (moment.Rank, moment.Gap));
    }

    [Fact]
    public void A_selection_without_a_hand_to_advise_from_is_not_a_moment()
    {
        var lines = new[] { Corridor, Live("SelectAbilityCardsOrLongRest", "[]"), Live("MonsterClassesSelectAbilityCards", "[]", "[11,12]") };

        Assert.Null(ChoiceOf(lines, [11, 12]));
    }

    [Theory]
    [InlineData(1.00, 1.00, ReviewVerdict.Same)]
    [InlineData(1.00, 0.96, ReviewVerdict.Same)] // within the tolerance either way
    [InlineData(0.96, 1.00, ReviewVerdict.Same)]
    [InlineData(2.00, 1.00, ReviewVerdict.Advice)]
    [InlineData(1.00, 2.00, ReviewVerdict.Yours)]
    public void The_verdict_is_the_gap_read_against_the_tie_tolerance(double advised, double played, string verdict)
    {
        var moment = ReviewMoments.Judge(new MomentKey(2, Knight, ReviewKind.Turn), Side(advised), Side(played), 2, 5);

        Assert.Equal(verdict, moment.Verdict);
        Assert.Equal(advised - played, moment.Gap, precision: 9);
        Assert.Equal((2, 5), (moment.Rank, moment.Of));
    }

    [Fact]
    public void A_summary_counts_each_verdict_and_totals_only_what_the_advice_was_ahead_by()
    {
        ReviewMoment Moment(int round, double advised, double? played) =>
            ReviewMoments.Judge(new MomentKey(round, Knight, ReviewKind.Turn), Side(advised), played is { } score ? Side(score) : null, 1, 3);

        var summary = ReviewMoments.Summarize(
            [Moment(1, 3, 3), Moment(2, 3, 2), Moment(3, 5, 1), Moment(4, 1, 2), Moment(5, 1, null)]);

        Assert.Equal((5, 1, 2, 1, 1), (summary.Moments, summary.AsAdvised, summary.AdviceBetter, summary.YoursBetter, summary.Unweighed));
        Assert.Equal(5.0, summary.Gap, precision: 9); // 1 + 4: the moment where yours was ahead does not cancel them
        Assert.Equal((4.0, 3), (summary.LargestGap, summary.LargestRound));
    }

    [Fact]
    public void A_summary_of_no_moments_is_all_zeros()
    {
        Assert.Equal(new ReviewSummary(0, 0, 0, 0, 0, 0, 0, 0), ReviewMoments.Summarize([]));
    }

    [Fact]
    public void The_moments_due_are_the_choices_of_your_characters_and_leave_out_an_ally()
    {
        var yours = ReviewMoments.Due(History(Selection("[11,12]")), Rules());
        var ally = ReviewMoments.Due(History(Selection("[11,12]", yours: false)), Rules());

        Assert.Equal([new MomentKey(1, Knight, ReviewKind.Choice)], yours.Select(due => due.Key));
        Assert.Empty(ally);
    }

    [Fact]
    public void A_round_chosen_twice_is_one_moment_and_the_later_choice_is_the_one_judged()
    {
        // The game went back to card selection (an undo, a reload): the knight first took the cards that kill the ooze, then the ones that do not.
        var lines = new[]
        {
            Corridor, Live("SelectAbilityCardsOrLongRest", "[11,12,13]"), Live("MonsterClassesSelectAbilityCards", "[13]", "[11,12]"),
            Live("SelectAbilityCardsOrLongRest", "[11,12,13]"), Live("MonsterClassesSelectAbilityCards", "[13]", "[12,13]"),
        };

        var due = Assert.Single(ReviewMoments.Due(History(lines), Rules()));

        var moment = due.Compute(null)!;
        Assert.Equal(ReviewVerdict.Advice, moment.Verdict);
        Assert.DoesNotContain(Strike, moment.Played!.Cards.Select(card => card.CardId));
    }

    [Fact]
    public void A_due_moment_computes_the_same_moment_as_asking_for_it_directly()
    {
        var lines = Selection("[12,13]");
        var due = Assert.Single(ReviewMoments.Due(History(lines), Rules()));

        var moment = due.Compute(null)!;

        Assert.Equal(ReviewVerdict.Advice, moment.Verdict);
        Assert.Equal(due.Key, moment.Key);
    }

    [Fact]
    public void A_turn_played_is_set_against_the_options_the_advisor_ranked()
    {
        // The knight moves with the Strike card's bottom and again with the Step card's bottom: the ooze, three health, lives.
        var lines = TwoHalves();
        var history = History(lines);
        var turn = Assert.Single(RecordedTurns.Of(RecordedHalfExtractor.Extract(history)));

        var moment = ReviewMoments.Turn(turn, Rules(), history, monstersReply: NoReply)!;

        Assert.Equal(new MomentKey(1, Knight, ReviewKind.Turn), moment.Key);
        Assert.True(moment.Of >= 2);
        Assert.NotEmpty(moment.Advised.Cards);
        // Killing the ooze is worth more than two moves, so a turn that only moved was behind, where the advisor weighed it.
        Assert.True(moment.Verdict is ReviewVerdict.Advice or ReviewVerdict.Unweighed);
        Assert.Equal(moment.Verdict == ReviewVerdict.Unweighed, moment.Played is null);
    }

    [Fact]
    public void The_moments_due_include_a_turn_only_when_both_halves_were_played()
    {
        var one = new[] { Corridor, Live("ActionSelection", "[]", "[11,12]"), Started(Strike, "Move"), Live("EndTurn", "[]", "[11,12]") };

        Assert.DoesNotContain(ReviewMoments.Due(History(one), Rules()), due => due.Key.Kind == ReviewKind.Turn);
        Assert.Contains(ReviewMoments.Due(History(TwoHalves()), Rules()), due => due.Key.Kind == ReviewKind.Turn);
    }
}
