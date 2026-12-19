using GhCoach.Engine.Advisor.SelfPlay;
using GhCoach.Engine.Journal;

namespace GhCoach.Engine.Tests.Advisor.SelfPlay;

/// <summary>Where the self-play episodes start (docs/phase-3-party-plan.md §3x, decision 1).</summary>
public sealed class RoomStartsTests
{
    private const string Selecting = "SelectAbilityCardsOrLongRest";
    private const string Acting = "ActionSelection";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Map(int hexes) => J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'','hexes':["
        + string.Join(',', Enumerable.Range(0, hexes).Select(x => $"[{x},0,1,0,-1]"))
        + "],'props':[]}");

    private static string Live(string phase, int round, int rats = 1, int knightAt = 0) => J(
        $"{{'v':1,'kind':'live','phase':'{phase}','round':{round},'players':[{{'class':'KnightID','health':8,'maxHealth':8,'level':1,'tile':[{knightAt},0],"
        + "'conditions':[],'longResting':false,'hand':[11,12,13],'round':[],'discard':[],'lost':[]}],'heroSummons':[],"
        + $"'monsters':[{string.Join(',', Enumerable.Range(0, rats).Select(rat => $"{{'faction':'enemy','class':'RatID','level':1,'tile':[{5 + rat},0],'conditions':[],'guid':'r{rat}','health':3,'maxHealth':3}}"))}]}}");

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    [Fact]
    public void A_scenario_starts_one_room_and_each_door_opened_another()
    {
        var journal = Journal(
            Map(6),
            Live(Selecting, 1),
            Live(Acting, 1),
            Live(Selecting, 2),
            Live(Acting, 2),
            Map(8),
            Live(Selecting, 3, rats: 2),
            Live(Acting, 3, rats: 2),
            Live(Selecting, 4, rats: 2),
            Live(Acting, 4, rats: 2));

        var rooms = RoomStarts.Of("journal", journal);

        Assert.Equal([1, 3], rooms.Select(room => room.Round));
        Assert.Equal(["journal round 1", "journal round 3"], rooms.Select(room => room.Name));
        Assert.Equal(6, rooms[0].Map.Hexes.Length);
        Assert.Equal(8, rooms[1].Map.Hexes.Length);
        Assert.Equal(3, rooms[1].Board.Figures.Length);
    }

    [Fact]
    public void A_room_with_no_enemy_is_no_start()
    {
        var journal = Journal(Map(8), Live(Selecting, 1, rats: 0), Live(Acting, 1, rats: 0));

        Assert.Empty(RoomStarts.Of("journal", journal));
    }

    [Fact]
    public void A_second_scenario_takes_its_own_map_though_its_line_comes_after_the_cards_are_chosen()
    {
        var journal = Journal(
            Map(8),
            // The scenario is under way from its first card choice on, so that a drop in the round number starts another.
            J("{'v':1,'kind':'phase','phase':'SelectAbilityCardsOrLongRest','round':4}"),
            Live(Selecting, 4),
            Live(Acting, 4),
            // A new scenario: the round number drops.
            Live(Selecting, 1),
            Map(6),
            Live(Acting, 1));

        var rooms = RoomStarts.Of("journal", journal);

        Assert.Equal([4, 1], rooms.Select(room => room.Round));
        Assert.Equal(6, rooms[1].Map.Hexes.Length);
    }

    [Fact]
    public void The_same_room_in_two_journals_is_one_start()
    {
        var lines = new[] { Map(8), Live(Selecting, 1), Live(Acting, 1) };

        var rooms = RoomStarts.Of([("first", Journal(lines)), ("copy", Journal(lines))]);

        Assert.Equal("first round 1", Assert.Single(rooms).Name);
    }
}
