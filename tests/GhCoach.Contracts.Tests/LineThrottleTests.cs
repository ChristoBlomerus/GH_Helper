namespace GhCoach.Contracts.Tests;

/// <summary>
/// The limiter of an ally's pick lines (docs/phase-4-plan.md §4c, decision 4): at most one line per interval, and a change that comes
/// inside the interval is written once it has passed, so the journal ends a burst of picks on the latest one.
/// </summary>
public sealed class LineThrottleTests
{
    private const long Interval = 250;

    [Fact]
    public void Nothing_requested_means_nothing_to_write()
    {
        Assert.False(new LineThrottle(Interval).TryTake(1_000));
    }

    [Fact]
    public void The_first_request_is_written_at_once_and_only_once()
    {
        var throttle = new LineThrottle(Interval);
        throttle.Request();

        Assert.True(throttle.TryTake(1_000));
        Assert.False(throttle.TryTake(1_000));
        Assert.False(throttle.TryTake(9_000));
    }

    [Fact]
    public void A_request_inside_the_interval_waits_for_it_and_is_not_lost()
    {
        var throttle = new LineThrottle(Interval);
        throttle.Request();
        Assert.True(throttle.TryTake(1_000));

        throttle.Request();

        Assert.False(throttle.TryTake(1_100));
        Assert.False(throttle.TryTake(1_249));
        Assert.True(throttle.TryTake(1_250));
    }

    [Fact]
    public void Many_requests_inside_the_interval_make_one_line()
    {
        var throttle = new LineThrottle(Interval);
        throttle.Request();
        Assert.True(throttle.TryTake(1_000));

        for (var i = 0; i < 10; i++)
            throttle.Request();

        Assert.True(throttle.TryTake(1_300));
        Assert.False(throttle.TryTake(1_600));
    }

    [Fact]
    public void A_line_written_by_other_means_settles_what_was_requested_and_starts_the_interval()
    {
        var throttle = new LineThrottle(Interval);
        throttle.Request();

        throttle.Written(1_000);

        Assert.False(throttle.TryTake(1_000));
        throttle.Request();
        Assert.False(throttle.TryTake(1_100));
        Assert.True(throttle.TryTake(1_250));
    }

    [Fact]
    public void A_clock_that_went_back_never_holds_a_line_up()
    {
        var throttle = new LineThrottle(Interval);
        throttle.Request();
        Assert.True(throttle.TryTake(10_000));

        throttle.Request();

        Assert.True(throttle.TryTake(4_000));
    }

    [Fact]
    public void No_interval_writes_every_request()
    {
        var throttle = new LineThrottle(0);
        throttle.Request();
        Assert.True(throttle.TryTake(1_000));

        throttle.Request();

        Assert.True(throttle.TryTake(1_000));
    }

    [Fact]
    public void A_negative_interval_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LineThrottle(-1));
    }
}
