using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Net.Http.Json;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.VPilot;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>A flying network made up for a test.</summary>
internal sealed class MadeNetwork(string id, bool stepAway, params string[] clients) : IPlugin, IFlyingNetwork
{
    // In VATSIM's place it knows the pilot by the same account.
    public PluginManifest Manifest { get; } = Manifested(id, PluginKind.Network) with
    {
        Settings = id == "vatsim" ? [.. new WayPoint.Plugins.Vatsim.VatsimPlugin().Manifest.Settings.Where(s => s.Kind == SettingKind.Account)] : [],
    };
    public void Start(IPluginHost host) { }
    public FlyingNetworkFacts Facts { get; } = new() { Names = [id], StepAway = stepAway, Clients = [.. clients] };
    public Answer<NetworkStationKind> KindOf(string station) => Answer.Of(NetworkStationKind.Tower);
}

/// <summary>A client made up for a test: what it hears and does is the test's.</summary>
internal sealed class MadeClient(string id, string network, Func<string, Answer<ClientHeard>>? hear = null, Func<ICompanionPipe, string, Task<Answer<ActState>>>? act = null,
    string[]? capabilities = null) : IPlugin, INetworkClient, IConnects, IDisconnects
{
    private IPluginHost _host = null!;
    public PluginManifest Manifest { get; } = Manifested(id, PluginKind.App, capabilities ?? [Capability.PipeOwn, Capability.Connect, Capability.Disconnect]) with
    {
        Pipe = new($"wayPoint-{id}-1", 800),
    };
    public int Acted;
    public void Start(IPluginHost host) => _host = host;
    public NetworkClientFacts Facts { get; } = new(network);
    public Answer<ClientHeard> Hear(string line) => hear?.Invoke(line) ?? Answer.Of<ClientHeard>(new ClientHeard.Hello(2, 800, null));
    public Task<Answer<ActState>> ConnectAsync(ClientConnect connect, CancellationToken ct) => Act($"connect {connect.Number}");
    public Task<Answer<ActState>> DisconnectAsync(int number, CancellationToken ct) => Act($"disconnect {number}");

    private Task<Answer<ActState>> Act(string line)
    {
        Interlocked.Increment(ref Acted);
        return act?.Invoke(_host.Get<ICompanionPipe>(), line) ?? Task.FromResult(Answer.Of(ActState.Working));
    }
}

