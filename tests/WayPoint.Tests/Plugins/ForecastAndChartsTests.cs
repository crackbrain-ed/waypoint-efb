using System.Net;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Weather;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>K14: the two roles, and what the core makes of a plugin that is missing, wrong or failing.</summary>
public sealed class ForecastAndChartsTests
{
    private static readonly PlanSummary Plan = WayPoint.Tests.Plans.Read("matching.json").Plan;

    private static IPlugin Linking(Func<object?> link, params string[] hosts) => Whatever.Make(Manifested("pages", PluginKind.Network) with { LinkHosts = [.. hosts] }, _ => link());

    private static string? Of(IPlugin plugin, out bool settled) => ChartsLink.Of(Plan, Started([plugin]).Registry.Filler<ICharts>(), out settled);

    [Fact]
    public void Without_a_charts_plugin_or_with_a_failing_one_there_is_no_link()
    {
        Assert.Null(Started([new TestPlugin(Manifested("other"))]).Registry.Filler<ICharts>());
        Assert.Null(ChartsLink.Of(Plan, null, out var settled));
        Assert.True(settled);
        Assert.Null(Of(Linking(() => throw new InvalidOperationException(), "one.example"), out settled));
        // It is asked again: once is no answer.
        Assert.False(settled);
        Assert.Null(Of(Linking(() => Answer.NotGiven<string>(), "one.example"), out settled));
        Assert.True(settled);
    }

    /// <summary>K14.1. The view is made with every look at the flight; the link once for a plan.</summary>
    [Fact]
    public void The_plan_has_a_link_with_the_plugin_and_none_without_it()
    {
        PlanView View(PluginRegistry? registry)
        {
            const string id = "0123456789abcdef0123";
            var flow = new PlanFlow(id, new(WayPoint.Core.Setup.Tools.SimBriefOffline, "XEXA", "XEXB", Support.At(0)), [], plugins: registry);
            flow.Read(WayPoint.Tests.Plans.Read("matching.json", SimBriefAddress.StaticId(id)), Support.At(40));
            for (var i = 0; i < 5; i++) _ = flow.Plan;
            return flow.Plan!;
        }
        Assert.Equal(StandIns.ChartsOf(Plan), View(Support.BuiltIns()).Charts);
        Assert.Null(View(null).Charts);
        Assert.Null(View(Started([new TestPlugin(Manifested("other"))]).Registry).Charts);
        var asked = 0;
        Assert.Equal("https://one.example/", View(Started([Linking(() => { asked++; return Answer.Of("https://one.example/"); }, "one.example")]).Registry).Charts);
        Assert.Equal(1, asked);
    }

    /// <summary>Risk 1: a link is given to the pilot only on the host the plugin declared for it.</summary>
    [Theory]
    [InlineData("https://one.example/a?b=c", true)]
    [InlineData("http://one.example/", false)]
    [InlineData("https://one.example.evil.example/", false)]
    [InlineData("https://one.example@evil.example/", false)]
    [InlineData("https://user@one.example/", false)]
    [InlineData("https://one.example:8443/", false)]
    [InlineData("https://one.example/ a", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("//one.example/", false)]
    [InlineData("", false)]
    public void A_link_that_leads_anywhere_else_is_none(string link, bool taken) =>
        Assert.Equal(taken ? link : null, Of(Linking(() => Answer.Of(link), "one.example"), out _));

    [Fact]
    public void A_host_for_links_is_a_plain_host_of_one_plugin_alone()
    {
        var good = Manifested("one", PluginKind.Network) with { LinkHosts = ["one.example"] };
        Assert.Null(ManifestCheck.Refuse(good));
        foreach (var bad in new[] { "https://one.example", "One.example", "127.0.0.1", "", null! }) Assert.NotNull(ManifestCheck.Refuse(good with { LinkHosts = [bad] }));
        Assert.NotNull(ManifestCheck.Refuse(good with { LinkHosts = ["one.example", "one.example"] }));
        Assert.NotNull(ManifestCheck.Refuse(good with { LinkHosts = null! }));
        var (registry, _) = Started([new TestPlugin(good), new TestPlugin(good with { Id = "two" })]);
        Assert.Equal([false, true], registry.All.Select(p => p.Trouble is not null));
    }

    [Fact]
    public async Task A_forecast_that_fails_was_not_read()
    {
        var failing = Started([Whatever.Make(Manifested("one", PluginKind.Network), _ => throw new InvalidOperationException())]).Registry.Filler<IForecast>()!;
        var said = await failing.AskAsync((p, ct) => p.ReadAsync(["XEXB"], Support.At(0), ct), default);
        Assert.Equal(new(null, null, false, Support.At(0)), RealWeatherRead.Of(said, ["XEXB"], Support.At(0)));
    }

    /// <summary>What a plugin gives beside what was asked, or that is no code of weather, goes no further.</summary>
    [Fact]
    public void Only_airports_asked_for_and_known_codes_are_taken()
    {
        AirportForecast One(string airport) => new(airport, null, [new(ForecastKind.Main, Support.At(0), Support.At(60), ["<script>", "TS", "TS", "-RA"], null)]);
        var read = RealWeatherRead.Of(Answer.Of(new WeatherToCome([One("XEXB"), One("XEXC")], null, true)), ["XEXB"], Support.At(0));
        Assert.Equal(["TS", "-RA"], Assert.Single(Assert.Single(read.Forecasts!).Parts).Weather);
        // Without a list "none" is never said.
        Assert.False(read.AllWarnings);
    }

    /// <summary>Each of the three answers keeps its own time: the usual limit of a call does not end the second or third.</summary>
    [Fact]
    public async Task A_call_that_waits_for_answers_from_outside_has_their_time_on_top()
    {
        var clock = new ManualClock();
        var done = new TaskCompletionSource<Answer<WeatherToCome>>();
        var part = Started([Whatever.Make(Manifested("one", PluginKind.Network), _ => done.Task)], clock: clock).Registry.Filler<IForecast>()!;
        var usual = PluginOutside.Limit * IForecast.MostCalls + new PluginLimits().Elsewhere;
        var asked = part.AskAsync((p, ct) => p.ReadAsync([], Support.At(0), ct), default, outsideCalls: IForecast.MostCalls);
        clock.Advance(usual - TimeSpan.FromSeconds(1));
        Assert.False(asked.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.False((await asked).Known);
    }
}
