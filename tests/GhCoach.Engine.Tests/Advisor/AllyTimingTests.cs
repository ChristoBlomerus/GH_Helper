using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.LiveAdvisorTests;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>When an ally whose cards are hidden acts, in co-op (docs/phase-3-party-plan.md §3w).</summary>
public sealed class AllyTimingTests
{
    private const string Ally = "BowID";

    private static AbilityCard Card(int id, string level, int initiative, string classId = Ally)
    {
        var half = new CardHalf([], 0, [], YMapping.Empty);
        return new AbilityCard(id, classId, $"$card{id}$", level, initiative, CardPile.Discard, CardPile.Discard, half, half);
    }

    private static readonly RulesDatabase Rules = AllCards with
    {
        AbilityCards = new[]
        {
            Card(61, "1", 55), Card(62, "X", 70), Card(63, "2", 14), Card(64, "3", 90), Card(65, "1", 8, "KnightID"),
        }.ToImmutableDictionary(card => card.Id),
    };

    /// <summary>A character whose cards are only counted, with more written after them, such as its level.</summary>
    private static string Hidden(string more) => Counted(Ally, 2).TrimEnd('}') + more + "}";

    /// <summary>A live line at an action, with a knight whose cards are listed and a bow whose are only counted.</summary>
    private static JournalEvent Line(string bow) =>
        JournalReader.Read([Live("ActionSelection", Listed("KnightID", 0, round: "[65]"), bow)]).Events[0];

    private static LiveBoard Board(string more = "", int level = 1) => LiveBoard.From(Line(Hidden($",'level':{level}{more}")));

    private static ImmutableArray<LivePlayer> Players() => LiveState.From(Line(Hidden(""))).Players;

    private static BoardFigure Figure(LiveBoard board, string classId) => board.Figures.Single(figure => figure.ClassId == classId);

    [Theory]
    [InlineData(1, new[] { 55, 70 })]
    [InlineData(2, new[] { 55, 70, 14 })]
    public void A_hidden_ally_may_lead_with_any_card_of_its_class_up_to_its_level(int level, int[] initiatives)
    {
        Assert.Equal(initiatives, AllyTiming.Of(Rules, Players(), Board(level: level), Ally));
    }

    [Fact]
    public void A_character_whose_cards_are_listed_leads_with_one_it_holds()
    {
        Assert.Equal([8], AllyTiming.Of(Rules, Players(), Board(), "KnightID"));
    }

    [Fact]
    public void An_ally_whose_cards_are_all_above_50_never_acts_before_a_lead_of_20()
    {
        var lead = AllyTiming.Of(Rules, Players(), Board(), Ally);

        Assert.Equal(0.0, OtherSummons.ChanceFirstAtChoice(lead, 20), precision: 9);
        Assert.Equal(1.0, OtherSummons.ChanceFirstAtChoice(lead, 99), precision: 9);
        Assert.Equal(0.5, OtherSummons.ChanceByAtChoice(lead, 60), precision: 9);
    }

    [Fact]
    public void In_co_op_only_your_character_is_advised_and_no_party_plan_follows()
    {
        var line = Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13]"), Counted("BowID", 2), Counted("MageID", 3));

        var answer = LiveAdvisor.Ask(JournalReader.Read([Corridor, line]).Events, AllCards, TimeSpan.FromSeconds(5), NoReply);

        Assert.Equal(["KnightID"], answer.Characters.Select(character => character.ClassId));
        Assert.Null(answer.FollowUp);
    }

    [Fact]
    public void An_ally_who_has_discarded_is_still_not_yours_because_discards_are_face_up_for_everyone()
    {
        // Online the plugin writes every character's discard pile, so a pile with cards in it does not make a character yours (docs/phase-4-plan.md §4a).
        var line = Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13]"), Counted("BowID", 2, discard: "[61,62]"), Counted("MageID", 3, discard: "[1,2]"));

        var answer = LiveAdvisor.Ask(JournalReader.Read([Corridor, line]).Events, AllCards, TimeSpan.FromSeconds(5), NoReply);

        Assert.Equal(["KnightID"], answer.Characters.Select(character => character.ClassId));
        Assert.Null(answer.FollowUp); // every ally having discarded must not start a party plan in co-op
    }

    [Fact]
    public void An_ally_who_has_discarded_no_longer_leads_with_the_card_it_showed_in_its_discard()
    {
        var board = LiveBoard.From(JournalReader.Read([Live("ActionSelection", Listed("KnightID", 0, round: "[65]"), Counted(Ally, 2, discard: "[61]").TrimEnd('}') + ",'level':1}")]).Events[0]);
        var players = LiveState.From(JournalReader.Read([Live("ActionSelection", Listed("KnightID", 0, round: "[65]"), Counted(Ally, 2, discard: "[61]"))]).Events[0]).Players;

        // Its class's level 1 and X cards, less the one every player saw it discard (§4d D3): it cannot be in the hand.
        Assert.Equal([70], AllyTiming.Of(Rules, players, board, Ally));
    }

    [Fact]
    public void Once_shown_a_hidden_allys_initiative_is_the_one_it_acts_at()
    {
        var shown = Board(",'initiative':27");
        var hidden = Board();

        Assert.Equal(27, Figure(shown, Ally).ShownInitiative);
        Assert.Equal(27, FigureInitiative.Of(Rules, shown.Figures, Figure(shown, Ally)));
        Assert.Equal(FigureInitiative.Last, FigureInitiative.Of(Rules, hidden.Figures, Figure(hidden, Ally)));
    }

    [Fact]
    public void An_ally_shown_to_act_first_comes_before_you_and_before_a_later_monster_card()
    {
        // The knight's card leads at 8, so an ally at 5 acts before it and one at 27 after it.
        var sooner = Board(",'initiative':5");
        var later = Board(",'initiative':27");
        var knight = sooner.Figures.ToList().FindIndex(figure => figure.ClassId == "KnightID");

        Assert.Equal(1.0, TurnAdvisor.FirstInTurn(Rules, sooner, knight)(Ally));
        Assert.Equal(0.0, TurnAdvisor.FirstInTurn(Rules, later, knight)(Ally));
        Assert.Equal(1.0, TurnAdvisor.ByThenInTurn(Rules, later)(Ally, 30));
        Assert.Equal(0.0, TurnAdvisor.ByThenInTurn(Rules, later)(Ally, 20));
    }
}
