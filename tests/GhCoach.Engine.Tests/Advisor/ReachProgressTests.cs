using GhCoach.Engine.Advisor.Progress;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.BoardSketch;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>How far each character has got toward a reach objective's goal, and who picked up the loot (docs/phase-4-review-plan.md §4j).</summary>
public sealed class ReachProgressTests
{
    private const string Knight = "KnightID";
    private const string Bow = "BowID";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Reach(string positions) =>
        $"{{'type':'ActorReachPosition','result':'win','complete':false,'positions':{positions},'current':0,'target':2}}";

    private static string Kill => "{'type':'KillAllEnemies','result':'win','complete':false,'fraction':0.5}";

    private static string Live(int round, string objective, string phase, params (string Class, int X)[] players) => J(
        $"{{'v':1,'kind':'live','phase':'{phase}','round':{round},'players':["
        + string.Join(',', players.Select(player => $"{{'class':'{player.Class}','health':8,'maxHealth':8,'tile':[{player.X},0],'conditions':[],'round':[]}}"))
        + $"],'heroSummons':[],'monsters':[],'objectives':[{objective}]}}");

    private static string Live(int round, string objective, params (string Class, int X)[] players) => Live(round, objective, "ActionSelection", players);

    private static string MapLine(BoardMap map) => J(
        $"{{'v':1,'kind':'map','round':1,'width':{map.Width},'height':{map.Height},'houseRules':'FrosthavenLOS','hexes':["
        + string.Join(',', map.Hexes.Select(hex => $"[{hex.X},{hex.Y},{hex.Flags},{hex.Room},{hex.SecondRoom}]"))
        + "],'props':[],'loot':[]}");

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static readonly BoardMap Corridor = Map("...........");

    [Fact]
    public void A_character_gains_the_steps_it_covered_toward_the_goal()
    {
        var goal = Reach("[[0,0]]");
        var segment = Segment(
            MapLine(Corridor),
            Live(1, goal, (Knight, 8), (Bow, 4)),
            Live(2, goal, (Knight, 5), (Bow, 4)));

        var figures = ReachProgress.Of(segment)!;

        Assert.Equal(new ReachFigure(5, 3, null), figures[Knight]);
        Assert.Equal(new ReachFigure(4, 0, null), figures[Bow]);
    }

    [Fact]
    public void Walking_away_from_the_goal_is_a_negative_gain()
    {
        var goal = Reach("[[0,0]]");
        var segment = Segment(MapLine(Corridor), Live(1, goal, (Knight, 3)), Live(2, goal, (Knight, 5)));

        Assert.Equal(-2, ReachProgress.Of(segment)![Knight].Gained);
    }

    [Fact]
    public void The_round_a_character_first_stood_on_the_goal_is_kept_though_it_stayed()
    {
        var goal = Reach("[[0,0]]");
        var segment = Segment(
            MapLine(Corridor),
            Live(1, goal, (Knight, 3)),
            Live(2, goal, (Knight, 1)),
            Live(3, goal, (Knight, 0)),
            Live(4, goal, (Knight, 0)));

        Assert.Equal(new ReachFigure(0, 3, 3), ReachProgress.Of(segment)![Knight]);
    }

    [Fact]
    public void A_move_after_the_round_began_counts_from_the_latest_line()
    {
        var goal = Reach("[[0,0]]");
        var segment = Segment(
            MapLine(Corridor),
            Live(1, goal, "SelectAbilityCardsOrLongRest", (Knight, 6)),
            Live(1, goal, "ActionSelection", (Knight, 4)));

        Assert.Equal(new ReachFigure(4, 2, null), ReachProgress.Of(segment)![Knight]);
    }

    [Fact]
    public void Without_a_revealed_goal_hex_there_is_nothing_to_say()
    {
        Assert.Null(ReachProgress.Of(Segment(MapLine(Corridor), Live(1, Reach("[]"), (Knight, 4)))));
        Assert.Null(ReachProgress.Of(Segment(MapLine(Corridor), Live(1, Reach("[[40,0]]"), (Knight, 4)))));
    }

    [Fact]
    public void A_scenario_without_a_reach_objective_has_no_reach_figures()
    {
        Assert.Null(ReachProgress.Of(Segment(MapLine(Corridor), Live(1, Kill, (Knight, 4)), Live(2, Kill, (Knight, 3)))));
    }

    [Fact]
    public void Without_a_map_line_there_are_no_figures()
    {
        Assert.Null(ReachProgress.Of(Segment(Live(1, Reach("[[0,0]]"), (Knight, 4)))));
    }

    [Fact]
    public void A_character_with_no_way_to_the_goal_is_left_out()
    {
        var walled = Map("..O..");
        var segment = Segment(MapLine(walled), Live(1, Reach("[[0,0]]"), (Knight, 1), (Bow, 4)));

        var figures = ReachProgress.Of(segment)!;

        Assert.Equal(1, figures[Knight].ToGo);
        Assert.False(figures.ContainsKey(Bow));
    }

    [Fact]
    public void A_line_the_goal_could_not_be_seen_at_does_not_make_the_next_gain_a_jump()
    {
        var goal = Reach("[[0,0]]");
        var lines = JournalReader.Read([
            MapLine(Corridor),
            Live(1, goal, (Knight, 8)),
            Live(2, Kill, (Knight, 5)),
            Live(3, goal, (Knight, 4)),
        ]).Events;
        var live = lines.Where(line => line.Kind == JournalKind.Live).ToList();
        var map = lines.Single(line => line.Kind == JournalKind.Map);

        var figures = ReachProgress.Of([
            new ReachProgress.Sample(1, live[0], map),
            new ReachProgress.Sample(2, live[1], map),
            new ReachProgress.Sample(3, live[2], map),
        ])!;

        // Round 2 says nothing of the goal, so 8 to 4 is not credited as one stride: the knight is only known to be 4 away.
        Assert.Equal(new ReachFigure(4, 0, null), figures[Knight]);
    }

    [Fact]
    public void Loot_is_counted_for_each_party_member_that_picked_it_up()
    {
        string Looted(string actor, string type, string loot = "MoneyToken") =>
            J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorLooted','LootedType':'{loot}','ActorType':'{type}','ActorClassID':'{actor}','Round':1}}}}");

        var events = JournalReader.Read([
            Looted(Knight, "Player"),
            Looted(Knight, "Player", "Treasure"),
            Looted(Bow, "Player"),
            Looted("WolfID", "HeroSummon"),
            Looted("OozeID", "Enemy"),
            J("{'v':1,'kind':'event','data':{'$type':'SEventActorHealed','ActorType':'Player','ActorClassID':'KnightID','Round':1}}"),
        ]).Events;

        var taken = GoalStats.LootTaken(events);

        Assert.Equal(3, taken.Count);
        Assert.Equal(2, taken[new ActorKey(Knight, "Player")]);
        Assert.Equal(1, taken[new ActorKey(Bow, "Player")]);
        Assert.Equal(1, taken[new ActorKey("WolfID", "HeroSummon")]);
    }

    [Fact]
    public void No_loot_gives_an_empty_count()
    {
        Assert.Empty(GoalStats.LootTaken([]));
    }
}
