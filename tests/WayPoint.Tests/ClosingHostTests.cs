using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Closing;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A closer that only notes what it was asked.</summary>
internal sealed class NotingCloser : IToolCloser
{
    public List<(string Tool, string? Executable)> Asked { get; } = [];
    public Func<string, ToolClosed> Answer { get; set; } = _ => new(CloseResult.Closed);
    /// <summary>What a look says of a tool's rights; null: not known.</summary>
    public Func<string, bool?> Rights { get; set; } = _ => null;
    public bool? NeedsRights(string tool, string? executable) => Rights(tool);
    /// <summary>While set, an asked tool has not answered.</summary>
    public TaskCompletionSource? Held { get; set; }

    public async Task<ToolClosed> CloseAsync(string tool, string? executable, CancellationToken ct)
    {
        lock (Asked) Asked.Add((tool, executable));
        if (Held is { } held) await held.Task.WaitAsync(ct);
        return Answer(tool);
    }
}

internal sealed class CountingWatch : IProgramWatch
{
    public FixedProgramWatch Inner { get; } = new();
    public int Reads;

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools)
    {
        Interlocked.Increment(ref Reads);
        lock (Inner) return Inner.Running(tools);
    }

    public void Set(string tool, bool? running)
    {
        lock (Inner) Inner.States[tool] = running;
    }
}

internal sealed class Tooling
{
    public CountingWatch Watch { get; } = new();
    public NotingCloser Closer { get; } = new();
    public SaidReport Pegasus { get; } = new();
    public ManualClock Clock { get; } = new();
    /// <summary>The closing rounds told before anything was asked.</summary>
    public List<int> Rounds { get; } = [];
    /// <summary>The plugins that may hold their program back: Pegasus on <see cref="Pegasus"/>, unless a test brings its own.</summary>
    public IReadOnlyList<Filled<IClosingGuard>>? Guards { get; init; }
    public ClosingParts Parts => new(Watch, Closer, new FixedProgramDetector(Support.Programs).Executable, Guards ?? PegasusOn.Guards(Pegasus), Clock, r => { lock (Rounds) Rounds.Add(r); });
}

public sealed class ClosingHostTests
{
    internal static async Task On(Host host)
    {
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky", "vpilot" } });
        await host.Setup("closing", new { on = true });
    }

    /// <summary>The sim is seen running, then gone.</summary>
    internal static async Task Gone(Host host, Tooling tools)
    {
        await host.PollClosing();
        tools.Clock.Advance(TimeSpan.FromSeconds(5));
        await host.PollClosing();
        tools.Watch.Set(ProgramId.Msfs2024, false);
        tools.Clock.Advance(TimeSpan.FromSeconds(5));
        await host.PollClosing();
    }

    internal static async Task Countdown(Host host, Tooling tools, int seconds = 30)
    {
        for (var i = 0; i < seconds; i++)
        {
            tools.Clock.Advance(TimeSpan.FromSeconds(1));
            await host.PollClosing();
        }
        if (tools.Closer.Held is null) await host.ClosingAnswered();
    }

    private static async Task<JsonElement?> Closing(Host host) =>
        (await host.State()).TryGetProperty("closing", out var closing) ? closing : null;

    private static async Task<string?> State(Host host) => (await Closing(host))?.GetProperty("state").GetString();

