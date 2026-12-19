using WayPoint.Core.Aircraft;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

public sealed class KnownAirportsTests
{
    private static KnownAirports Of(params AirportSeen[] seen)
    {
        var known = new KnownAirports();
        known.Add(seen);
        return known;
    }

    private static AirportSeen Plan(string icao, double lat, double lon, int made = 0) => new(icao, lat, lon, Support.At(made));

    /// <summary>Degrees of latitude: one is 60 nm.</summary>
    private const double Nm = 1.0 / 60;

    [Fact]
    public void The_one_within_5_nm()
    {
        var known = Of(Plan("XEXA", -35, -25));
        Assert.Equal("XEXA", known.At(-35 - 4.9 * Nm, -25));
        Assert.Null(known.At(-35 - 5.1 * Nm, -25));
        Assert.Null(Of().At(-35, -25));
    }

    [Fact]
    public void Two_within_5_nm_give_none()
    {
        var known = Of(Plan("XEXA", -35, -25), Plan("XEXB", -35 + 6 * Nm, -25));
        Assert.Null(known.At(-35 + 2 * Nm, -25));
        Assert.Equal("XEXA", known.At(-35 + 0.9 * Nm, -25));
        Assert.Equal("XEXB", known.At(-35 + 5.1 * Nm, -25));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_plan_made_last_counts_in_whatever_order(bool olderFirst)
    {
        AirportSeen older = Plan("XEXA", 10, 10, 1), newer = Plan("XEXA", -35, -25, 2);
        var oneCall = olderFirst ? Of(older, newer) : Of(newer, older);
        var twoCalls = Of(olderFirst ? older : newer);
        twoCalls.Add([olderFirst ? newer : older]);
        foreach (var known in new[] { oneCall, twoCalls })
        {
            Assert.Equal((-35d, -25d), known.PositionOf("XEXA"));
            Assert.Null(known.At(10, 10));
        }
    }

    [Fact]
    public void The_180th_meridian_is_no_gap() => Assert.Equal("XEXA", Of(Plan("XEXA", 0, 179.99)).At(0, -179.99));

    [Fact]
    public void A_code_Start_would_refuse_is_not_known()
    {
        var known = Of(Plan("XE1", -35, -25), Plan("xexa", -35, -25), Plan("XEXAA", -35, -25));
        Assert.Null(known.At(-35, -25));
    }
}
