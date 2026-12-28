using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The turns judged for the team that the host holds for the scenarios it is reading (docs/phase-4-play-plan.md §4p, part A).</summary>
public sealed class TeamStoreTests
{
    private const string File = "journal-1.ndjson";

    private static MomentKey Key(int round, string classId = "KnightID") => new(round, classId, ReviewKind.Turn);

    private static TeamJudgement Judgement(MomentKey key, double gain = 1, double possible = 2) =>
        new(key, "played", "best", gain, possible, OwnGain: 0, Cost: possible - gain, Selfish: false);

    [Fact]
    public void A_scenario_with_nothing_judged_is_an_empty_snapshot()
    {
        var snapshot = new TeamStore().Of(File, 1);

        Assert.Empty(snapshot.Judgements);
        Assert.Equal(0, snapshot.Pending);
        Assert.Empty(new TeamStore().Of(null, 1).Judgements);
    }

    [Fact]
    public void A_judgement_put_is_in_the_snapshot_of_its_scenario_only()
    {
        var store = new TeamStore();

        Assert.True(store.Put(File, 1, Key(1), Judgement(Key(1))));

        Assert.Single(store.Of(File, 1).Judgements);
        Assert.Empty(store.Of(File, 2).Judgements);
        Assert.Empty(store.Of("journal-2.ndjson", 1).Judgements);
    }

    [Fact]
    public void Putting_a_judgement_again_replaces_it_and_says_whether_anything_changed()
    {
        var store = new TeamStore();
        var first = Judgement(Key(1));
        store.Put(File, 1, Key(1), first);

        Assert.False(store.Put(File, 1, Key(1), first));
        Assert.True(store.Put(File, 1, Key(1), Judgement(Key(1), gain: 2)));
        Assert.Equal(2, Assert.Single(store.Of(File, 1).Judgements).Gain);
    }

    [Fact]
    public void Two_characters_in_the_same_round_are_two_judgements()
    {
        var store = new TeamStore();

        store.Put(File, 1, Key(1, "KnightID"), Judgement(Key(1, "KnightID")));
        store.Put(File, 1, Key(1, "RogueID"), Judgement(Key(1, "RogueID")));

        Assert.Equal(2, store.Of(File, 1).Judgements.Length);
    }

    [Fact]
    public void A_turn_that_could_not_be_judged_is_done_but_not_shown()
    {
        var store = new TeamStore();

        store.Put(File, 1, Key(1), null);

        Assert.True(store.IsDone(File, 1, Key(1)));
        Assert.False(store.IsDone(File, 1, Key(2)));
        Assert.Empty(store.Of(File, 1).Judgements);
    }

    [Fact]
    public void The_pending_count_is_kept_and_a_change_is_reported()
    {
        var store = new TeamStore();

        Assert.True(store.SetPending(File, 1, 3));
        Assert.False(store.SetPending(File, 1, 3));
        Assert.Equal(3, store.Of(File, 1).Pending);
    }

    [Fact]
    public void Only_the_latest_two_scenarios_of_a_file_are_kept()
    {
        var store = new TeamStore();
        store.Put(File, 1, Key(1), Judgement(Key(1)));
        store.Put(File, 2, Key(1), Judgement(Key(1)));

        store.Put(File, 3, Key(1), Judgement(Key(1)));

        Assert.Empty(store.Of(File, 1).Judgements);
        Assert.Single(store.Of(File, 2).Judgements);
        Assert.Single(store.Of(File, 3).Judgements);
    }
}