    [Fact]
    public async Task The_ticked_tools_are_asked_after_30_s_with_their_program_files()
    {
        var tools = new Tooling();
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        Assert.Equal("countdown", await State(host));
        // No flight is there, and a restart now would leave them all open.
        Assert.Equal((null, true), (host.Latest.Flight, host.Latest.FlightOpen));
        await Countdown(host, tools, 29);
        Assert.Empty(tools.Closer.Asked);
        Assert.True(host.Latest.FlightOpen);
        await Countdown(host, tools, 1);
        Assert.False(host.Latest.FlightOpen);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.VPilot], tools.Closer.Asked.Select(a => a.Tool).Order());
        Assert.All(tools.Closer.Asked, a => Assert.EndsWith(Support.Programs.ProcessName(a.Tool) + ".exe", a.Executable));
        Assert.Null(await Closing(host));
        // Nothing of Pegasus, which is not ticked, was read.
        Assert.Equal(0, tools.Pegasus.Reads);
    }

    [Fact]
    public async Task The_page_is_sent_which_apps_were_seen_to_run_as_administrator()
    {
        var tools = new Tooling { Closer = { Rights = t => t == ProgramId.VPilot ? true : null, Answer = t => new(CloseResult.LeftOpen, LeftOpen.Refused) { Administrator = t == ProgramId.VPilot } } };
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        Assert.False((await host.State()).GetProperty("setup").TryGetProperty("closeAdministrators", out _));
        await host.Setup("closing/administrator", new { on = true });
        Assert.True((await host.State()).GetProperty("setup").GetProperty("closeAdministrators").GetBoolean());
        await Gone(host, tools);
        await Countdown(host, tools, 2);
        var seen = Assert.Single((await Closing(host))!.Value.GetProperty("administrator").EnumerateArray());
        Assert.Equal(ProgramId.VPilot, seen.GetProperty("id").GetString());
        await Countdown(host, tools, 28);
        var left = (await Closing(host))!.Value;
        Assert.False(left.TryGetProperty("administrator", out _));
        Assert.Equal([ProgramId.VPilot], left.GetProperty("tools").EnumerateArray().Where(t => t.TryGetProperty("administrator", out var is_) && is_.GetBoolean())
            .Select(t => t.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task Off_reads_and_closes_nothing()
    {
        var tools = new Tooling();
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky", "vpilot", "pegasus" } });
        tools.Watch.Set(ProgramId.Msfs2024, false);
        await Countdown(host, tools, 60);
        Assert.Equal((0, 0, 0), (tools.Watch.Reads, tools.Pegasus.Reads, tools.Closer.Asked.Count));
        Assert.Null(await Closing(host));
    }

    [Fact]
    public async Task Keep_them_open_and_a_stale_Keep_is_refused()
    {
        var tools = new Tooling();
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        var round = (await Closing(host))!.Value.GetProperty("round").GetInt32();
        foreach (var body in new object[] { new { round = round + 1 }, new { } })
        {
            var (status, answer) = await host.Post("/api/closing/keep", body);
            Assert.Equal((HttpStatusCode.Conflict, "closing-over"), (status, answer.Code()));
            Assert.Equal("That wait is over. Nothing was changed.", answer.GetProperty("error").GetProperty("message").GetString());
        }
        Assert.Equal("countdown", await State(host));
        var kept = await host.Ok("/api/closing/keep", new { round });
        Assert.False(kept.TryGetProperty("closing", out _));
        await Countdown(host, tools, 60);
        Assert.Empty(tools.Closer.Asked);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Post("/api/closing/keep", new { round })).Status);
    }

    [Fact]
    public async Task A_lost_connection_is_not_an_exit()
    {
        var tools = new Tooling();
        var source = new PumpedSource();
        await using var host = await Host.Start(source, closing: tools.Parts);
        await On(host);
        var sink = await source.Sink;
        sink.TryWrite(new SimConnected(T0, "Example sim"));
        sink.TryWrite(new SimClosed(T0));
        await Countdown(host, tools, 60);
        Assert.Null(await Closing(host));
        Assert.Empty(tools.Closer.Asked);
    }

    [Fact]
    public async Task A_flight_that_ends_the_sim_in_the_air_blocks_the_exit_even_after_End()
    {
        var tools = new Tooling();
        await using var host = await Host.Start(new InterruptedSource(), closing: tools.Parts);
        await On(host);
        var state = await host.Until(s => s.GetProperty("flight") is { ValueKind: JsonValueKind.Object } f && f.GetProperty("status").GetString() == "interrupted");
        await Gone(host, tools);
        Assert.Null(await Closing(host));
        var flight = state.GetProperty("flight");
        var interruption = flight.GetProperty("interruption");
        await host.Ok($"/api/flights/{flight.GetProperty("id").GetString()}/end", new
        {
            at = interruption.GetProperty("at"), onEnd = interruption.GetProperty("onEnd"),
            recordingSince = interruption.GetProperty("recordingSince"), keptSince = interruption.GetProperty("keptSince"),
            keptFlights = interruption.GetProperty("keptFlights"), droppedSince = interruption.GetProperty("droppedSince"),
            resumeWaits = interruption.GetProperty("resumeWaits"), resumeSplits = interruption.GetProperty("resumeSplits"),
        });
        await Countdown(host, tools, 60);
        Assert.Empty(tools.Closer.Asked);
    }

    [Fact]
    public async Task A_flight_at_the_gate_keeps_the_tools_until_the_pilot_stops_for_tonight_and_closes_them()
    {
        var tools = new Tooling { Closer = { Rights = t => t == ProgramId.VPilot } };
        var source = new GatedSource(40, stands: [60]);
        await using var host = await Host.Start(source, closing: tools.Parts);
        await On(host);
        await host.Ok("/api/flights", new { scenario = "justFly", from = "XEXA", to = "XEXB" });
        source.Release();
        var state = await host.Until(s => s.GetProperty("flight").TryGetProperty("atGate", out _));
        await Gone(host, tools);
        await Countdown(host, tools, 120);
        Assert.Null(await Closing(host));
        Assert.Empty(tools.Closer.Asked);

        await host.Ok($"/api/flights/{state.GetProperty("flight").GetProperty("id").GetString()}/tonight");
        await host.PollClosing();
        Assert.Equal("asks", await State(host));
        Assert.Equal(ProgramId.VPilot, Assert.Single((await Closing(host))!.Value.GetProperty("administrator").EnumerateArray()).GetProperty("id").GetString());
        await Countdown(host, tools, 60);
        Assert.Empty(tools.Closer.Asked);
        var round = (await Closing(host))!.Value.GetProperty("round").GetInt32();
        Assert.Equal(HttpStatusCode.Conflict, (await host.Post("/api/closing/now", new { round = round + 1 })).Status);
        await host.Ok("/api/closing/now", new { round });
        await Countdown(host, tools, 2);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.VPilot], tools.Closer.Asked.Select(a => a.Tool).Order());
    }

    [Fact]
    public async Task A_slow_closer_does_not_hold_the_loop_or_the_session()
    {
        var tools = new Tooling();
        tools.Closer.Held = new();
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        await Countdown(host, tools);
        Assert.Equal("closing", await State(host));
        // The sim is read while the tools are still waited for.
        tools.Watch.Set(ProgramId.Msfs2024, true);
        tools.Clock.Advance(TimeSpan.FromSeconds(1));
        await host.PollClosing();
        Assert.Null(await Closing(host));
        tools.Closer.Held.SetResult();
        await host.ClosingAnswered();
        Assert.Null(await Closing(host));
    }

    [Fact]
    public async Task Stopping_during_a_wait_ends_promptly()
    {
        var tools = new Tooling();
        tools.Closer.Held = new();
        var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        await Countdown(host, tools);
        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, tools.Closer.Asked.Count);
    }

    [Fact]
    public async Task No_executable_path_leaves_the_core_and_a_closer_that_throws_is_named()
    {
        var tools = new Tooling();
        tools.Closer.Answer = tool => tool == ProgramId.VPilot
            ? throw new InvalidOperationException(@"C:\ExampleTools\secret") : new(CloseResult.LeftOpen, LeftOpen.OtherPlace);
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        await Countdown(host, tools);
        var state = (await host.State()).GetRawText();
        Assert.Contains("otherPlace", state);
        Assert.Contains("cantTell", state);
        var setup = (await host.Http.GetFromJsonAsync<JsonElement>("/api/setup")).GetRawText();
        using var socket = await host.Socket();
        var sent = (await Host.Read(socket)).GetRawText() + (await Host.Read(socket)).GetRawText();
        foreach (var text in new[] { state, setup, sent }.Concat(host.Log))
            Assert.DoesNotContain("ExampleTools", text);
        Assert.Contains(host.Log, line => line == "activeSky is left open: OtherPlace.");
    }

    [Fact]
    public async Task A_declined_app_is_named_on_the_page()
    {
        var tools = new Tooling();
        tools.Closer.Answer = tool => tool == ProgramId.ActiveSky ? new(CloseResult.LeftOpen, LeftOpen.Declined) : new(CloseResult.Closed);
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await On(host);
        await Gone(host, tools);
        var round = (await Closing(host))!.Value.GetProperty("round").GetInt32();
        await Countdown(host, tools);
        var closing = (await Closing(host))!.Value;
        Assert.Equal("left", closing.GetProperty("state").GetString());
        Assert.Equal(["activeSky:declined"], closing.GetProperty("tools").EnumerateArray()
            .Select(t => $"{t.GetProperty("id").GetString()}:{t.GetProperty("why").GetString()}"));
        Assert.Contains(host.Log, line => line == "activeSky is left open: Declined.");
        // The round was told once, before its tools were asked.
        Assert.Equal([round], tools.Rounds);
    }

    [Fact]
    public async Task A_program_left_open_is_still_named_after_Done_and_a_restart_and_not_asked_again()
    {
        using var folder = new TempFolder();
        var (tools, source) = (new Tooling(), new PumpedSource());
        tools.Closer.Answer = tool => tool == ProgramId.ActiveSky ? new(CloseResult.LeftOpen, LeftOpen.Declined) : new(CloseResult.Closed);
        await using (var host = await Host.Start(source, folder: folder, closing: tools.Parts))
        {
            await host.SetUp();
            await On(host);
            var id = (await host.Ok("/api/flights", Calls.Free)).GetProperty("flight").GetProperty("id").GetString();
            await AppsHostTests.Fly(host, source);
            await Gone(host, tools);
            await Countdown(host, tools);
            Assert.Equal("left", await State(host));
            await host.Ok($"/api/flights/{id}/done");
            await host.PollClosing();
        }
        var asked = tools.Closer.Asked.Count;
        PumpedSource later = new();
        later.Hand.Advance(source.Hand.GetUtcNow() - later.Hand.GetUtcNow());
        await using var again = await Host.Start(later, folder: folder, closing: tools.Parts);
        await again.PollClosing();
        await Countdown(again, tools);
        var left = Assert.Single((await Closing(again))!.Value.GetProperty("tools").EnumerateArray());
        Assert.Equal(("activeSky", "declined", asked), (left.GetProperty("id").GetString(), left.GetProperty("why").GetString(), tools.Closer.Asked.Count));
    }

    [Fact]
    public async Task The_fixture_script_reaches_countdown_closed_and_left_open()
    {
        var at = TimeSpan.FromSeconds(2860);
        var fixtures = Path.Combine(AppContext.BaseDirectory, "fixtures");
        var script = new ClosingScript(Path.Combine(fixtures, "closing", "example.jsonl"), () => at);
        var clock = new ManualClock();
        var parts = new ClosingParts(new ScriptedProgramWatch(script), new ScriptedToolCloser(script),
            new FixedProgramDetector(Support.Programs).Executable, PegasusOn.Guards(new FixtureProgramLog(Path.Combine(fixtures, "pegasus", "example.jsonl"), () => at)), clock);
        await using var host = await Host.Start(new QuietSource(), closing: parts);
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky", "vpilot", "pegasus" } });
        await host.Setup("closing", new { on = true });
        async Task Turns(int count)
        {
            for (var i = 0; i < count; i++)
            {
                clock.Advance(TimeSpan.FromSeconds(1));
                await host.PollClosing();
            }
        }
        async Task<string> Lines() => string.Join(" ", (await Closing(host))?.GetProperty("tools").EnumerateArray()
            .Select(t => $"{t.GetProperty("id").GetString()}:{t.GetProperty("state").GetString()}") ?? []);
        await Turns(6);
        at = TimeSpan.FromSeconds(2865);
        await Turns(6);
        Assert.Equal("countdown", await State(host));
        await Turns(30);
        await host.ClosingAnswered();
        Assert.Equal("pegasus:waiting activeSky:leftOpen", await Lines());
        Assert.False(script.Running(ProgramId.VPilot));
        at = TimeSpan.FromSeconds(2900);
        await Turns(40);
        await host.ClosingAnswered();
        // The log shows the report being sent and nothing that says it went through: Pegasus stays.
        Assert.Equal("pegasus:waiting activeSky:leftOpen", await Lines());
        Assert.Equal("reportUnproven", (await Closing(host))!.Value.GetProperty("tools").EnumerateArray()
            .Single(t => t.GetProperty("id").GetString() == "pegasus").GetProperty("why").GetString());
        Assert.True(script.Running(ProgramId.Pegasus));
    }
}
