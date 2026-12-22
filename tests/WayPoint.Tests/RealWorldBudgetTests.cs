using WayPoint.Core.RealWorld;
using Xunit;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class RealWorldBudgetTests
{
    [Fact]
    public void A_call_that_would_cross_the_ceiling_is_refused_before_it_is_made()
    {
        Assert.Null(RealWorldBudget.Keyed(1970, 2000, KeyedCall.Light, null, T0));
        Assert.Equal("ceiling", RealWorldBudget.Keyed(1971, 2000, KeyedCall.Light, null, T0)!.Why);
        Assert.Null(RealWorldBudget.Keyed(1960, 2000, KeyedCall.Track, null, T0));
        Assert.Equal("ceiling", RealWorldBudget.Keyed(1961, 2000, KeyedCall.Track, null, T0)!.Why);
        Assert.True(RealWorldBudget.CeilingReached(1971, 2000));
        Assert.False(RealWorldBudget.CeilingReached(0, 2000));
    }

    [Fact]
    public void Usage_is_never_refused_by_the_ceiling() =>
        Assert.Null(RealWorldBudget.Keyed(5000, 1, KeyedCall.Usage, null, T0));

    [Fact]
    public void The_month_rolls_over_at_utc_midnight_on_the_first()
    {
        var last = new DateTimeOffset(2026, 1, 31, 23, 59, 59, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), RealWorldBudget.Month(last));
        Assert.Equal(new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero), RealWorldBudget.Month(last.AddSeconds(1)));
        Assert.Equal(new DateTimeOffset(2026, 1, 31, 0, 0, 0, TimeSpan.Zero), RealWorldBudget.Day(last));
    }

    [Fact]
    public void The_500th_adsb_call_is_the_last_of_the_day()
    {
        Assert.Null(RealWorldBudget.Free(499, null, T0));
        Assert.Equal("dailyLimit", RealWorldBudget.Free(500, null, T0)!.Why);
    }

    [Fact]
    public void A_hold_refuses_until_its_time_and_not_after()
    {
        var until = T0.AddSeconds(30);
        Assert.Equal(("rateLimited", (DateTimeOffset?)until), RealWorldBudget.Keyed(0, 2000, KeyedCall.Light, until, T0) is { } r ? (r.Why, r.Until) : default);
        Assert.Null(RealWorldBudget.Keyed(0, 2000, KeyedCall.Light, until, until));
        Assert.Equal("rateLimited", RealWorldBudget.Free(0, until, T0)!.Why);
    }

    [Fact]
    public void Older_than_thirty_days_costs_three_per_flight()
    {
        Assert.Equal(4, CreditCosts.Actual(KeyedCall.Light, 2, false));
        Assert.Equal(6, CreditCosts.Actual(KeyedCall.Light, 2, true));
        Assert.Equal(1, CreditCosts.Actual(KeyedCall.Light, 0, false));
        Assert.Equal(3, CreditCosts.Actual(KeyedCall.Full, 1, false));
        Assert.Equal(40, CreditCosts.Actual(KeyedCall.Track, 1, false));
        Assert.Equal(0, CreditCosts.Actual(KeyedCall.Usage, 1, false));
    }
}
