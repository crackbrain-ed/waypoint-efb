using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reflection;
using WayPoint.App;
using WayPoint.Core.Events;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins.Vatsim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K18: the reading half as a role. The invented network runs through the same core, and no network's answer is taken as it is.</summary>
public sealed class ExampleNetTests
{
    private const string Mine = "AB1234";
    private static readonly MemberId Id = MemberId.Parse(Mine)!;
    private const string Route = "XEXA>XEXB>XEXC>25000>XTWN>XAAAB XAAAC XAAAD XAAAE";

    private static string Online(DateTimeOffset at) => $"""
        made|{at:O}
        pilot|CD5678|XOTHER9|2000|1000|{Route}
        pilot|{Mine}|XAMPLE1|2000|4021|{Route}
        station|Tower XEXA|120.500
        station|Area XEXX|128.000
        station|Company XEXA|130.000
        """;

    /// <summary>Answers from memory, and keeps what was asked of whom.</summary>
    private sealed class Outside(TimeProvider clock) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var to = request.RequestUri!;
            Asked.Enqueue(to.AbsoluteUri);
            var body = to.Host switch
            {
                ExampleNet.Host when to.AbsolutePath == "/online" => Online(clock.GetUtcNow()),
                ExampleNet.Host => $"plan|XAMPLE1|{Route}|{At(40):O}",
                "status.vatsim.net" => VatsimPlugged.Status,
                "data.vatsim.net" when to.AbsolutePath.EndsWith("vatsim-data.json") => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim", "feed-filed.json")),
                _ => "[]",
            };
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static PluginRegistry Both(HttpMessageHandler outside, Action<string>? log = null, params Func<IPlugin>[] plugins) => PluginRegistry.Start(
        plugins, log ?? (_ => { }), Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null),
            PluginOutside.Through(new HttpClient(outside), new(plugins.Select(p => p().Manifest)), "1.2"), PluginPages.Nothing));

    private static T Got<T>(NetworkRead<T> read) => Assert.IsType<NetworkRead<T>.Got>(read).Value;
    private static NoAnswerReason Why<T>(NetworkRead<T> read) => Assert.IsType<NetworkRead<T>.NoAnswer>(read).Why;

    [Fact]
    public async Task The_feed_the_filings_and_the_callsign_check_work_for_another_network()
    {
        var clock = new ManualClock();
        var network = PluginNetwork.Of(Both(new Outside(clock), null, () => new ExampleNet()), clock)("examplenet")!;
        var feed = Got(await network.ReadFeedAsync(Id, default));
        // Another pilot is a callsign and nothing more.
        Assert.Equal([(Mine, "XAMPLE1"), ("", "XOTHER9")], feed.Pilots.Select(p => (p.Cid, p.Callsign)));
        Assert.Null(feed.Pilots[1].Plan);
        Assert.Equal(PlacesTold.NotGiven, feed.Places);
        // A station of a kind the network can't tell is no ATC.
        Assert.Equal([("Tower XEXA", StationKind.Tower, "XEXA"), ("Area XEXX", StationKind.Centre, null)], feed.Atc.Select(s => (s.Callsign, s.Kind, s.Airport)));

        var plan = Plans.Read("matching.json").Plan;
        var flow = new NetworkFlow("flight", new("examplenet", "Example Net", network.ReadEvery));
        flow.Apply(new(await network.ReadFeedAsync(Id, default), await network.ReadAtisAsync(default), await network.ReadFilingsAsync(Id, default)), Id, plan, At(50));
        Assert.Equal("matches", flow.CallsignCheck(plan, false)!.State);
        Assert.Equal("matches", flow.FilingCheck(plan, false)!.State);
        Assert.Equal(CallsignUse.Own, flow.Use("XAMPLE1", At(50)));
        var view = flow.View(plan, new(Tools.SimBriefVatsim, "XEXA", "XEXB", At(0)), "open", false, false, new(null, null), At(50));
        Assert.Equal(("online", "XAMPLE1", "4021"), (view.State, view.Callsign, view.Squawk!.Assigned));
        // No ATIS is told of, so there is no letter and no runway.
        Assert.Equal("cantTell", view.Departure.Atis.State);
        Assert.Equal([new("XEXA Tower", "120.500"), new OnlineView("Company XEXA", "130.000")], view.Departure.Online!);
        Assert.Equal(["examplenetFiling", "examplenetConnected"], flow.Records().Select(r => r.Kind));
    }

    [Fact]
    public async Task What_a_network_does_not_have_is_not_given_and_nothing_is_asked_for_it()
    {
        var outside = new Outside(new ManualClock());
        var plugins = Both(outside, null, () => new ExampleNet());
        var network = PluginNetwork.Of(plugins, new ManualClock())("examplenet")!;
        Assert.Equal(NoAnswerReason.NotGiven, Why(await network.ReadAtisAsync(default)));
        Assert.Equal(NoAnswerReason.NotGiven, Why(await network.ReadStatsAsync(Id, default)));
        Assert.Equal(NoAnswerReason.NotGiven, Why(await network.ReadEventsAsync(default)));
        var history = await new HistoryReader(network, TimeProvider.System, new() { Pause = TimeSpan.Zero }).ReadAsync(Id, new HashSet<string>(), (_, _) => { }, default);
        Assert.Equal((0, HistoryStop.NotGiven, false), (history.Sessions.Count, history.Stop, history.FilingsTold));
        Assert.Empty(outside.Asked);
        Assert.Null(PluginNetwork.Of(plugins, new ManualClock())("vatsim"));
    }

    /// <summary>A whole reading in the program. The network of a flight is still told by its scenario, so it stands in VATSIM's place.</summary>
    [Fact]
    public async Task In_the_program_a_flight_on_it_reads_once_a_minute_and_leaves_out_what_it_has_not()
    {
        var source = new PumpedSource();
        source.Hand.Advance(Example().StartUtc - source.Hand.GetUtcNow());
        var outside = new Outside(source.Hand);
        Func<IPlugin>[] all = [() => new ExampleNet("vatsim", new VatsimPlugin().Manifest.Routes), .. WayPoint.Plugins.BuiltIn.All.Where(p => p().Manifest.Id != "vatsim")];
        var plugins = Both(outside, null, all);
        await using var host = await Host.Start(source, vatsim: PluginNetwork.Of(plugins, source.Hand)("vatsim"), plugins: plugins);
        await VatsimRouteTests.SetUp(host, Mine);
        await host.Ok("/api/flights", VatsimRouteTests.OnVatsim);
        // The filings may be read more often than the feed.
        int Feeds() => outside.Asked.Count(a => a.EndsWith("/online"));
        await host.PollNetwork();
        Assert.Equal(1, Feeds());
        for (var second = 1; second < 60; second++)
        {
            source.Hand.Advance(TimeSpan.FromSeconds(1));
            await host.PollNetwork();
        }
        Assert.Equal(1, Feeds());
        source.Hand.Advance(TimeSpan.FromSeconds(1));
        await host.PollNetwork();
        Assert.Equal(2, Feeds());

        var state = await host.State();
        var network = state.GetProperty("flight").GetProperty("network");
        Assert.Equal("online", network.GetProperty("state").GetString());
        Assert.DoesNotContain("canTrack", network.GetRawText());
        Assert.DoesNotContain(Mine, network.GetRawText());
        Assert.DoesNotContain(host.Log, l => l.Contains(Mine) || l.Contains("XOTHER9"));
        Assert.All(outside.Asked, a => Assert.StartsWith($"https://{ExampleNet.Host}/", a));
    }

    // X11: each network at its own round, and none sooner than 15 seconds.

    [Fact]
    public void The_round_is_the_longest_gap_of_what_the_network_reads_again()
    {
        Assert.Equal(TimeSpan.FromSeconds(60), NetworkPace.Of(new ExampleNet().Manifest));
        Assert.Equal(NetworkPace.Round, NetworkPace.Of(new VatsimPlugin().Manifest));
        Assert.Equal(NetworkPace.Round, NetworkPace.Of(null));
        var hasty = new ExampleNet().Manifest;
        hasty = hasty with { Sites = [.. hasty.Sites.Select(s => s with { Gap = TimeSpan.FromSeconds(1) })] };
        Assert.Equal(TimeSpan.FromSeconds(15), NetworkPace.Of(hasty));
        var pace = new NetworkPace(TimeSpan.FromSeconds(60));
        Assert.True(pace.StartRound(At(0)));
        pace.RoundDone(At(0), false);
        Assert.Equal((false, true), (pace.StartRound(At(59.9)), pace.StartRound(At(60))));
        pace = new(TimeSpan.FromSeconds(1));
        Assert.True(pace.StartRound(At(0)));
        pace.RoundDone(At(0), false);
        Assert.False(pace.StartRound(At(14.9)));
    }

    // X32: an id goes to its own network's plugin, and from there to the hosts it declared.

    [Fact]
    public async Task Each_id_reaches_only_its_own_network_and_is_in_no_log_and_no_text()
    {
        var clock = new ManualClock();
        var outside = new Outside(clock);
        var log = new ConcurrentQueue<string>();
        var plugins = Both(outside, log.Enqueue, () => new VatsimPlugin(), () => new ExampleNet());
        var networks = PluginNetwork.Of(plugins, clock);
        var texts = new List<object?>();
        async Task Everything(PluginNetwork n, MemberId id)
        {
            texts.AddRange([await n.ReadFeedAsync(id, default), await n.ReadAtisAsync(default), await n.ReadFilingsAsync(id, default), await n.ReadStatsAsync(id, default),
                await n.ReadHistoryAsync(id, 0, 100, default), await n.ReadHistoryFilingsAsync(id, default), await n.ReadEventsAsync(default)]);
        }
        await Everything(networks("vatsim")!, new(NetFacts.Cid));
        await Everything(networks("examplenet")!, Id);

        Assert.Equal(["api.vatsim.net"], outside.Asked.Where(a => a.Contains(NetFacts.Cid)).Select(a => new Uri(a).Host).Distinct());
        Assert.Equal([ExampleNet.Host], outside.Asked.Where(a => a.Contains(Mine)).Select(a => new Uri(a).Host).Distinct());
        Assert.All(texts, t => Assert.DoesNotContain(NetFacts.Cid, $"{t}"));
        Assert.All(texts, t => Assert.DoesNotContain(Mine, $"{t}"));
        Assert.Empty(log);
        // The settings know whose an id is.
        var saved = Plans.Setup with { Vatsim = new(NetFacts.Cid) };
        Assert.Equal((new MemberId(NetFacts.Cid), null, null), (saved.MemberOn("vatsim"), saved.MemberOn("examplenet"), saved.MemberOn(null)));
    }

    // A network's answer is outside data: it is held to its limits, whichever plugin gives it.

    public class Says : DispatchProxy
    {
        private Func<string, object?> _says = null!;

        internal static PluginNetwork Of(Func<string, object?> says, TimeProvider? clock = null)
        {
            var made = Create<IBoth, Says>();
            ((Says)(object)made)._says = name => name == "get_Manifest" ? TestPlugin.Manifested("said", PluginKind.Network) : says(name);
            return PluginNetwork.Of(TestPlugin.Started([made], clock: clock).Registry, new ManualClock())("said")!;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name == nameof(IPlugin.Start) ? null : _says(method.Name);
    }

    public interface IBoth : IPlugin, IFlyingNetwork;

    private static readonly NetworkLook Empty = new(null, null, null, [], []);

    /// <summary>What it answers to one question; the rest it does not have.</summary>
    private static PluginNetwork Answers<T>(string to, T value) where T : notnull => Says.Of(name => name == to ? Task.FromResult(Answer.Of(value))
        : name == nameof(IFlyingNetwork.PlacesAsync) ? Answer.NoneAsync<ImmutableList<StationPlace>>() : name == "get_Facts" ? new FlyingNetworkFacts() : throw new InvalidOperationException(name));

    [Fact]
    public async Task A_look_that_is_too_much_is_none_and_what_is_wrong_in_it_is_left_out()
    {
        Task<NetworkRead<NetworkFeed>> Read(NetworkLook look) => Answers(nameof(IFlyingNetwork.LookAsync), look).ReadFeedAsync(Id, default);
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Read(Empty with { Others = [.. Enumerable.Repeat("X", NetworkLimits.MostOnline + 1)] })));
        var tower = new NetworkStation("Tower XEXA", NetworkStationKind.Tower, "XEXA", "120.500");
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Read(Empty with { Stations = [.. Enumerable.Repeat(tower, NetworkLimits.MostStations + 1)] })));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Read(Empty with { Others = null! })));

        var longName = new string('x', NetworkLimits.LongestName + 1);
        var feed = Got(await Read(new(null, new("XAMPLE1", longName, "4021", new(longName, "XEXA", null, null, null, null, new string('r', NetworkLimits.LongestRoute + 1), null)), null,
            ["XOTHER9", longName, "", null!], [tower, tower with { Name = longName }, tower with { Kind = (NetworkStationKind)99 }, tower with { Frequency = longName }, null!])));
        Assert.Equal(["XAMPLE1", "XOTHER9"], feed.Pilots.Select(p => p.Callsign));
        Assert.Equal((null, "4021", null, "XEXA", null), (feed.Pilots[0].Transponder, feed.Pilots[0].AssignedTransponder, feed.Pilots[0].Plan!.Callsign, feed.Pilots[0].Plan!.Departure, feed.Pilots[0].Plan!.Route));
        Assert.Equal([tower], feed.Controllers);
        // Without an id nothing of a pilot is taken, whatever the plugin gives.
        Assert.Empty(Got(await Answers(nameof(IFlyingNetwork.LookAsync), Empty with { Mine = new("XAMPLE1", null, null, null) }).ReadFeedAsync(null, default)).Pilots);
    }

    [Fact]
    public async Task An_unknown_kind_is_never_a_station_to_call()
    {
        NetworkStation Of(NetworkStationKind kind) => new($"A {kind}", kind, "XEXA", "120.500");
        var all = Enum.GetValues<NetworkStationKind>();
        var feed = Got(await Answers(nameof(IFlyingNetwork.LookAsync), Empty with { Stations = [.. all.Select(Of), Of(NetworkStationKind.Tower) with { Name = "Listens", Controls = false }] }).ReadFeedAsync(Id, default));
        Assert.Equal(all.Except([NetworkStationKind.Atis, NetworkStationKind.Supervisor, NetworkStationKind.Other]).Select(k => $"A {k}"), feed.Atc.Select(s => s.Callsign));
    }

    [Fact]
    public async Task The_other_answers_are_held_to_their_limits_too()
    {
        static ImmutableList<T> Many<T>(T one, int count) => [.. Enumerable.Repeat(one, count)];
        var atis = new NetworkAtis("XEXA_ATIS", "XEXA", AtisFor.Both, "A", "RUNWAY 27");
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Answers(nameof(IFlyingNetwork.AtisAsync), Many(atis, NetworkLimits.MostAtis + 1)).ReadAtisAsync(default)));
        Assert.Equal([atis], Got(await Answers<ImmutableList<NetworkAtis>>(nameof(IFlyingNetwork.AtisAsync),
            [atis, atis with { Text = new('x', NetworkLimits.LongestAtis + 1) }, atis with { For = (AtisFor)9 }, atis with { Text = null! }]).ReadAtisAsync(default)).Stations);
        var plan = new FiledPlan("XAMPLE1", "XEXA", "XEXB", null, null, null, null, null);
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Answers(nameof(IFlyingNetwork.FiledAsync), Many(plan, NetworkLimits.MostFilings + 1)).ReadFilingsAsync(Id, default)));
        Assert.Equal(NoAnswerReason.BadAnswer, Why(await Answers(nameof(IFlyingNetwork.HistoryAsync), new NetworkFlights([new("1", "XAMPLE1", null, null)], 0, null, 1)).ReadHistoryAsync(Id, 0, 1, default)));
        foreach (var hours in new[] { double.NaN, double.PositiveInfinity, -1, NetworkLimits.MostHours + 1 })
            Assert.Null(Got(await Answers(nameof(IFlyingNetwork.HoursAsync), new PilotTime(hours, 1)).ReadStatsAsync(Id, default)).PilotHours);
        var on = new ServiceEvent(new('n', NetworkLimits.LongestEventName + 5), At(0), At(60), ["XEXA", "<b>x"]) { Id = 1, Link = "javascript:alert(1)" };
        var read = Got(await Answers(nameof(IFlyingNetwork.EventsAsync), Many(on, NetworkLimits.MostEvents + 5).Insert(0, on with { StartsAt = null })).ReadEventsAsync(default)).Events;
        Assert.Equal((NetworkLimits.MostEvents - 1, NetworkLimits.LongestEventName, null), (read.Count, read[0].Name.Length, read[0].Link));
        Assert.Equal(["XEXA"], read[0].Airports);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(181)]
    public void An_outline_with_a_corner_that_is_nowhere_can_t_be_made(double lon)
    {
        Assert.Throws<ArgumentException>(() => new Outline("X", [[[0, 0, 1, 0, lon, 1]]]));
        Assert.Throws<ArgumentException>(() => new Outline("X", [[[0, 0, 1, 0, 1, 91]]]));
        Assert.Throws<ArgumentException>(() => new Outline("X", [[[0, 0, 1, 0]]]));
    }

    // Whatever the plugin does, the read has an answer.

    [Fact]
    public async Task A_plugin_that_throws_hangs_or_answers_nothing_is_no_answer_and_nothing_is_guessed()
    {
        Assert.Equal(NoAnswerReason.Failed, Why(await Says.Of(_ => throw new InvalidOperationException(Mine)).ReadFeedAsync(Id, default)));
        Assert.Equal(NoAnswerReason.Failed, Why(await Says.Of(_ => null).ReadFeedAsync(Id, default)));

        var clock = new ManualClock();
        var (asked, never) = (new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), new TaskCompletionSource<Answer<NetworkLook>>());
        var reading = Says.Of(_ => { asked.TrySetResult(); return never.Task; }, clock).ReadFeedAsync(Id, default);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10));
        // Its own ten seconds, and fifteen for each of the two answers from outside it may wait for.
        clock.Advance(TimeSpan.FromSeconds(39));
        Assert.False(reading.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(NoAnswerReason.Timeout, Why(await reading.WaitAsync(TimeSpan.FromSeconds(10))));
    }

    [Fact]
    public async Task Places_that_can_t_be_told_leave_who_is_online_as_it_was()
    {
        var tower = new NetworkStation("Tower XEXA", NetworkStationKind.Tower, "XEXA", "120.500");
        var network = Says.Of(name => name == nameof(IFlyingNetwork.LookAsync) ? Task.FromResult(Answer.Of(Empty with { Stations = [tower] })) : throw new InvalidOperationException());
        var feed = Got(await network.ReadFeedAsync(Id, default));
        Assert.Equal((PlacesTold.CantTell, tower), (feed.Places, Assert.Single(feed.Controllers)));
    }

    // K18.3: the outlines travel with their licence.

    [Fact]
    public void The_outlines_and_their_licence_both_ship()
    {
        Assert.Contains("Vatsim/sectors.json.gz", typeof(VatsimPlugin).Assembly.GetManifestResourceNames());
        Assert.DoesNotContain(typeof(PluginNetwork).Assembly.GetManifestResourceNames(), n => n.Contains("sectors"));
        Assert.Contains("CC BY-SA 4.0", File.ReadAllText(Assert.Single(Directory.EnumerateFiles(BuildOutputTests.AppFolder(), "sectors.LICENSE.txt", SearchOption.AllDirectories))));
    }
}
