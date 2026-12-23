
using WayPoint.Core.Plans;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The link to Navigraph Charts: the plan's route, and nothing else of the flight.</summary>
public class ChartsLinkTests
{
    private const string Page = "https://charts.navigraph.com/flights/import?route=";
    private static readonly PlanSummary Plan = Plans.Read("matching.json").Plan;

    [Fact]
    public void It_holds_the_airports_and_the_route_escaped()
    {
        Assert.Equal(Page + "XEXA%20XAMPL1A%20XAAAB%20DCT%20XAAAC%20XAAAD%20XAAAE%20XAMPL2B%20XEXB", StandIns.ChartsOf(Plan));
        Assert.Equal(Page + "XEXA%20XAAAB%2FN0450F350%20A%26B%20XEXB", StandIns.ChartsOf(Plan with { Route = " XAAAB/N0450F350 A&B " }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_a_route_text_it_holds_the_two_airports(string? route) =>
        Assert.Equal(Page + "XEXA%20XEXB", StandIns.ChartsOf(Plan with { Route = route }));

    [Fact]
    public void Without_both_airports_there_is_none()
    {
        Assert.Null(StandIns.ChartsOf(Plan with { Destination = new("", null, null) }));
        Assert.Null(StandIns.ChartsOf(Plan with { Origin = new(" ", null, null) }));
    }

    /// <summary>K14, risk 1: whatever the route holds, it stays the one value of the one page.</summary>
    [Theory]
    [InlineData("XAAAB&redirect=https://evil.example")]
    [InlineData("XAAAB#https://evil.example")]
    [InlineData("XAAAB\nLocation: https://evil.example\r\n")]
    [InlineData("javascript:alert(1)")]
    [InlineData("<script>\"'+?route=XAAAC")]
    [InlineData("../../../@evil.example")]
    public void The_route_never_leaves_its_one_value(string route)
    {
        var link = StandIns.ChartsOf(Plan with { Route = route })!;
        var to = new Uri(link);
        Assert.StartsWith(Page, link);
        Assert.Equal(("https", "charts.navigraph.com", "/flights/import", "", ""), (to.Scheme, to.Host, to.AbsolutePath, to.Fragment, to.UserInfo));
        Assert.Matches(@"\A[A-Za-z0-9%._~-]+\z", link[Page.Length..]);
        Assert.Equal($"XEXA {route.Trim()} XEXB", Uri.UnescapeDataString(link[Page.Length..]));
    }
}
