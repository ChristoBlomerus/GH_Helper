using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// The moments a journal shows cards being chosen (docs/phase-3-plan.md, P3-M5): the live line of the <c>SelectAbilityCardsOrLongRest</c>
/// phase has every hand, and the next live line has what each character took from it, or that it rested.
/// </summary>
public sealed class RecordedSelectionsTests
{
    private const string Corridor = """{"v":1,"kind":"map","round":1,"width":4,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],[3,0,1,0,-1]],"props":[]}""";

    private static string Live(string phase, int round, params string[] players) =>
        $$"""{"v":1,"kind":"live","phase":"{{phase}}","round":{{round}},"players":[{{string.Join(",", players)}}],"monsters":[],"heroSummons":[]}""";

    private static string Player(string classId, string hand, string chosen = "", bool resting = false) =>
        $$"""{"class":"{{classId}}","tile":[0,0],"conditions":[],"longResting":{{(resting ? "true" : "false")}},"hand":[{{hand}}],"round":[{{chosen}}]}""";

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    [Fact]
    public void A_selection_has_the_hands_and_what_each_character_took_from_them()
    {
        var events = Journal(
            Corridor,
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3,4"), Player("BowID", "5,6,7")),
            Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "1,3", "4,2"), Player("BowID", "5,6,7", "", resting: true)));

        var selection = Assert.Single(RecordedSelections.Of(events));

        Assert.Equal(1, selection.Round);
        Assert.Equal([1, 2, 3, 4], LiveState.From(selection.Line).Players[0].HandCards);
        Assert.Equal([4, 2], selection.Chosen["AxeID"]); // the first card chosen is the one whose initiative counts
        Assert.DoesNotContain("BowID", selection.Chosen.Keys);
        Assert.Equal(["BowID"], selection.Rested);
    }

    [Fact]
    public void The_board_and_the_lines_before_the_selection_are_kept()
    {
        var events = Journal(
            Corridor,
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3")),
            Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "3", "1,2")));

        var selection = Assert.Single(RecordedSelections.Of(events));

        Assert.NotNull(selection.Map);
        Assert.Equal(4, selection.Map!.Width);
        Assert.Equal(1, selection.EntriesBefore); // the map line came before it
        Assert.Single(selection.Board.Figures);
    }

    [Fact]
    public void Each_round_has_its_own_selection()
    {
        var events = Journal(
            Corridor,
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3,4")),
            Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "3,4", "1,2")),
            Live("SelectAbilityCardsOrLongRest", 2, Player("AxeID", "3,4,1,2")),
            Live("MonsterClassesSelectAbilityCards", 2, Player("AxeID", "1,2", "3,4")));

        var selections = RecordedSelections.Of(events);

        Assert.Equal([1, 2], selections.Select(selection => selection.Round));
        Assert.Equal([[1, 2], [3, 4]], selections.Select(selection => selection.Chosen["AxeID"].ToArray()));
    }

    [Fact]
    public void A_line_for_the_same_selection_written_again_does_not_start_another()
    {
        var events = Journal(
            Corridor,
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3")),
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3")),
            Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "3", "1,2")));

        var selection = Assert.Single(RecordedSelections.Of(events));

        Assert.Equal(1, selection.EntriesBefore); // the first of the two lines
    }

    [Fact]
    public void A_selection_the_journal_ends_before_anyone_chooses_is_not_listed()
    {
        var events = Journal(Corridor, Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3")));

        Assert.Empty(RecordedSelections.Of(events));
    }

    [Fact]
    public void A_journal_with_no_map_line_yet_still_lists_the_selection_without_a_board()
    {
        var events = Journal(
            Live("SelectAbilityCardsOrLongRest", 1, Player("AxeID", "1,2,3")),
            Live("MonsterClassesSelectAbilityCards", 1, Player("AxeID", "3", "1,2")));

        Assert.Null(Assert.Single(RecordedSelections.Of(events)).Map);
    }
}
