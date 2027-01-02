using System.IO.Pipes;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using OwnClient = WayPoint.Plugins.VPilot.VPilotPlugin;
using HeldLoop = WayPoint.Tests.TakenBackBeforeAnswerTests.HeldLoop;
using Run = WayPoint.Tests.VPilotHostTests.Run;

namespace WayPoint.Tests;

/// <summary>
/// A connect that was decided and is not on the pipe yet is taken back before the pilot's no is answered. One that is on the
/// pipe can't be: the answer then waits for what became of it, and never without a limit.
/// </summary>
public sealed class ConnectTakenBackTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>Holds the scripted client's command after the last look at the switch, right before it goes out.</summary>
    internal sealed class HeldSend
    {
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _go = new();
        private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HeldSend(Run run, string action)
        {
            var allowed = run.VPilot.Allowed;
            run.VPilot.Allowed = asked =>
            {
                var may = allowed(asked);
                if (asked != action || !may) return may;
                _held.TrySetResult();
                _go.Wait(Limit);
                return true;
            };
            Clock = run;
        }

        private Run Clock { get; }
        private Task _turns = Task.CompletedTask;
        public Task Held => _held.Task.WaitAsync(Limit);

        /// <summary>Turn after turn until the command is held.</summary>
        public async Task Reached()
        {
            for (var i = 0; !_held.Task.IsCompleted; i++)
            {
                Assert.True(i < 200, "nothing was ever sent");
                await Task.WhenAny(_turns = Clock.Turns(1), _held.Task).WaitAsync(Limit);
            }
        }

        public void Release() => _go.Set();

        /// <summary>The client goes on with the command, and its turn is over.</summary>
        public async Task GoOn()
        {
            Release();
            await _turns.WaitAsync(Limit);
            await Clock.Turns(1).WaitAsync(Limit);
        }
    }

    /// <summary>The program does no round of its own: a look at VATSIM just before the test's would leave that one not due.</summary>
    private static Task<Run> Started(PluginRegistry? plugins = null, IClientLink? client = null) =>
        Run.Start(plugins: plugins, client: client, rounds: new ManualClock());

    private static async Task<(Run Run, HeldSend Send)> Connecting()
    {
        var run = await Started();
        await run.Host.Setup("tools", new { ticked = new[] { "msfs2024", "vpilot" } });
        await run.Filed();
        var send = new HeldSend(run, Capability.Connect);
        await send.Reached();
        Assert.Empty(run.VPilot.Sent);
        return (run, send);
    }

    /// <summary>No page here can change the picked plan, so it is set directly.</summary>
    internal static bool ReplacePlan(FlightSession session, string? callsign = null)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
        var plan = typeof(FlightSession).GetField("_plan", Any)!.GetValue(session)!;
        var field = plan.GetType().GetField("_picked", Any)!;
        var was = (PlanSummary)field.GetValue(plan)!;
        field.SetValue(plan, was with { RequestId = "another", Callsign = callsign ?? was.Callsign });
        return true;
    }

    /// <summary>K15b.1, risk 1 for the commands, and risk 3: nothing is sent later either.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("end")]
    [InlineData("plan")]
    [InlineData("notNow")]
    public async Task A_connect_is_taken_back_before_the_command_answers(string how)
    {
        var (run, send) = await Connecting();
        await using var _ = run;
        var (worker, loop) = (run.Host.Worker, new HeldLoop());
        Task? answer = null;
        try
        {
            await loop.Answered(run.Host, () => answer = how switch
            {
                "cancel" => worker.CancelAsync(run.Id),
                "end" => worker.EndAsync(run.Id),
                "plan" => run.Host.Command((s, _) => ReplacePlan(s)),
                _ => worker.SkipAskAsync(run.Id, AskId.Connect),
            });
            // Judged with the loop still held: what the pilot was told holds already.
            send.Release();
            await Task.Delay(300);
            Assert.Empty(run.VPilot.Sent);
        }
        finally
        {
            send.Release();
            loop.Release();
        }
        if (answer is Task<(CommandResult Result, Snapshot Snapshot)> said) Assert.Equal(CommandResult.Ok, (await said).Result);
        await send.GoOn();
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        if (how != "plan") return;
        // Nobody asked vPilot, so nothing says that it was asked.
        Assert.Equal("Stopped. Connect in vPilot with this callsign and type.", (await run.Ask("connect")).GetProperty("line").GetString());
    }

    /// <summary>K15b.1, risk 1 for the settings: the switch, and the program's tick.</summary>
    [Theory]
    [InlineData("vpilot/connect")]
    [InlineData("tools")]
    public async Task A_connect_is_taken_back_before_the_setting_that_ends_it_answers(string step)
    {
        var (run, send) = await Connecting();
        await using var _ = run;
        try
        {
            await WindowPressTakenBackTests.Saved(run.Host, step,
                version => step == "tools" ? new { ticked = new[] { "msfs2024" }, version } : new { on = false, version }, async () =>
                {
                    await send.GoOn();
                    Assert.Empty(run.VPilot.Sent);
                });
        }
        finally { send.Release(); }
        await run.Host.Setup("vpilot/connect", new { on = true });
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        if (step == "vpilot/connect")
            Assert.Equal("Stopped. Connect in vPilot with this callsign and type.", (await run.Ask("connect")).GetProperty("line").GetString());
    }

    /// <summary>"Stay connected" after the time parked decided, and before the disconnect is on the pipe.</summary>
    [Fact]
    public async Task A_disconnect_after_parking_is_taken_back_before_Stay_connected_answers()
    {
        await using var run = await VPilotHostTests.Landed();
        await run.Host.Setup("vpilot/disconnect-after", new { value = "after5" });
        var send = new HeldSend(run, Capability.Disconnect);
        await send.Reached();
        try { Assert.Equal(CommandResult.Ok, (await run.Host.Worker.StayConnectedAsync(run.Id).WaitAsync(Limit)).Result); }
        finally { await send.GoOn(); }
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
    }

    /// <summary>What takes nothing back leaves the connect alone, and it goes out once.</summary>
    [Fact]
    public async Task A_connect_still_wanted_is_made_once()
    {
        var (run, send) = await Connecting();
        await using var _ = run;
        try
        {
            await run.Host.Worker.ClearMessagesAsync(run.Id).WaitAsync(Limit);
            await run.Host.Worker.SettingAppliedAsync().WaitAsync(Limit);
        }
        finally { await send.GoOn(); }
        Assert.Equal([new VPilotCommand(true, "XAMPLE1", "XTWN")], run.VPilot.Sent);
        await run.Turns(20);
        Assert.Single(run.VPilot.Sent);
    }

    /// <summary>The same no between the decision and the last question: asked with what it was decided on, the flight says no.</summary>
    [Fact]
    public async Task A_connect_decided_on_another_plan_or_flight_gets_no_yes()
    {
        await using var run = await Started();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        var plan = await run.Host.Command((s, _) => s.PlanNow);
        Assert.True(await run.Host.Command((s, now) => s.StillSends(run.Id, true, plan, now)));
        Assert.False(await run.Host.Command((s, now) => s.StillSends("another", true, plan, now)));
        await run.Host.Command((s, _) => ReplacePlan(s));
        Assert.False(await run.Host.Command((s, now) => s.StillSends(run.Id, true, plan, now)));
        // A disconnect is about what is connected, not about the plan.
        Assert.True(await run.Host.Command((s, now) => s.StillSends(run.Id, false, plan, now)));
    }

    /// <summary>K15b.1 for "I'm back" after a time away, which connects in cruise: Cancel in its bar.</summary>
    [Fact]
    public async Task A_connect_after_a_time_away_is_taken_back_before_its_cancel_answers()
    {
        await using var run = await Started();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Sim(1450);
        await run.Turns(1);
        Task Says(string step) => VPilotHostTests.Until(async () =>
            (await run.Host.State()).GetProperty("flight").TryGetProperty("away", out var away) && away.GetProperty("step").GetString() == step);
        run.VPilot.Say(new VPilotState.Disconnected());
        await Says("away");
        var send = new HeldSend(run, Capability.Connect);
        run.Vatsim.Connected = null;
        await run.Host.Ok($"/api/flights/{run.Id}/away/back");
        await run.Sim(1500);
        await run.Host.PollNetwork();
        try
        {
            await send.Reached();
            await Says("connecting");
            await run.Host.Ok($"/api/flights/{run.Id}/away/cancel");
        }
        finally { await send.GoOn(); }
        Assert.Empty(run.VPilot.Sent);
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        await Says("away");
    }

    [Fact]
    public async Task An_emergency_takes_a_disconnect_back_and_refuses_every_press_that_acts()
    {
        await using var run = await Started();
        await run.Filed();
        await run.Turns(1);
        await run.Counting("connect");
        await run.Host.Ok($"/api/flights/{run.Id}/vpilot/stop", new { round = (await run.Round("connect"))!.Value });
        run.VPilot.Say(new VPilotState.Connected("XAMPLE1", "XTWN"));
        run.Vatsim.Connected = run.Vatsim.Filed;
        await run.Sim(1450);
        await run.Host.PollNetwork();
        await run.Turns(1);
        var send = new HeldSend(run, Capability.Disconnect);
        await run.Host.Ok($"/api/flights/{run.Id}/away/leave");
        if ((await run.Host.State()).GetProperty("flight").TryGetProperty("away", out var asked) && asked.GetProperty("step").GetString() == "asking") await run.Host.Ok($"/api/flights/{run.Id}/away/now");
        try
        {
            await send.Reached();
            await run.Host.Ok($"/api/flights/{run.Id}/emergency/on");
        }
        finally { await send.GoOn(); }
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        async Task Refused(string path, object? body = null)
        {
            var (status, answer) = await run.Host.Post(path, body ?? new { });
            Assert.Equal((path, System.Net.HttpStatusCode.Conflict, "held-by-emergency"), (path, status, answer.Code()));
        }
        foreach (var path in new[] { "plan/open", "booking/retry", "filing/open", "starting/anyway", "starting/rest", "away/back", "vpilot/anyway", "vpilot/again" }) await Refused($"/api/flights/{run.Id}/{path}");
        await Refused($"/api/flights/{run.Id}/next", new { disconnect = true });
        await Refused("/api/flights", new { scenario = "justFly" });
        foreach (var path in new[] { "found/go-on", "airline/choose" }) await Refused($"/api/{path}");
        await Refused("/api/airline/jumpseat", new { icao = "EDDF" });
        foreach (var press in new[] { "stay", "cancel", "end" }) Assert.DoesNotContain("held-by-emergency", $"{(await run.Host.Post($"/api/flights/{run.Id}/away/{press}")).Body}");
        await run.Host.Ok($"/api/flights/{run.Id}/emergency/off");
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
    }

    /// <summary>K15b.3: a disconnect the pilot pressed is not taken back. It goes out, and "off" is answered after it.</summary>
    [Fact]
    public async Task A_pressed_disconnect_goes_out_before_the_switch_that_goes_off_answers()
    {
        await using var run = await VPilotHostTests.Landed();
        var send = new HeldSend(run, Capability.Disconnect);
        await run.Host.Ok($"/api/flights/{run.Id}/next", new { disconnect = true });
        await send.Held;
        var off = run.Host.Setup("vpilot/connect", new { on = false });
        try
        {
            Assert.NotSame(off, await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))));
            Assert.Empty(run.VPilot.Sent);
        }
        finally { send.Release(); }
        await off;
        Assert.Equal([new VPilotCommand(false)], run.VPilot.Sent);
    }

    /// <summary>The whole program on a real pipe under a test's own name, with the companion's end in the test's hand.</summary>
    private sealed class OnThePipe : IAsyncDisposable
    {
        private readonly string _name = "wayPoint-test-" + Guid.NewGuid().ToString("N");
        private readonly VPilotPipe _pipe;
        private NamedPipeClientStream _companion = null!;
        public Run Run = null!;

        private OnThePipe(Func<IPlugin>? client) => _pipe = new(_ => { }, _name,
            client is null ? null : WayPoint.Plugins.BuiltIn.All.Where(p => p() is not OwnClient).Append(client),
            new() { SimLoop = TimeSpan.FromSeconds(30) });

        public static async Task<OnThePipe> Start(Func<IPlugin>? client = null)
        {
            var it = new OnThePipe(client);
            it.Run = await Started(it._pipe.Plugins, it._pipe.Link);
            await it.Run.Filed();
            await it.Run.Turns(1);
            it._companion = new(".", it._name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await it._companion.ConnectAsync(5000);
            await it.Say("hello 1\ndisconnected");
            await VPilotHostTests.Until(() => Task.FromResult(it._pipe.State is VPilotState.Disconnected));
            return it;
        }

        public IClientLink Link => _pipe.Link;

        public Task Say(string line) => _companion.WriteAsync(Encoding.UTF8.GetBytes(line + "\n")).AsTask();

        /// <summary>The next line on the pipe; null when none comes.</summary>
        public async Task<string?> Next(TimeSpan within)
        {
            var buffer = new byte[256];
            using var soon = new CancellationTokenSource(within);
            try { return Encoding.UTF8.GetString(buffer, 0, await _companion.ReadAsync(buffer, soon.Token)); }
            catch (OperationCanceledException) { return null; }
        }

        /// <summary>Turns until this is so. The turn that sends may still be under way.</summary>
        public async Task TurnsUntil(Task reached)
        {
            for (var i = 0; !reached.IsCompleted; i++)
            {
                Assert.True(i < 200, "nothing was ever sent");
                await Task.WhenAny(Run.Turns(1), reached).WaitAsync(Limit);
            }
        }

        public async Task Connects()
        {
            var line = Next(Limit);
            await TurnsUntil(line);
            Assert.Equal("connect 1 XAMPLE1 XTWN\n", await line);
        }

        public Task Off(string how) => how == "cancel" ? Run.Host.Ok($"/api/flights/{Run.Id}/cancel") : Run.Host.Setup("vpilot/connect", new { on = false });

        public async Task<string?> Line() => (await Run.Ask("connect")).GetProperty("line").GetString();

        public async ValueTask DisposeAsync()
        {
            await Run.DisposeAsync().AsTask().WaitAsync(Limit);
            await _companion.DisposeAsync();
            _pipe.Dispose();
        }
    }

    /// <summary>The program's own client, which hangs over a connect before it sends its line.</summary>
    private sealed class HangingClient : IPlugin, INetworkClient, IConnects, IDisconnects
    {
        private readonly OwnClient _own = new();
        public TaskCompletionSource Hangs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>It says that it is working on it, whatever became of its line.</summary>
        public bool SaysWorking { get; init; }
        /// <summary>Whether its line went out in the end.</summary>
        public TaskCompletionSource<bool> Sent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public PluginManifest Manifest => _own.Manifest;
        public NetworkClientFacts Facts => _own.Facts;
        public void Start(IPluginHost host) => _own.Start(host);
        public Answer<ClientHeard> Hear(string line) => _own.Hear(line);
        public Task<Answer<ActState>> DisconnectAsync(int number, CancellationToken ct) => _own.DisconnectAsync(number, ct);
        public async Task<Answer<ActState>> ConnectAsync(ClientConnect connect, CancellationToken ct)
        {
            Hangs.TrySetResult();
            await Gate.Task;
            var sent = await _own.ConnectAsync(connect, CancellationToken.None);
            Sent.TrySetResult(sent.Known);
            return SaysWorking ? Answer.Of(ActState.Working) : sent;
        }
    }

    /// <summary>Risks 1 and 2: the plugin hangs before it sends. The answer waits for nothing, and its line comes too late.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("switch")]
    public async Task A_plugin_that_hangs_holds_no_answer_and_its_connect_never_reaches_the_pipe(string how)
    {
        var client = new HangingClient();
        await using var pipe = await OnThePipe.Start(() => client);
        try
        {
            await pipe.TurnsUntil(client.Hangs.Task);
            var pressed = System.Diagnostics.Stopwatch.StartNew();
            await pipe.Off(how);
            Assert.InRange(pressed.Elapsed, TimeSpan.Zero, ClientHandling.AnswerLimit - TimeSpan.FromSeconds(1));
        }
        finally { client.Gate.TrySetResult(); }
        Assert.False(await client.Sent.Task.WaitAsync(Limit));
        Assert.True(await pipe.Next(TimeSpan.FromMilliseconds(500)) is null or "");
    }

    /// <summary>A connect taken back ends at once, so what the pilot asks of vPilot next has its turn: also while the plugin hangs, or says it is working on it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_connect_taken_back_frees_the_clients_turn(bool goesOn)
    {
        var client = new HangingClient { SaysWorking = true };
        await using var pipe = await OnThePipe.Start(() => client);
        try
        {
            await pipe.TurnsUntil(client.Hangs.Task);
            await pipe.Off("cancel");
            if (goesOn)
            {
                client.Gate.TrySetResult();
                Assert.False(await client.Sent.Task.WaitAsync(Limit));
            }
            await pipe.Run.Host.ConnectTurn().WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally { client.Gate.TrySetResult(); }
    }

    private static object? OfThePipe(IClientLink link, string field) => typeof(ClientPipe).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(link);

    /// <summary>The connect waits behind another line that is being written, and is taken back there.</summary>
    [Fact]
    public async Task A_connect_that_waits_for_the_pipes_writer_is_taken_back()
    {
        var client = new HangingClient();
        client.Gate.TrySetResult();
        await using var pipe = await OnThePipe.Start(() => client);
        var writer = (SemaphoreSlim)OfThePipe(pipe.Link, "_writing")!;
        Assert.True(await writer.WaitAsync(Limit));
        try
        {
            await pipe.TurnsUntil(client.Hangs.Task);
            // Its place is taken by its line, which now waits.
            await VPilotHostTests.Until(() => Task.FromResult(OfThePipe(pipe.Link, "_commanded") is null));
            Assert.False(client.Sent.Task.IsCompleted);
            await pipe.Off("cancel").WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally { writer.Release(); }
        Assert.False(await client.Sent.Task.WaitAsync(Limit));
        Assert.True(await pipe.Next(TimeSpan.FromMilliseconds(500)) is null or "");
    }

    /// <summary>The pipe is gone when the line's turn comes: it is not said to go out, so it can still be taken back.</summary>
    [Fact]
    public async Task A_line_whose_pipe_has_gone_was_never_on_its_way()
    {
        var name = "wayPoint-test-" + Guid.NewGuid().ToString("N");
        using var pipe = new VPilotPipe(_ => { }, name);
        pipe.Listen(true);
        await using var companion = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await companion.ConnectAsync(5000);
        await companion.WriteAsync("hello 1\ndisconnected\n"u8.ToArray());
        await VPilotHostTests.Until(() => Task.FromResult(pipe.State is VPilotState.Disconnected));
        var writer = (SemaphoreSlim)OfThePipe(pipe.Link, "_writing")!;
        Assert.True(await writer.WaitAsync(Limit));
        var asked = false;
        Task<ClientAnswer> sent;
        try
        {
            sent = pipe.Link.SendAsync(new(true, "XAMPLE1", "XTWN"), pipe.Flight, () => asked = true, default);
            await VPilotHostTests.Until(() => Task.FromResult(OfThePipe(pipe.Link, "_number") is 1 && OfThePipe(pipe.Link, "_commanded") is null));
            pipe.Listen(false);
        }
        finally { writer.Release(); }
        Assert.Equal(ClientAnswer.NoAnswer, await sent.WaitAsync(Limit));
        Assert.False(asked);
    }

    /// <summary>K15b.2: it is on the pipe, so the answer comes with vPilot's, and the page says how it stands.</summary>
    [Theory]
    [InlineData("cancel")]
    [InlineData("switch")]
    public async Task A_connect_on_the_pipe_is_waited_for(string how)
    {
        await using var pipe = await OnThePipe.Start();
        await pipe.Connects();
        var off = pipe.Off(how);
        Assert.NotSame(off, await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))));
        // The session goes on meanwhile.
        Assert.True(await pipe.Run.Host.Command((_, _) => true).WaitAsync(TimeSpan.FromSeconds(1)));
        await pipe.Say("taken 1");
        await off;
        if (how == "switch") Assert.Equal("Not known if vPilot connected. Look there.", await pipe.Line());
        Assert.True(await pipe.Next(TimeSpan.FromMilliseconds(500)) is null or "");
    }

    /// <summary>K15b.2, risk 2: on the pipe and nobody answers. The answer comes at the limit, and nobody knows.</summary>
    [Fact]
    public async Task A_connect_nobody_answers_ends_the_wait_at_the_limit_and_the_page_cant_tell()
    {
        await using var pipe = await OnThePipe.Start();
        await pipe.Connects();
        var waits = pipe.Run.Waits;
        var off = pipe.Off("switch");
        // On a clock that stands there is no answer.
        Assert.NotSame(off, await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))));
        await pipe.Run.LimitIsOver(off, waits);
        Assert.Equal("vPilot didn't answer. If it isn't connected, connect there.", await pipe.Line());
    }

    /// <summary>Risk 2 at the exit: the press that waits is answered, and the program ends.</summary>
    [Fact]
    public async Task The_exit_ends_the_wait()
    {
        await using var pipe = await OnThePipe.Start();
        await pipe.Connects();
        var worker = pipe.Run.Host.Worker;
        var cancel = worker.CancelAsync(pipe.Run.Id);
        Assert.NotSame(cancel, await Task.WhenAny(cancel, Task.Delay(500)));
        var pressed = System.Diagnostics.Stopwatch.StartNew();
        await pipe.Run.Host.StopWorker().WaitAsync(Limit);
        Assert.Equal(CommandResult.Ok, (await cancel.WaitAsync(Limit)).Result);
        Assert.InRange(pressed.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(4));
    }

    /// <summary>A way to the client that took the command and never comes back, also not at its limit.</summary>
    private sealed class HungLink : IClientLink
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ClientAnswer> Back { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ClientState State => new ClientState.Disconnected();
        public Action Changed { get; set; } = () => { };
        public int Speaks => 2;
        public Action<AtcSaid> Said { get; set; } = _ => { };
        public Func<string, bool> Allowed { get; set; } = _ => false;
        public void Listen(bool on) { }
        public Task<ClientAnswer> SendAsync(ClientCommand command, FlightRoles? flight, Func<bool> goesOut, CancellationToken ct)
        {
            Assert.True(goesOut());
            Asked.TrySetResult();
            return Back.Task;
        }
    }

    /// <summary>Risk 2: even then the pilot is answered at the limit, and the session was never held.</summary>
    [Fact]
    public async Task A_way_to_the_client_that_never_comes_back_holds_an_answer_no_longer_than_the_limit()
    {
        var link = new HungLink();
        await using var run = await Started(client: link);
        try
        {
            await run.Filed();
            for (var i = 0; !link.Asked.Task.IsCompleted && i < 200; i++) await Task.WhenAny(run.Turns(1), link.Asked.Task).WaitAsync(Limit);
            await link.Asked.Task.WaitAsync(Limit);
            var waits = run.Waits;
            var off = run.Host.Setup("vpilot/connect", new { on = false });
            Assert.True(await run.Host.Command((_, _) => true).WaitAsync(TimeSpan.FromSeconds(1)));
            Assert.NotSame(off, await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))));
            await run.LimitIsOver(off, waits);
        }
        finally { link.Back.TrySetResult(ClientAnswer.NoAnswer); }
    }
}
