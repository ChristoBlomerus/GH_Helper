using GhCoach.Engine.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The Goal tile: figures for each kind of win objective the scenario lists (docs/phase-4-review-plan.md §4j).</summary>
public sealed class GoalTileBuilderTests
{
    private const string Axe = "AxeID";
    private const string Zeta = "ZetaID";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Win(string type, string extra = "") => $"{{'type':'{type}','result':'win','complete':false{extra}}}";

    private static string Live(int round, string? objectives, params (string Class, int X)[] players) => J(
        $"{{'v':1,'kind':'live','phase':'ActionSelection','round':{round},'players':["
        + string.Join(',', players.Select(player => $"{{'class':'{player.Class}','health':8,'maxHealth':8,'tile':[{player.X},0],'conditions':[],'round':[]}}"))
        + "],'heroSummons':[],'monsters':[]" + (objectives is null ? "" : $",'objectives':[{objectives}]") + "}");

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':11,'height':1,'houseRules':'FrosthavenLOS','hexes':["
        + string.Join(',', Enumerable.Range(0, 11).Select(x => $"[{x},0,1,0,-1]"))
        + "],'props':[],'loot':[]}");

    private static string Event(string type, string fields) => J($"{{'v':1,'kind':'event','data':{{'$type':'{type}',{fields}}}}}");

    private static string Spawn(string classId, string type) =>
        Event("SEventActor", $"'ActorSubType':'ActorInitialized','ActorType':'{type}','ActorGuid':'{classId}-guid','ActorClassID':'{classId}','Round':1");

    private static string Looted(string actor) =>
        Event("SEventActorLooted", $"'LootedType':'MoneyToken','ActorType':'Player','ActorClassID':'{actor}','Round':1");

    private static string Hit(string attacker, int taken, int health, string guid) =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'OozeID','ActorType':'Enemy','ActorGuid':'{guid}','ActedOnByClassID':'{attacker}','ActedOnType':'Player','DamageTaken':{taken},'Shielded':0,'CauseOfDamage':'EnemyAttack','Round':1,'Health':{health}");

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static GoalTile Goal(params string[] lines) =>
        OverlayStateBuilder.Build(Segment(lines), rules: null, RulesState.Loading).Tiles.Goal;

    [Fact]
    public void Before_any_live_line_there_is_nothing_to_show()
    {
        Assert.Equal("no-live", Goal(Spawn(Axe, "Player")).Availability);
    }

    [Fact]
    public void A_journal_from_before_objectives_were_written_has_no_goal_figures()
    {
        var tile = Goal(Spawn(Axe, "Player"), Live(1, null, (Axe, 2)));

        Assert.Equal("no-goal", tile.Availability);
        Assert.Empty(tile.Groups);
    }

    [Fact]
    public void An_objective_with_no_figures_yet_and_a_lose_objective_make_no_group()
    {
        var lose = "{'type':'ReachRound','result':'lose','complete':false,'reachRound':12}";

        var tile = Goal(Spawn(Axe, "Player"), Live(1, Win("DestroyXObjects") + "," + lose, (Axe, 2)));

        Assert.Equal("no-goal", tile.Availability);
    }

    [Fact]
    public void Kill_all_shows_each_characters_share_of_the_damage_with_the_kills()
    {
        var tile = Goal(
            Spawn(Axe, "Player"),
            Spawn(Zeta, "Player"),
            Live(1, Win("KillAllEnemies", ",'fraction':0.5"), (Axe, 2), (Zeta, 3)),
            Hit(Axe, 6, 0, "g1"),
            Hit(Zeta, 2, 3, "g2"));

        var group = Assert.Single(tile.Groups);
        Assert.Equal(("ok", "kill", "Kill all enemies", "50% of the enemies killed."), (tile.Availability, group.Kind, group.Title, group.Note));
        Assert.Equal(["share", "kills", "damage"], group.Columns.Select(column => column.Key));
        Assert.Equal([0.75, 1, 6], group.Rows.Single(row => row.Id == Axe).Cells);
        Assert.Equal([0.25, 0, 2], group.Rows.Single(row => row.Id == Zeta).Cells);
    }

    [Fact]
    public void Killing_the_bosses_says_the_figures_cover_every_enemy()
    {
        var tile = Goal(Spawn(Axe, "Player"), Live(1, Win("KillAllBosses"), (Axe, 2)));

        var group = Assert.Single(tile.Groups);
        Assert.Equal("Kill the bosses", group.Title);
        Assert.Equal("The figures cover every enemy, not only the bosses.", group.Note);
    }

    [Fact]
    public void Two_kill_objectives_are_one_group()
    {
        var tile = Goal(Spawn(Axe, "Player"), Live(1, Win("KillAllEnemies") + "," + Win("KillAllBosses"), (Axe, 2)));

        Assert.Equal("Kill all enemies", Assert.Single(tile.Groups).Title);
    }

    [Fact]
    public void Loot_counts_what_each_character_picked_up_and_how_far_the_objective_has_got()
    {
        var tile = Goal(
            Spawn(Axe, "Player"),
            Spawn(Zeta, "Player"),
            Live(2, Win("LootX", ",'current':3,'target':5"), (Axe, 2), (Zeta, 3)),
            Looted(Axe),
            Looted(Axe),
            Looted(Zeta));

        var group = Assert.Single(tile.Groups);
        Assert.Equal(("loot", "Loot", "3 of 5 taken."), (group.Kind, group.Title, group.Note));
        Assert.Equal([2.0], group.Rows.Single(row => row.Id == Axe).Cells);
        Assert.Equal([1.0], group.Rows.Single(row => row.Id == Zeta).Cells);
    }

    [Fact]
    public void A_summon_has_a_row_only_when_it_did_something_for_the_goal()
    {
        var segment = Segment(Spawn(Axe, "Player"), Spawn("PupID", "HeroSummon"), Spawn("OwlID", "HeroSummon"), Live(1, Win("LootX", ",'current':0,'target':3"), (Axe, 2)));
        var state = OverlayStateBuilder.Build(segment, rules: null, RulesState.Loading);
        Assert.Contains(state.Tiles.Damage.Rows, row => row.Id == "PupID");

        Assert.Equal([Axe], Assert.Single(state.Tiles.Goal.Groups).Rows.Select(row => row.Id));

        var looted = Segment(Spawn(Axe, "Player"), Spawn("PupID", "HeroSummon"), Live(1, Win("LootX"), (Axe, 2)), Event("SEventActorLooted", "'ActorType':'HeroSummon','ActorClassID':'PupID','Round':1"));
        var rows = OverlayStateBuilder.Build(looted, rules: null, RulesState.Loading).Tiles.Goal.Groups.Single().Rows;
        Assert.Equal([Axe, "PupID"], rows.Select(row => row.Id));
        Assert.Equal([false, true], rows.Select(row => row.IsSummon));
    }

    [Theory]
    [InlineData(",'reachRound':8", 3, "Survive until round 8", "Round 3 of 8.")]
    [InlineData(",'reachRound':5,'countFromActivation':true,'roundActivatedOn':3", 4, "Survive until round 8", "Round 4 of 8.")]
    [InlineData("", 3, "Survive", null)]
    public void Surviving_until_a_round_says_which_round_it_is(string extra, int round, string title, string? note)
    {
        var tile = Goal(Spawn(Axe, "Player"), Live(round, Win("ReachRound", extra), (Axe, 2)));

        var group = Assert.Single(tile.Groups);
        Assert.Equal(("survive", title, note), (group.Kind, group.Title, group.Note));
        Assert.Equal(["prevented", "taken", "healing"], group.Columns.Select(column => column.Key));
    }

    [Fact]
    public void A_goal_that_is_not_revealed_yet_says_so_and_has_no_rows()
    {
        var tile = Goal(Spawn(Axe, "Player"), Corridor, Live(1, Win("ActorReachPosition", ",'positions':[]"), (Axe, 6)));

        var group = Assert.Single(tile.Groups);
        Assert.Equal(("reach", "The goal is not revealed yet."), (group.Kind, group.Note));
        Assert.Empty(group.Rows);
    }

    [Fact]
    public void Reaching_a_hex_shows_the_steps_gained_the_steps_to_go_and_the_round_it_was_reached()
    {
        var goal = Win("ActorReachPosition", ",'positions':[[0,0]],'current':1,'target':2");

        var tile = Goal(
            Spawn(Axe, "Player"),
            Spawn(Zeta, "Player"),
            Corridor,
            Live(1, goal, (Axe, 6), (Zeta, 3)),
            Live(2, goal, (Axe, 4), (Zeta, 0)));

        var group = Assert.Single(tile.Groups);
        Assert.Equal(("reach", "Get to the goal"), (group.Kind, group.Title));
        Assert.StartsWith("1 of 2 at the goal.", group.Note);
        Assert.Equal(["gained", "togo", "round"], group.Columns.Select(column => column.Key));
        Assert.Equal([2.0, 4.0, null], group.Rows.Single(row => row.Id == Axe).Cells);
        Assert.Equal([3.0, 0.0, 2.0], group.Rows.Single(row => row.Id == Zeta).Cells);
    }

    [Fact]
    public void Any_actor_reaching_the_goal_has_its_own_title()
    {
        var tile = Goal(Spawn(Axe, "Player"), Corridor, Live(1, Win("AnyActorReachPosition", ",'positions':[[0,0]]"), (Axe, 6)));

        Assert.Equal("Get a character to the goal", Assert.Single(tile.Groups).Title);
    }
}
