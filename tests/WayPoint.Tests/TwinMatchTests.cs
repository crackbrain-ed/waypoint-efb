using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using Xunit;

namespace WayPoint.Tests;

public class TwinMatchTests
{
    private static readonly DateTimeOffset Off = new(2026, 1, 10, 10, 3, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = new(2026, 1, 20, 12, 0, 0, TimeSpan.Zero);

    private static RealFlightSummary Real(string flight, int h, int m, bool takeOff = true) =>
        new("id" + flight, flight, null, "XTWN", null, "XEXA", "XEXB",
            takeOff ? new DateTimeOffset(2026, 1, 10, h, m, 0, TimeSpan.Zero) : null, null, null, null, null, null);

    [Fact]
    public void The_planned_day_comes_first_then_one_day_back_at_a_time()
    {
        var days = TwinMatch.Days(Off, Later);
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero), days[0].From);
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 23, 59, 59, TimeSpan.Zero), days[0].To);
        Assert.Equal(new DateTimeOffset(2026, 1, 9, 0, 0, 0, TimeSpan.Zero), days[1].From);
    }

    [Fact]
    public void No_more_than_fourteen_days_back()
    {
        var days = TwinMatch.Days(Off, Later);
        Assert.Equal(15, days.Count);
        Assert.Equal(new DateTimeOffset(2025, 12, 27, 0, 0, 0, TimeSpan.Zero), days[^1].From);
    }

    [Fact]
    public void A_day_after_now_is_not_asked()
    {
        var days = TwinMatch.Days(Off.AddDays(2), Off);
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero), days[0].From);
        Assert.Equal(15 - 2, days.Count);
    }

    [Fact]
    public void Today_is_clamped_to_now()
    {
        var now = new DateTimeOffset(2026, 1, 10, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(now, TwinMatch.Days(Off, now)[0].To);
        Assert.Equal(new DateTimeOffset(2026, 1, 9, 23, 59, 59, TimeSpan.Zero), TwinMatch.Days(Off, now)[1].To);
    }

    [Fact]
    public void Closest_by_time_of_day_among_several() =>
        Assert.Equal("C", TwinMatch.Closest([Real("A", 6, 0), Real("B", 9, 55), Real("C", 10, 11), Real("D", 22, 0)], Off.AddMinutes(4))!.Flight);

    [Fact]
    public void A_tie_goes_to_the_earlier_take_off() =>
        Assert.Equal("B", TwinMatch.Closest([Real("C", 10, 11), Real("B", 9, 55)], Off)!.Flight);

    [Fact]
    public void A_flight_without_take_off_is_not_picked()
    {
        Assert.Equal("B", TwinMatch.Closest([Real("A", 10, 3, takeOff: false), Real("B", 6, 0)], Off)!.Flight);
        Assert.Null(TwinMatch.Closest([Real("A", 10, 3, takeOff: false)], Off));
    }
}