/// <summary>X35, X33 and the pipe of its own: which client is used with which network, and what its plugin can do.</summary>
public sealed class NetworkClientTests : IDisposable
{
    private readonly List<IDisposable> _opened = [];
    private readonly ConcurrentQueue<string> _log = new();
    private readonly string _name = "wayPoint-test-" + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        foreach (var x in Enumerable.Reverse(_opened)) x.Dispose();
    }

    [Fact]
    public void The_programs_own_client_and_network_are_a_pair_and_the_pipe_is_the_one_its_companion_looks_for()
    {
        var plugins = Support.BuiltIns();
        var pair = Assert.Single(plugins.Pairs);
        Assert.Equal(("vatsim", "vpilot"), (pair.Network.Plugin.Id, pair.Client.Plugin.Id));
        using var me = WindowsIdentity.GetCurrent();
        Assert.Equal(VPilotProtocol.PipeName(me.User!.Value), ClientPipe.NameOf(pair.Client.Plugin.Manifest!.Pipe!));
        Assert.Equal(Support.Client, FlightNetwork.Of(plugins, Roles.Of("simbriefVatsim")).Names);
        Assert.True(FlightNetwork.Of(plugins, Roles.Of("vamsysVatsim")).MayStepAway);
        Assert.Same(FlightNetwork.None, FlightNetwork.Of(plugins, Roles.Of("simbriefOffline")));
    }

    [Theory]
    [InlineData("one", "two", "client")]
    [InlineData("one", "one", "another")]
    [InlineData("one", "nobody", "client")]
    public void One_that_names_the_other_in_vain_is_no_pair_and_never_called(string network, string serves, string named)
    {
        var client = new MadeClient("client", serves);
        var (plugins, log) = Started([new MadeNetwork(network, false, named), client]);
        Assert.Empty(plugins.Pairs);
        Assert.Equal("Plugin client is not used with one: only one of the two names the other.", Assert.Single(log));
        var flight = new FlightRoles(plugins);
        // Neither before the flight has a network nor after.
        Assert.Equal(RoleChoice.NotItsNetwork, flight.Choose<INetworkClient>("client"));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<IFlyingNetwork>("one"));
        Assert.Equal(RoleChoice.NotItsNetwork, flight.Choose<INetworkClient>("client"));
        Assert.Null(flight.Of<INetworkClient>());
    }

    [Fact]
    public async Task Only_the_client_of_the_flights_network_is_called_and_a_second_one_is_refused()
    {
        MadeClient mine = new("mine", "one"), other = new("other", "two"), second = new("second", "one");
        var (plugins, log) = Started([new MadeNetwork("one", false, "mine", "second"), new MadeNetwork("two", false, "other"), mine, other, second]);
        Assert.Empty(log);
        Assert.Equal(3, plugins.Pairs.Count);
        var flight = new FlightRoles(plugins);
        flight.Choose<IFlyingNetwork>("one");
        Assert.Equal(RoleChoice.NotItsNetwork, flight.Choose<INetworkClient>("other"));
        Assert.Equal(RoleChoice.Chosen, flight.Choose<INetworkClient>("mine"));
        Assert.Equal(RoleChoice.Taken, flight.Choose<INetworkClient>("second"));
        var actions = new PluginActions(_ => true);
        await actions.DoAsync<IConnects>(flight, (p, ct) => p.ConnectAsync(new(1, "WPT101", "XTWN", null), ct), default);
        await actions.DoAsync<IDisconnects>(flight, (p, ct) => p.DisconnectAsync(2, ct), default);
        Assert.Equal((2, 0, 0), (mine.Acted, other.Acted, second.Acted));
    }

    [Theory]
    [InlineData("XEXA_DEL", NetworkStationKind.Delivery, true)]
    [InlineData("XEXA_GND", NetworkStationKind.Ground, true)]
    [InlineData("XEXA_N_TWR", NetworkStationKind.Tower, true)]
    [InlineData("XEXA_DEP", NetworkStationKind.Departure, true)]
    [InlineData("XEXA_APP", NetworkStationKind.Approach, true)]
    [InlineData("XEXA_CTR", NetworkStationKind.Centre, true)]
    [InlineData("XEXA_FSS", NetworkStationKind.FlightService, true)]
    [InlineData("XAMPLE_SUP", NetworkStationKind.Supervisor, true)]
    [InlineData("XEXA_ATIS", NetworkStationKind.Atis, false)]
    [InlineData("XEXA_OBS", NetworkStationKind.Other, false)]
    [InlineData("WPT101", NetworkStationKind.Other, false)]
    [InlineData("TWR", NetworkStationKind.Other, false)]
    [InlineData("", NetworkStationKind.Other, false)]
    public void The_network_knows_a_messages_sender_by_its_name(string station, NetworkStationKind kind, bool calls)
    {
        var plugins = Support.BuiltIns();
        Assert.True(plugins.Pairs[0].Network.Ask(n => n.KindOf(station)).Is(out var known));
        Assert.Equal(kind, known);
        Assert.Equal(calls, FlightNetwork.Of(plugins, Roles.Of("simbriefVatsim")).Calls(station));
    }

    [Fact]
    public void What_a_command_or_a_message_holds_is_never_in_its_text()
    {
        Assert.Equal("ClientConnect 3", new ClientConnect(3, "WPT101", "XTWN", "ABCD").ToString());
        Assert.Equal("Said", new ClientHeard.Said(new(MessageKind.Private, "XEXA_TWR", null, "secretwords")).ToString());
    }

    private static async Task Until(Func<bool> met)
    {
        for (var i = 0; i < 200 && !met(); i++) await Task.Delay(25);
        Assert.True(met());
    }

    private VPilotPipe Pipe(MadeClient client, PluginLimits? limits = null)
    {
        // Under the ids of the scenario's own flow.
        var pipe = new VPilotPipe(_log.Enqueue, _name, [() => new MadeNetwork("vatsim", false, "vpilot"), () => client], limits);
        _opened.Add(pipe);
        return pipe;
    }

    private async Task<NamedPipeClientStream> Attach(string line)
    {
        var to = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        _opened.Add(to);
        await to.ConnectAsync(5000);
        await to.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
        return to;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_plugin_that_throws_or_hangs_over_a_line_drops_the_link_and_says_nothing_of_it(bool hangs)
    {
        using var held = new ManualResetEventSlim();
        var pipe = Pipe(new("vpilot", "vatsim", line => hangs && held.Wait(TimeSpan.FromSeconds(20)) ? Answer.CantTell<ClientHeard>("late") : throw new InvalidOperationException(line)),
            new() { Elsewhere = TimeSpan.FromSeconds(1) });
        pipe.Listen(true);
        // As the companion does it: it comes back each time. One call that hangs counts once for each limit it stays out.
        for (var i = 0; i < 3; i++)
        {
            if (hangs && i > 0) await Task.Delay(1100);
            var client = await Attach("secretwords WPT101");
            Assert.Equal(0, await client.ReadAsync(new byte[16]).AsTask().WaitAsync(TimeSpan.FromSeconds(10)));
        }
        const string unused = "The Example vpilot plugin is not used until wayPoint restarts: nothing listens for it.";
        await Until(() => _log.Contains(unused));
        using (var again = new NamedPipeClientStream(".", _name, PipeDirection.InOut)) Assert.Throws<TimeoutException>(() => again.Connect(300));
        Assert.Single(_log, line => line == unused);
        // It is not the companion that said something wrong.
        Assert.DoesNotContain(_log, line => line.Contains("can't be read"));
        held.Set();
        Assert.IsType<ClientState.None>(pipe.State);
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(true, "WPT101", "XTWN"), default));
        Assert.All(_log, line => Assert.False(line.Contains("secretwords") || line.Contains("WPT101")));
    }

    [Fact]
    public async Task A_client_that_is_no_pair_is_not_listened_to()
    {
        var pipe = new VPilotPipe(_log.Enqueue, _name, [() => new MadeNetwork("vatsim", false), () => new MadeClient("vpilot", "vatsim")]);
        _opened.Add(pipe);
        pipe.Listen(true);
        using var to = new NamedPipeClientStream(".", _name, PipeDirection.InOut);
        Assert.Throws<TimeoutException>(() => to.Connect(200));
        Assert.Null(pipe.Flight);
    }

    [Fact]
    public async Task The_switch_the_flight_and_the_manifest_each_keep_a_command_from_going_out()
    {
        var client = new MadeClient("vpilot", "vatsim", capabilities: [Capability.PipeOwn, Capability.Disconnect]);
        var pipe = Pipe(client);
        pipe.Listen(true);
        await Attach("hello");
        await Until(() => pipe.State is ClientState.Disconnected);
        var flight = pipe.Flight;
        pipe.Flight = null;
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(false), default));
        pipe.Flight = flight;
        pipe.Allowed = action => action != Capability.Disconnect;
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(false), default));
        pipe.Allowed = _ => true;
        // It did not declare that it connects.
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(true, "WPT101", "XTWN"), default));
        Assert.Equal(0, client.Acted);
    }

    [Fact]
    public void The_flights_client_is_the_one_its_network_names_also_when_another_stands_first()
    {
        MadeClient other = new("vpilot", "another"), mine = new("mine", "vatsim");
        var (plugins, _) = Started([other, mine, new MadeNetwork("another", false, "vpilot"), new MadeNetwork("vatsim", false, "mine")]);
        var flown = FlightNetwork.Of(plugins, Roles.Of("simbriefVatsim") with { Client = "mine" });
        Assert.Equal("mine", flown.Roles!.Of<INetworkClient>()!.Plugin.Id);
        Assert.Equal(new ClientNames("Example mine", "Example vatsim"), flown.Names);
    }

    [Fact]
    public async Task A_connect_the_plugin_sends_after_its_time_never_goes_out_in_the_place_of_the_disconnect()
    {
        TaskCompletionSource late = new(), tried = new(), disconnecting = new();
        var known = new ConcurrentQueue<(string Line, bool Sent)>();
        var pipe = Pipe(new("vpilot", "vatsim", act: async (own, line) =>
        {
            if (line.StartsWith("connect")) await late.Task;
            else
            {
                disconnecting.SetResult();
                await tried.Task;
            }
            known.Enqueue((line, (await own.SendAsync(line, default)).Known));
            if (line.StartsWith("connect")) tried.SetResult();
            return Answer.Of(ActState.Working);
        }));
        pipe.Listen(true);
        var client = await Attach("hello");
        await Until(() => pipe.State is ClientState.Disconnected);
        using var soon = new CancellationTokenSource(200);
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(true, "WPT101", "XTWN"), soon.Token));
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var disconnect = pipe.SendAsync(new(false), limit.Token);
        await disconnecting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        late.SetResult();
        await tried.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var buffer = new byte[64];
        Assert.Equal("disconnect 2\n", Encoding.UTF8.GetString(buffer, 0, await client.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5))));
        using var nothing = new CancellationTokenSource(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => Assert.Equal(0, await client.ReadAsync(buffer, nothing.Token)));
        Assert.Equal([("connect 1", false), ("disconnect 2", true)], known);
        await limit.CancelAsync();
        Assert.Equal(ClientAnswer.NoAnswer, await disconnect);
    }

    [Fact]
    public async Task Disconnect_after_parking_is_a_choice_of_the_clients_plugin_and_Stay_connected_needs_its_warning()
    {
        await using var run = await VPilotHostTests.Run.Start();
        async Task<JsonElement> Setting() => (await run.Host.Http.GetFromJsonAsync<JsonElement>("/api/plugins")).GetProperty("plugins").EnumerateArray()
            .Single(p => p.GetProperty("id").GetString() == "vpilot").GetProperty("settings").EnumerateArray().Single(s => s.GetProperty("key").GetString() == "disconnectAfter");
        Assert.Equal("atStand", (await Setting()).GetProperty("value").GetString());
        await run.Host.Setup("vpilot/disconnect-after", new { value = "after30" });
        Assert.Equal("after30", (await Setting()).GetProperty("value").GetString());
        await run.Filed();
        using var early = await run.Host.Http.PostAsJsonAsync($"/api/flights/{run.Id}/vpilot/stay", new { });
        Assert.Equal(System.Net.HttpStatusCode.Conflict, early.StatusCode);
    }

    [Fact]
    public async Task A_cancelled_command_sends_nothing_and_is_no_failure_of_the_plugin()
    {
        var gate = new TaskCompletionSource();
        var known = new TaskCompletionSource<bool>();
        var pipe = Pipe(new("vpilot", "vatsim", act: async (own, line) =>
        {
            await gate.Task;
            var sent = await own.SendAsync(line, new CancellationToken(true));
            known.SetResult(sent.Known);
            return Answer.CantTell<ActState>("not sent");
        }));
        pipe.Listen(true);
        await Attach("hello");
        await Until(() => pipe.State is ClientState.Disconnected);
        var disconnect = pipe.SendAsync(new(false), default);
        gate.SetResult();
        Assert.Equal(ClientAnswer.NoAnswer, await disconnect.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(await known.Task);
        Assert.Equal(0, pipe.Plugins.Find("vpilot")!.Counts[nameof(IDisconnects)].Failures);
    }

    [Fact]
    public async Task A_plugin_can_send_one_plain_line_for_a_command_and_none_without_one()
    {
        var sent = new ConcurrentQueue<bool>();
        ICompanionPipe? kept = null;
        var pipe = Pipe(new("vpilot", "vatsim", act: async (own, asked) =>
        {
            kept = own;
            foreach (var line in new[] { "", "two\nlines", "sch\u00f6n", asked + new string('a', 201), "one", "connect 1", "disconnect 2", "disconnect 11", "disconnect", asked + " one", asked + " two" }) sent.Enqueue((await own.SendAsync(line, default)).Known);
            return Answer.CantTell<ActState>("no more");
        }));
        pipe.Listen(true);
        var client = await Attach("hello");
        await Until(() => pipe.State is ClientState.Disconnected);
        Assert.Equal(ClientAnswer.NoAnswer, await pipe.SendAsync(new(false), default));
        Assert.Equal([false, false, false, false, false, false, false, false, false, true, false], sent);
        Assert.False((await kept!.SendAsync("disconnect 1", default)).Known);
        var buffer = new byte[64];
        Assert.Equal("disconnect 1 one\n", Encoding.UTF8.GetString(buffer, 0, await client.ReadAsync(buffer)));
        // Another plugin has no pipe here.
        Assert.Null(pipe.For(Manifested("other")));
        Assert.False((await pipe.For(Manifested("other") with { Pipe = new("wayPoint-other-1", 800) })!.SendAsync("disconnect 1", default)).Known);
    }
}
