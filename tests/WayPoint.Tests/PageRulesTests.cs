using WayPoint.Core.Pages;
using WayPoint.Core.Plans;

namespace WayPoint.Tests;

public class PageRulesTests
{
    private static readonly PageRules Real = Plugins.SimBriefPlugged.Place(new("f1", SimBriefAddress.Planning, [], false, null!) { On = Plugins.SimBriefPlugged.Making })!.Rules;
    private static readonly PageRules Local = new([new Uri("http://127.0.0.1:5123")]);

    [Theory]
    [InlineData("https://dispatch.simbrief.com/options/custom?orig=XEXA", false, PageVerdict.Load)]
    [InlineData("https://www.simbrief.com/x", false, PageVerdict.Load)]
    [InlineData("https://identity.api.navigraph.com/login", false, PageVerdict.Load)]
    [InlineData("https://example.invalid/", true, PageVerdict.Browser)]
    [InlineData("https://example.invalid/", false, PageVerdict.Refuse)]
    [InlineData("https://dispatch.simbrief.com.example/", true, PageVerdict.Refuse)]
    [InlineData("https://dispatch.simbrief.com./", true, PageVerdict.Refuse)]
    [InlineData("https://dispatch.simbrief.com:8443/", true, PageVerdict.Refuse)]
    [InlineData("https://user@dispatch.simbrief.com/", true, PageVerdict.Refuse)]
    [InlineData("http://dispatch.simbrief.com/", true, PageVerdict.Refuse)]
    [InlineData("file:///C:/x.html", true, PageVerdict.Refuse)]
    [InlineData("data:text/html,x", true, PageVerdict.Refuse)]
    [InlineData("blob:https://dispatch.simbrief.com/x", true, PageVerdict.Refuse)]
    [InlineData("javascript:alert(1)", true, PageVerdict.Refuse)]
    [InlineData("custom:thing", true, PageVerdict.Refuse)]
    [InlineData("about:blank", true, PageVerdict.Refuse)]
    public void A_top_page(string address, bool clicked, PageVerdict verdict) => Assert.Equal(verdict, Real.Page(new Uri(address), clicked));

    [Theory]
    [InlineData("https://captcha.example.invalid/frame", true, false)]
    [InlineData("about:blank", true, false)]
    [InlineData("about:srcdoc", true, false)]
    [InlineData("http://example.invalid/", false, false)]
    [InlineData("data:text/html,x", false, false)]
    [InlineData("http://127.0.0.1:5123/frame", false, true)]
    public void A_frame(string address, bool real, bool local) =>
        Assert.Equal((real, local), (Real.Frame(new Uri(address)), Local.Frame(new Uri(address))));

    [Fact]
    public void Only_local_rules_are_local_only() => Assert.Equal((false, true), (Real.LocalOnly, Local.LocalOnly));

    [Theory]
    [InlineData("http://example.invalid/")]
    [InlineData("http://localhost:5000/")]
    [InlineData("https://example.invalid:8443/")]
    public void Other_origins_are_refused(string origin) => Assert.Throws<ArgumentException>(() => new PageRules([new Uri(origin)]));

    [Theory]
    [InlineData(true, false, false, true, true, false, true)]
    [InlineData(false, false, false, true, true, false, false)]
    [InlineData(true, true, false, true, true, false, false)]
    [InlineData(true, false, true, true, true, false, false)]
    [InlineData(true, false, false, false, true, false, false)]
    [InlineData(true, false, false, true, false, false, false)]
    [InlineData(true, false, false, true, true, true, false)]
    public void Clicked_by_the_pilot(bool user, bool redirected, bool own, bool front, bool input, bool acted, bool clicked) =>
        Assert.Equal(clicked, PageRules.ByThePilot(user, redirected, own, front, input, acted));
}
