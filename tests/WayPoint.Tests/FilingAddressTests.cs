using WayPoint.Core.Network;
using WayPoint.Core.Pages;

namespace WayPoint.Tests;

public sealed class FilingAddressTests
{
    [Theory]
    [InlineData("https://my.vatsim.net/pilots/flightplan?raw=invented")]
    [InlineData("https://MY.VATSIM.NET/pilots/flightplan")]
    public void The_filing_page_is_taken(string link) => Assert.NotNull(FilingAddress.Parse(link));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://my.vatsim.net/pilots/flightplan")]
    [InlineData("https://example.org/pilots/flightplan")]
    [InlineData("https://my.vatsim.net.example.org/pilots/flightplan")]
    [InlineData("https://someone@my.vatsim.net/pilots/flightplan")]
    [InlineData("https://my.vatsim.net:8443/pilots/flightplan")]
    [InlineData("https://my.vatsim.net/pilots/other")]
    [InlineData("https://my.vatsim.net/pilots/flightplan/../other")]
    [InlineData("file:///C:/pilots/flightplan")]
    [InlineData("/pilots/flightplan")]
    [InlineData("https://auth.vatsim.net/pilots/flightplan")]
    public void Anything_else_is_nothing(string? link) => Assert.Null(FilingAddress.Parse(link));

    [Fact]
    public void The_window_may_show_the_site_and_the_sign_in_host_only()
    {
        var rules = FilingAddress.Site.Rules;
        Assert.Equal(PageVerdict.Load, rules.Page(new("https://my.vatsim.net/pilots/flightplan"), false));
        Assert.Equal(PageVerdict.Load, rules.Page(new("https://auth.vatsim.net/login"), false));
        Assert.Equal(PageVerdict.Refuse, rules.Page(new("https://auth-dev.vatsim.net/login"), false));
        Assert.Equal(PageVerdict.Refuse, rules.Page(new("http://my.vatsim.net/pilots/flightplan"), false));
    }

    [Fact]
    public void A_link_beyond_the_cap_is_nothing()
    {
        const string start = "https://my.vatsim.net/pilots/flightplan?raw=";
        Assert.NotNull(FilingAddress.Parse(start + new string('a', 8192 - start.Length)));
        Assert.Null(FilingAddress.Parse(start + new string('a', 8193 - start.Length)));
    }
}
