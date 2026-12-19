using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class PinAttemptsTests
{
    private readonly ManualClock _clock = new();
    private PinAttempts Make() => new(_clock);

    private static void Fail(PinAttempts a, string from, int times)
    {
        for (var i = 0; i < times; i++) a.Failed(from);
    }

    [Fact]
    public void The_fifth_failure_waits_a_minute_and_each_further_one_doubles_up_to_the_cap()
    {
        var a = Make();
        for (var i = 1; i < PinAttempts.FreeTries; i++) Assert.Equal(0, a.Failed("a"));
        Assert.Equal(0, a.WaitSeconds("a"));
        Assert.Equal(60, a.Failed("a"));
        Assert.Equal(60, a.WaitSeconds("a"));
        Assert.Equal(120, a.Failed("a"));
        Assert.Equal(240, a.Failed("a"));
        Assert.Equal(480, a.Failed("a"));
    }

    [Fact]
    public void The_wait_is_capped_at_an_hour()
    {
        var a = Make();
        var last = 0;
        for (var i = 0; i < 19; i++) last = a.Failed("a");
        Assert.Equal(PinAttempts.Cap, last);
        Assert.Equal(PinAttempts.Cap, a.WaitSeconds("a"));
    }

    [Fact]
    public void Addresses_are_counted_apart()
    {
        var a = Make();
        Fail(a, "a", 5);
        Assert.Equal(60, a.WaitSeconds("a"));
        Assert.Equal(0, a.WaitSeconds("b"));
    }

    [Fact]
    public void A_success_frees_only_its_own_address()
    {
        var a = Make();
        Fail(a, "a", 5);
        Fail(a, "b", 5);
        a.Succeeded("a");
        Assert.Equal(0, a.WaitSeconds("a"));
        Assert.Equal(60, a.WaitSeconds("b"));
    }

    [Fact]
    public void The_wait_ends_with_time()
    {
        var a = Make();
        Fail(a, "a", 5);
        _clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(0, a.WaitSeconds("a"));
    }

    [Fact]
    public void Twenty_failures_from_many_addresses_make_every_address_wait_until_reset()
    {
        var a = Make();
        for (var i = 0; i < PinAttempts.Backstop - 1; i++) a.Failed($"ip{i}");
        Assert.Equal(0, a.WaitSeconds("fresh"));
        a.Failed("last");
        Assert.Equal(PinAttempts.BackstopWait, a.WaitSeconds("fresh"));
        a.Succeeded("ip1");
        Assert.Equal(PinAttempts.BackstopWait, a.WaitSeconds("fresh"));
        a.ResetAll();
        Assert.Equal(0, a.WaitSeconds("fresh"));
        Assert.Equal(0, a.WaitSeconds("last"));
    }

    [Fact]
    public void An_address_quiet_for_a_day_is_forgotten()
    {
        var a = Make();
        Fail(a, "a", 5);
        _clock.Advance(TimeSpan.FromHours(25));
        a.Failed("other");
        // Forgotten: counting starts again, so four more failures are free.
        for (var i = 0; i < 4; i++) Assert.Equal(0, a.Failed("a"));
    }
}
