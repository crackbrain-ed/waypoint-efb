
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
        Assert.Equal(Page + "XEXA%20XAMPL1A%20XAAAB%20DCT%20XAAAC%20XAAAD%20XAAAE%20XAMPL2B%20XEXB", ChartsLink.Of(Plan));
        Assert.Equal(Page + "XEXA%20XAAAB%2FN0450F350%20A%26B%20XEXB", ChartsLink.Of(Plan with { Route = " XAAAB/N0450F350 A&B " }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_a_route_text_it_holds_the_two_airports(string? route) =>
        Assert.Equal(Page + "XEXA%20XEXB", ChartsLink.Of(Plan with { Route = route }));

    [Fact]
    public void Without_both_airports_there_is_none()
    {
        Assert.Null(ChartsLink.Of(Plan with { Destination = new("", null, null) }));
        Assert.Null(ChartsLink.Of(Plan with { Origin = new(" ", null, null) }));
    }
}
