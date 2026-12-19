using GhCoach.Engine.Journal;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The Key moments tile: the moments, their sentences, the top three and the newest (docs/phase-4-review-plan.md §4k, K5).</summary>
public sealed class MomentsTileBuilderTests
{
    private const string Axe = "AxeID";
    private const string Healer = "HealerID";
    private const string Ooze = "OozeID";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Event(string type, string fields) => J($"{{'v':1,'kind':'event','data':{{'$type':'{type}',{fields}}}}}");

    private static string Line(int round, string phase = "ActionSelection") =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':{round},'players':[],'heroSummons':[],'monsters':[]}}");

    private static string Healed(string target, int amount, int health, int round, string healer = Healer) =>
        Event("SEventActorHealed", $"'ActorClassID':'{target}','ActorType':'Player','ActorGuid':'{target}-guid','ActedOnByClassID':'{healer}','HealAmount':{amount},'Health':{health},'Round':{round}");

    private static string HurtAxe(int health, int round, int taken = 3, int shielded = 0) =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{Axe}','ActorType':'Player','ActorGuid':'{Axe}-guid','ActedOnByClassID':'{Ooze}','ActedOnType':'Enemy','DamageTaken':{taken},'Shielded':{shielded},'CauseOfDamage':'EnemyAttack','Health':{health},'Round':{round}");

    private static string AxeHitsOoze(int round, int taken = 5, int health = 3) =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{Ooze}','ActorType':'Enemy','ActorGuid':'o1','ActedOnByClassID':'{Axe}','ActedOnType':'Player','DamageTaken':{taken},'CauseOfDamage':'PlayerAttack','Health':{health},'Round':{round},'PlayedThisRound':true");

    private static string Died(string classId, string cause, int round) =>
        Event("SEventActor", $"'ActorSubType':'ActorOnDeath','ActorType':'Player','ActorClassID':'{classId}','CauseOfDeath':'{cause}','Round':{round}");

    private static ScenarioSegment Segment(params string[] lines)
    {
        var segmenter = new ScenarioSegmenter();
        foreach (var entry in JournalReader.Read(lines).Events)
            segmenter.Add(entry);
        return segmenter.Current!;
    }

    private static MomentsTile Moments(params string[] lines) =>
        OverlayStateBuilder.Build(Segment(lines), rules: null, RulesState.Loading).Tiles.Moments;

    [Fact]
    public void A_heal_that_kept_someone_in_is_a_moment_in_a_sentence_with_what_they_did_after()
    {
        var tile = Moments(Healed(Axe, 7, 9, round: 3), HurtAxe(health: 2, round: 3, taken: 7), AxeHitsOoze(round: 4, taken: 5), Line(5));

        var moment = Assert.Single(tile.All);

        Assert.Equal(("kept-in", 3, "health", 7.0, Healer), (moment.Kind, moment.Round, moment.Unit, moment.Size, moment.ClassId));
        Assert.Equal("HealerID healed AxeID for 7, which kept them in: AxeID dealt 5 after", moment.Text);
    }

    [Fact]
    public void A_self_heal_is_said_without_a_second_name()
    {
        var tile = Moments(Healed(Axe, 7, 9, round: 3, healer: Axe), HurtAxe(health: 2, round: 3, taken: 7));

        Assert.Equal("AxeID healed themself for 7 and stayed in", Assert.Single(tile.All).Text);
    }

    [Fact]
    public void An_exhaustion_says_how_it_came_about()
    {
        var tile = Moments(Died(Axe, "NoMoreCards", round: 6), Died(Healer, "Damage", round: 7), Died("PlagueID", "Other", round: 8));

        Assert.Equal(["AxeID was exhausted: out of cards", "HealerID was exhausted by damage", "PlagueID was exhausted"], tile.All.Select(moment => moment.Text));
    }

    [Fact]
    public void A_shield_that_saved_someone_has_its_own_sentence()
    {
        var tile = Moments(HurtAxe(health: 2, round: 3, taken: 2, shielded: 6));

        var moment = Assert.Single(tile.All);

        Assert.Equal(("shield", "A shield took 6 off a hit that would have downed AxeID"), (moment.Kind, moment.Text));
    }

    [Fact]
    public void The_top_three_are_the_biggest_with_those_sized_in_win_chance_first()
    {
        var tile = Moments(
            HurtAxe(health: 2, round: 1, taken: 2, shielded: 6),
            HurtAxe(health: 1, round: 2, taken: 2, shielded: 9),
            HurtAxe(health: 3, round: 3, taken: 2, shielded: 7),
            HurtAxe(health: 2, round: 4, taken: 2, shielded: 5));

        Assert.Equal(4, tile.All.Length);
        Assert.Equal([9.0, 7.0, 6.0], tile.Top.Select(moment => moment.Size));
        Assert.Equal([1, 2, 3, 4], tile.All.Select(moment => moment.Round));
    }

    [Fact]
    public void The_newest_moment_is_shown_while_it_is_from_the_round_under_way_or_the_one_before()
    {
        var recent = Moments(HurtAxe(health: 2, round: 5, taken: 2, shielded: 6), Line(6));
        var stale = Moments(HurtAxe(health: 2, round: 3, taken: 2, shielded: 6), Line(6));

        Assert.Equal(5, recent.Newest?.Round);
        Assert.Null(stale.Newest);
    }

    [Fact]
    public void Without_the_rules_data_the_tile_says_why_the_win_chance_has_no_part_in_it_and_has_no_timeline()
    {
        var tile = Moments(HurtAxe(health: 2, round: 3, taken: 2, shielded: 6));

        Assert.Equal("loading", tile.Availability);
        Assert.Empty(tile.Series);
    }

    [Fact]
    public void A_scenario_with_nothing_remarkable_in_it_has_an_empty_tile()
    {
        var tile = Moments(AxeHitsOoze(round: 2), Line(2));

        Assert.Empty(tile.All);
        Assert.Empty(tile.Top);
        Assert.Null(tile.Newest);
    }
}
