using GhCoach.Engine.Advisor.Review;
using GhCoach.Host.State;

namespace GhCoach.Host.Tests.State;

/// <summary>The judged moments the host holds for the scenarios it is reading (docs/phase-4-plan.md §4f).</summary>
public sealed class ReviewStoreTests
{
    private const string File = "journal-1.ndjson";

    private static MomentKey Key(int round, string kind = ReviewKind.Choice) => new(round, "KnightID", kind);

    private static ReviewMoment Moment(MomentKey key, double advised = 2, double played = 1) =>
        ReviewMoments.Judge(key, new ReviewSide("advice", [], null, null, advised), new ReviewSide("played", [], null, null, played), 2, 3);

    [Fact]
    public void A_scenario_with_nothing_judged_is_an_empty_snapshot()
    {
        var snapshot = new ReviewStore().Of(File, 1);

        Assert.Empty(snapshot.Moments);
        Assert.Equal(0, snapshot.Pending);
        Assert.Empty(new ReviewStore().Of(null, 1).Moments);
    }

    [Fact]
    public void A_moment_put_is_in_the_snapshot_of_its_scenario_only()
    {
        var store = new ReviewStore();

        Assert.True(store.Put(File, 1, Key(1), Moment(Key(1))));

        Assert.Single(store.Of(File, 1).Moments);
        Assert.Empty(store.Of(File, 2).Moments);
        Assert.Empty(store.Of("journal-2.ndjson", 1).Moments);
    }

    [Fact]
    public void Putting_a_moment_again_replaces_it_and_says_whether_anything_changed()
    {
        var store = new ReviewStore();
        var first = Moment(Key(1));
        store.Put(File, 1, Key(1), first);

        Assert.False(store.Put(File, 1, Key(1), first));
        Assert.True(store.Put(File, 1, Key(1), Moment(Key(1), advised: 5)));
        Assert.Equal(5, Assert.Single(store.Of(File, 1).Moments).Advised.Score);
    }

    [Fact]
    public void A_moment_that_could_not_be_judged_is_done_but_not_shown()
    {
        var store = new ReviewStore();

        store.Put(File, 1, Key(1), null);

        Assert.True(store.IsDone(File, 1, Key(1)));
        Assert.False(store.IsDone(File, 1, Key(2)));
        Assert.Empty(store.Of(File, 1).Moments);
    }

    [Fact]
    public void The_pending_count_is_kept_and_a_change_is_reported()
    {
        var store = new ReviewStore();

        Assert.True(store.SetPending(File, 1, 3));
        Assert.False(store.SetPending(File, 1, 3));
        Assert.Equal(3, store.Of(File, 1).Pending);
    }

    [Fact]
    public void Only_the_latest_two_scenarios_of_a_file_are_kept()
    {
        var store = new ReviewStore();
        store.Put(File, 1, Key(1), Moment(Key(1)));
        store.Put(File, 2, Key(1), Moment(Key(1)));

        store.Put(File, 3, Key(1), Moment(Key(1)));

        Assert.Empty(store.Of(File, 1).Moments);
        Assert.Single(store.Of(File, 2).Moments);
        Assert.Single(store.Of(File, 3).Moments);
    }
}
