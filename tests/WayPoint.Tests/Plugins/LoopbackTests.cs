using System.Net;
using System.Net.Sockets;
using System.Text;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Plugins.Any2Gsx;
using static WayPoint.Tests.Plugins.TestPlugin;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests.Plugins;

/// <summary>K5: what may be read on this PC's localhost, and what the loading program says. The server is the test's own.</summary>
public sealed class LoopbackTests : IDisposable
{
    private static readonly PluginManifest Reads = Manifested("any2gsx", PluginKind.App, Capability.SimRead, Capability.LoopbackGet) with
    { Variables = [new("port", "L:EXAMPLE_PORT", "number", 0, 65535)], Loopback = new("port", ["/v1/status"]) };

    private readonly HttpClient _http = LocalLoopback.ClientOf(new OutsideCalls(null, TimeProvider.System, _ => { }, OutsideLimits.Sites));

    public void Dispose() => _http.Dispose();

    /// <summary>Answers each request with these bytes, and keeps what was asked.</summary>
    private sealed class Server : IDisposable
    {
        // As "localhost" is looked up: the newer address first.
        private readonly TcpListener _listener = new(Socket.OSSupportsIPv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        public List<string> Asked { get; } = [];
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Server(Func<NetworkStream, CancellationToken, Task> answer)
        {
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var socket = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await using var stream = socket.GetStream();
                    var bytes = new byte[4096];
                    lock (Asked) Asked.Add(Encoding.ASCII.GetString(bytes, 0, stream.Read(bytes)));
                    try { await answer(stream, _stop.Token); }
                    catch (IOException) { }
                }
            });
        }

        public Server(string body, string status = "200 OK", string headers = "") : this((s, ct) =>
            s.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\n{headers}Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}"), ct).AsTask()) { }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }

    private LocalLoopback On(int? port, int own = 1)
    {
        var loopback = new LocalLoopback(_http) { OwnPorts = () => [own] };
        loopback.Take(Ground().Own("any2gsx.port", port));
        return loopback;
    }

    private static Task<Answer<string>> Get(ILoopback loopback, string path = "/v1/status", PluginManifest? of = null) => loopback.For(of ?? Reads).GetAsync(path, default);

    /// <summary>The plugin as the program starts it, on this source.</summary>
    private static Filled<ILoadingStatus> Plugin(ILoopback loopback) => BuiltIns(loopback).Filling<ILoadingStatus>().Single();

    private static Task<Answer<LoadingStatus>> Read(ILoopback loopback) => Plugin(loopback).AskAsync((p, ct) => p.ReadAsync(ct), default);

    [Fact]
    public async Task It_is_one_get_of_the_declared_path_and_nothing_goes_with_it()
    {
        using var server = new Server("""{"phase":"Preparation"}""", headers: "Set-Cookie: who=example; Path=/\r\n");
        var loopback = On(server.Port);
        for (var i = 0; i < 2; i++) Assert.True((await Get(loopback)).Known);
        Assert.Equal(Enumerable.Repeat($"GET /v1/status HTTP/1.1\r\nHost: localhost:{server.Port}\r\n\r\n", 2), server.Asked);
        // There is no other call a plugin could make, and none that says a method, a host or a port.
        var call = Assert.Single(typeof(ILoopbackReader).GetMethods());
        Assert.Equal([typeof(string), typeof(CancellationToken)], call.GetParameters().Select(p => p.ParameterType));
    }

    /// <summary>X9: nothing but the declared path.</summary>
    [Fact]
    public async Task Any_other_path_is_refused_unasked()
    {
        using var server = new Server("{}");
        foreach (var path in new[] { "", "/", "/v1", "/v1/status/", "/v1/Status", "/v1/external", "/v1/status?x=1", "/v1/status/../external", "@one.example/v1/status", "http://one.example/", null! })
            Assert.Equal("not a declared path", (await Get(On(server.Port), path)).CantTell);
        Assert.Equal("not a declared path", (await Get(On(server.Port), of: Reads with { Loopback = null })).CantTell);
        Assert.Empty(server.Asked);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public async Task A_port_that_is_none_is_not_asked(int? port) => Assert.Equal("no port", (await Get(On(port))).CantTell);

    [Fact]
    public async Task The_port_is_the_plugin_s_own_and_goes_with_the_sample()
    {
        using var server = new Server("{}");
        var loopback = On(server.Port);
        Assert.Equal("no port", (await Get(loopback, of: Reads with { Id = "other" })).CantTell);
        loopback.Take(null);
        Assert.Equal("no port", (await Get(loopback)).CantTell);
        Assert.Empty(server.Asked);
    }

    [Fact]
    public async Task WayPoint_itself_is_never_asked()
    {
        using var server = new Server("{}");
        Assert.Equal("wayPoint's own port", (await Get(On(server.Port, own: server.Port))).CantTell);
        Assert.Empty(server.Asked);
    }

    private sealed class Counted : HttpMessageHandler
    {
        public int Asked { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    /// <summary>With --port 0 the port is the one Windows gave. The real page server and the real phone listener.</summary>
    [Fact]
    public async Task The_ports_really_bound_are_wayPoint_s_own_and_until_they_are_known_nothing_is_asked()
    {
        var asked = new Counted();
        using var http = new HttpClient(asked);
        await using var host = await Host.Start(new ReplaySimSource(Example(), 1, TimeSpan.Zero));
        var loopback = new LocalLoopback(http);
        async Task<string?> At(int port)
        {
            loopback.Take(Ground().Own("any2gsx.port", port));
            return (await Get(loopback)).CantTell;
        }
        Assert.Equal("wayPoint's own port is not known", await At(host.Address.Port));
        loopback.OwnPorts = () => host.BoundPorts;
        Assert.Equal("wayPoint's own port", await At(host.Address.Port));
        Assert.True((await host.PhoneListener.StartAsync(new(IPAddress.Loopback, 0))).Ok);
        Assert.Equal("wayPoint's own port", await At(host.PhoneListener.Serving!.Port));
        Assert.Equal("wayPoint's own port", await At(host.Address.Port));
        Assert.Equal(0, asked.Asked);
        // Any other is asked as before.
        Assert.Null(await At(Enumerable.Range(1, 3).First(p => !host.BoundPorts!.Contains(p))));
        Assert.Equal(1, asked.Asked);
    }

    [Fact]
    public async Task Before_the_page_server_runs_its_port_is_not_known()
    {
        await using var web = WayPoint.App.WebServer.BuildPhone(new(null!, null!, TimeSpan.Zero, "none", null!), new(IPAddress.Loopback, 0));
        await using var phone = new WayPoint.App.PhoneListener(_ => throw new InvalidOperationException(), _ => { });
        Assert.Null(WayPoint.App.WebServer.BoundPorts(web, phone));
    }

    [Fact]
    public async Task A_redirect_is_not_followed()
    {
        using var other = new Server("{}");
        using var server = new Server("", "302 Found", $"Location: http://localhost:{other.Port}/v1/status\r\n");
        Assert.Equal("status 302", (await Get(On(server.Port))).CantTell);
        Assert.Empty(other.Asked);
    }

    [Theory]
    [InlineData("404 Not Found")]
    [InlineData("500 Internal Server Error")]
    [InlineData("204 No Content")]
    public async Task Only_a_plain_answer_counts(string status)
    {
        using var server = new Server("", status);
        Assert.False((await Get(On(server.Port))).Known);
    }

    /// <summary>K5, risk 3: also when the answer doesn't say how long it is.</summary>
    [Fact]
    public async Task A_body_of_5_MB_is_given_up()
    {
        var sent = 0;
        using var server = new Server(async (stream, ct) =>
        {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n"u8.ToArray(), ct);
            var part = new byte[64 * 1024];
            Array.Fill(part, (byte)' ');
            for (; sent < 80; sent++) await stream.WriteAsync(part, ct);
        });
        Assert.Equal("too long", (await Get(On(server.Port))).CantTell);
        Assert.Contains("too long", (await Read(On(server.Port))).CantTell);
    }

    [Fact]
    public async Task Three_seconds_are_the_limit_also_for_a_body_that_never_ends()
    {
        using var server = new Server(async (stream, ct) =>
        {
            await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 10\r\n\r\n{"u8.ToArray(), ct);
            await Task.Delay(Timeout.Infinite, ct);
        });
        var began = System.Diagnostics.Stopwatch.GetTimestamp();
        Assert.Equal(nameof(TaskCanceledException), (await Get(On(server.Port))).CantTell);
        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds, 2.5, 9);
        Assert.Equal(TimeSpan.FromSeconds(3), LocalLoopback.Limit);
    }

    /// <summary>For one port only: HttpClient.DefaultProxy is the whole test program's, and other classes call out beside this one.</summary>
    private sealed class ProxyFor(int port, Uri proxy) : IWebProxy
    {
        public ICredentials? Credentials { get; set; }
        public Uri GetProxy(Uri destination) => proxy;
        public bool IsBypassed(Uri host) => host.Port != port;
    }

    [Fact]
    public async Task No_proxy_stands_between()
    {
        using var server = new Server("{}");
        using var proxy = new Server("{}");
        var before = HttpClient.DefaultProxy;
        try
        {
            HttpClient.DefaultProxy = new ProxyFor(server.Port, new($"http://localhost:{proxy.Port}"));
            using var http = LocalLoopback.ClientOf(new OutsideCalls(null, TimeProvider.System, _ => { }, OutsideLimits.Sites));
            var loopback = new LocalLoopback(http) { OwnPorts = () => [] };
            loopback.Take(Ground().Own("any2gsx.port", server.Port));
            Assert.True((await Get(loopback)).Known);
        }
        finally { HttpClient.DefaultProxy = before; }
        Assert.Empty(proxy.Asked);
    }

    /// <summary>K5.1, and risk 3: whatever stands there, "silent" with a reason and no failure of the plugin.</summary>
    [Theory]
    [InlineData("""{"state":"Session","phase":"Departure","ofpId":900000002}""", "Departure", "900000002")]
    [InlineData("""{"phase":"Departure","ofpId":"900000002"}""", "Departure", "900000002")]
    [InlineData("""{"phase":"Departure","ofpId":0}""", "Departure", null)]
    [InlineData("""{"phase":"Departure","ofpId":null}""", "Departure", null)]
    [InlineData("""{"phase":"Preparation","ofpId":0,"waitsFor":"Boarding","servicesQueued":["Refuel"]}""", "Preparation", null)]
    [InlineData("""{"phase":7}""", "", null)]
    [InlineData("""{"phase":"Departure","ofpId":"a text"}""", null, null)]
    [InlineData("""{"phase":"Departure","ofpId":[1]}""", null, null)]
    [InlineData("""{"phase":"Departure","ofpId":1e99}""", null, null)]
    [InlineData("""{"phase":"\ud800"}""", null, null)]
    [InlineData("""[{"phase":"Departure"}]""", null, null)]
    [InlineData("\"Departure\"", null, null)]
    [InlineData("<html></html>", null, null)]
    [InlineData("", null, null)]
    public async Task What_is_no_status_is_silent(string body, string? phase, string? plan)
    {
        using var server = new Server(body);
        var plugin = Plugin(On(server.Port));
        var said = await plugin.AskAsync((p, ct) => p.ReadAsync(ct), default);
        Assert.Equal(phase is null ? null : new LoadingStatus(phase, plan) { Preparing = phase == "Preparation" }, said.Is(out var status) ? status : null);
        Assert.Equal(phase is null ? "not a status" : null, said.CantTell);
        Assert.Equal(0, plugin.Plugin.Counts.Values.Sum(c => c.Failures));
    }

    [Fact]
    public async Task With_nothing_there_it_is_silent()
    {
        int port;
        using (var gone = new Server("{}")) port = gone.Port;
        Assert.False((await Read(On(port))).Known);
        Assert.Equal("no port", (await Read(On(0))).CantTell);
    }

    [Fact]
    public void The_plugin_reads_the_sim_and_one_path()
    {
        var manifest = new Any2GsxPlugin().Manifest;
        Assert.Equal([Capability.SimRead, Capability.LoopbackGet, Capability.InstallRead, Capability.ProgramClose], manifest.Capabilities);
        Assert.Equal(("port", "/v1/status"), (manifest.Loopback!.Port, Assert.Single(manifest.Loopback.Paths)));
    }

    /// <summary>The tick taken away and set again between two polls: what was said before does not come back.</summary>
    [Fact]
    public void With_its_tick_back_it_is_asked_anew()
    {
        using var folder = new TempFolder();
        using var store = FlightStore.Open(folder.Db);
        var setup = Plans.Setup;
        void Tick(bool on) => setup = setup with { Tools = new Dictionary<string, bool>(setup.Tools) { ["any2gsx"] = on } };
        var session = new FlightSession(new FlightRecorder(store), new WayPoint.Core.Stages.StageRules(), new SessionRules(), SimSourceKind.Real, () => setup, plugins: BuiltIns());
        Assert.Equal(CommandResult.Ok, session.Start(Plans.Start(Tools.SimBriefOffline), At(1)));
        FlightView Flight() => session.Snapshot(At(5)).Flight!;
        var id = Flight().Id;
        session.PlanArrived(new ReadTicket(id, session.Generation, ReadReason.Start, new ReadContext(true), setup.Planner!), Plans.Read("matching.json", SimBriefAddress.StaticId(id)), At(41));
        var other = Answer.Of(new LoadingStatus("Departure", "5"));
        session.LoaderArrived(session.Generation, other, At(42));
        Assert.Equal((PlanStatusView.OtherInLoader, false), (Flight().PlanRead!.Status!.State, session.LoaderUnread));

        session.TicksTaken([ProgramId.Any2Gsx], At(43));
        Tick(false);
        // The answer to a question from before.
        session.LoaderArrived(session.Generation, other, At(43));
        Assert.Null(session.LoaderToAsk());
        Tick(true);
        Assert.Equal(("current", true), (Flight().PlanRead!.Status!.State, session.LoaderUnread));
        Assert.Equal(new LoaderView(false, null), Flight().Loading!.Loader);
        Assert.NotNull(session.LoaderToAsk());
    }

    /// <summary>K5.2: what it said does not outlive its answer, nor its use.</summary>
    [Fact]
    public void Silent_or_not_in_use_it_holds_no_plan()
    {
        var on = true;
        var flow = new PlanFlow("0123456789abcdef0123", new(Tools.SimBriefOffline, "XEXA", "XEXB", At(0)), [ProgramId.SimBrief, ProgramId.Any2Gsx], plugins: BuiltIns()) { InUse = _ => on };
        flow.Read(Plans.Read("matching.json", flow.StaticId), At(40));
        Assert.True(flow.LoaderUnread);
        var other = Answer.Of(new LoadingStatus("Departure", "5"));
        flow.LoaderSaid(other, At(41));
        Assert.Equal(("Any2GSX holds another plan", new LoaderView(true, "Departure")), (flow.ReadView.Status!.Line, flow.Loading()!.Loader));
        flow.LoaderSaid(Answer.CantTell<LoadingStatus>("off"), At(42));
        Assert.Equal(("Plan is current", new LoaderView(false, null)), (flow.ReadView.Status!.Line, flow.Loading()!.Loader));
        flow.LoaderSaid(other, At(43));
        on = false;
        Assert.Equal(("Plan is current", new LoaderView(false, null)), (flow.ReadView.Status!.Line, flow.Loading()!.Loader));
        Assert.Null(flow.Loader);
    }
}
