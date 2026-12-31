using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests.Plugins;

/// <summary>The Pegasus plugin with a fault in what it hears, what it says of closing, or its start.</summary>
internal sealed class FaultyPegasus : IPlugin, IFlightTracker, IStartsFlights, ICompletesFlights, ISubmitsReports, IClosingGuard
{
    private readonly PegasusPlugin _inner = new();

    public PluginManifest Manifest => _inner.Manifest;
    public Action? Starts { get; init; }
    public Func<Answer<ImmutableList<TrackerSign>>>? Hears { get; set; }
    public Func<bool, Task<Answer<ClosingWait>>>? Waits { get; set; }
    /// <summary>Whether the report was proven, at each question.</summary>
    public ConcurrentQueue<bool> Proven { get; } = [];

    public void Start(IPluginHost host)
    {
        Starts?.Invoke();
        _inner.Start(host);
    }

    public Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines) => Hears is { } hears ? hears() : _inner.Hear(lines);

    public Task<Answer<TrackerLook>> LookAsync(TrackedFlight? flight, CancellationToken ct) => _inner.LookAsync(flight, ct);
    public Task<Answer<ActState>> StartAsync(TrackerPress press, CancellationToken ct) => _inner.StartAsync(press, ct);
    public Task<Answer<ActState>> CompleteAsync(TrackerPress press, CancellationToken ct) => _inner.CompleteAsync(press, ct);
    public Task<Answer<ActState>> SubmitAsync(TrackerPress press, CancellationToken ct) => _inner.SubmitAsync(press, ct);

    public Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct)
    {
        Proven.Enqueue(reportProven);
        return Waits is { } waits ? waits(reportProven) : _inner.WaitAsync(reportProven, ct);
    }
}

/// <summary>K16: the flight tracker's log and its wait at closing, with every fault the plugin can have.</summary>
public sealed class FlightTrackerTests
{
    private const string Started = "Telemetry recording started", Sent = "Sending PIREP";

    /// <summary>A log that gets its lines from the test.</summary>
    private sealed class Lines : IProgramLog
    {
        private ImmutableList<string> _new = [];
        public int Reads { get; private set; }
        public bool CutShort { get; set; }
        public void Add(params string[] lines) => _new = _new.AddRange(lines);

        public LogLines Since(string watch)
        {
            Reads++;
            var lines = _new;
            _new = [];
            return new(!CutShort, lines);
        }

        /// <summary>The whole log, the oldest line first; null: it can't be read.</summary>
        public string[]? Whole { get; set; } = [];
        public bool? Back(Func<string, bool> found, CancellationToken ct = default) => Whole?.Reverse().Any(found);
    }

    private const string Own = "Starting Pegasus";

    [Theory]
    [InlineData("tracked, Pegasus started", true)]
    [InlineData("Pegasus started, refused", true)]
    [InlineData("Pegasus started, tracked", false)]
    [InlineData("Pegasus started, sent", false)]
    [InlineData("no start in reach", false)]
    [InlineData("unreadable", null)]
    [InlineData("the plugin throws", null)]
    public async Task What_is_held_is_read_back_to_the_trackers_own_last_start_and_told_to_no_log(string how, bool? nothing)
    {
        var (plugin, said) = (new FaultyPegasus(), new List<string>());
        var log = new Lines { Whole = how switch
        {
            "tracked, Pegasus started" => [Own, Started, "marker line", Own, "marker line"],
            "Pegasus started, refused" => [Own, "marker Flight could not be started"],
            "Pegasus started, tracked" => [Own, "marker " + Started],
            "Pegasus started, sent" => [Own, "marker " + Sent],
            "unreadable" => null,
            _ => ["marker line"],
        } };
        if (how == "the plugin throws") plugin.Hears = () => throw new InvalidOperationException("marker line");
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log, said: said.Add).Filler<IFlightTracker>()!);
        Assert.Equal(nothing, await tracking.NothingHeldAsync(default));
        // Where the flight is read on from is not moved.
        Assert.Equal(0, log.Reads);
        Assert.DoesNotContain("marker", string.Join('\n', said));
    }

    // K16.1: what the lines say.

    public static TheoryData<string> Deaf => ["throws", "nothing", "can't tell", "more signs than lines", "a sign there is not"];

    private static Answer<ImmutableList<TrackerSign>> Fault(string how) => how switch
    {
        "throws" => throw new InvalidOperationException(@"C:\Example\marker"),
        "nothing" => null!,
        "can't tell" => Answer.CantTell<ImmutableList<TrackerSign>>("an example"),
        "more signs than lines" => Answer.Of(ImmutableList.Create(TrackerSign.ReportSending, TrackerSign.ReportSending)),
        _ => Answer.Of(ImmutableList.Create((TrackerSign)77)),
    };

    [Theory]
    [MemberData(nameof(Deaf))]
    public async Task Lines_the_plugin_does_not_understand_are_can_t_tell_and_are_given_to_it_again(string how)
    {
        var (plugin, log, said) = (new FaultyPegasus(), new Lines(), new List<string>());
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log, said: said.Add).Filler<IFlightTracker>()!);
        Assert.Equal(TrackerRead.Nothing, await tracking.ReadAsync("f", default));
        Assert.False(tracking.Behind);

        plugin.Hears = () => Fault(how);
        log.Add(Started);
        Assert.Equal(TrackerRead.Unreadable, await tracking.ReadAsync("f", default));
        Assert.True(tracking.Behind && tracking.Missed);
        // Nothing is read on before these are understood.
        log.Add(Sent);
        Assert.Equal(TrackerRead.Unreadable, await tracking.ReadAsync("f", default));
        Assert.Equal(2, log.Reads);
        plugin.Hears = null;
        Assert.Equal([TrackerSign.TrackingStarted], (await tracking.ReadAsync("f", default)).Signs);
        Assert.False(tracking.Behind || tracking.Missed);
        Assert.Equal([TrackerSign.ReportSending], (await tracking.ReadAsync("f", default)).Signs);
        Assert.DoesNotContain("marker", string.Join('\n', said));
    }

    [Fact]
    public async Task A_plugin_that_is_off_after_its_faults_leaves_the_log_unread_and_another_flight_begins_anew()
    {
        var (plugin, log) = (new FaultyPegasus { Hears = () => Fault("throws") }, new Lines());
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log).Filler<IFlightTracker>()!);
        log.Add(Started);
        for (var i = 0; i < 3; i++) Assert.False((await tracking.ReadAsync("f", default)).Readable);
        plugin.Hears = null;
        Assert.False((await tracking.ReadAsync("f", default)).Readable);
        Assert.True(tracking.Behind);
        // Of another flight nothing was missed yet.
        Assert.True((await tracking.ReadAsync("g", default)).Readable);
        Assert.False(tracking.Behind || tracking.Missed);
    }

    /// <summary>The log broke off in the middle of a read. What was read of it waits, and is still not the whole.</summary>
    [Fact]
    public async Task Lines_given_again_keep_that_the_log_was_not_read_to_its_end()
    {
        var (plugin, log) = (new FaultyPegasus { Hears = () => Fault("throws") }, new Lines { CutShort = true });
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log).Filler<IFlightTracker>()!);
        log.Add(Started);
        Assert.Equal(TrackerRead.Unreadable, await tracking.ReadAsync("f", default));
        (plugin.Hears, log.CutShort) = (null, false);
        var read = await tracking.ReadAsync("f", default);
        Assert.Equal((false, TrackerSign.TrackingStarted), (read.Readable, Assert.Single(read.Signs)));
        Assert.Equal(1, log.Reads);
        // Read whole again.
        Assert.Equal(TrackerRead.Nothing, await tracking.ReadAsync("f", default));
    }

    /// <summary>With the times of the program: the round it is asked in goes on to the loading program.</summary>
    [Fact]
    public async Task A_plugin_that_hangs_holds_the_round_for_its_own_short_time_once_and_nothing_is_read_twice()
    {
        using var never = new ManualResetEventSlim();
        var (plugin, log) = (new FaultyPegasus(), new Lines());
        plugin.Hears = () => { never.Wait(); return null!; };
        // Never off here: on a busy PC the call may take a while to come back.
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log, new() { FailuresInARow = int.MaxValue }).Filler<IFlightTracker>()!);
        log.Add(Started);
        var began = Stopwatch.GetTimestamp();
        Assert.False((await tracking.ReadAsync("f", default)).Readable);
        Assert.False((await tracking.ReadAsync("f", default)).Readable);
        // Ten seconds is what any other call may take; twice the short time would be four.
        Assert.InRange(Stopwatch.GetElapsedTime(began), FlightTracking.HearWait - TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(8));
        Assert.Equal(1, log.Reads);
        plugin.Hears = null;
        never.Set();
        TrackerRead read;
        for (var tries = 0; !(read = await tracking.ReadAsync("f", default)).Readable && tries < 300; tries++) await Task.Delay(50);
        Assert.Equal([TrackerSign.TrackingStarted], read.Signs);
        Assert.Equal(1, log.Reads);
    }

    [Fact]
    public async Task A_plugin_that_never_comes_back_is_given_up_and_its_lines_are_kept()
    {
        using var never = new ManualResetEventSlim();
        var (plugin, log) = (new FaultyPegasus(), new Lines());
        plugin.Hears = () => { never.Wait(); return null!; };
        var tracking = new FlightTracking(log, PegasusOn.Registry(() => plugin, log, new() { Elsewhere = TimeSpan.FromMilliseconds(100) }).Filler<IFlightTracker>()!);
        log.Add(Started);
        Assert.False((await tracking.ReadAsync("f", default)).Readable);
        Assert.True(tracking.Behind);
        never.Set();
    }

    [Fact]
    public void The_plugin_asks_to_find_read_start_and_close_its_program_to_look_and_press_in_its_window_and_for_nothing_else() => Assert.Equal(
        [Capability.InstallRead, Capability.FilesRead, Capability.ProgramStart, Capability.ProgramClose, Capability.WindowRead, Capability.WindowPress,
            Capability.TrackerStart, Capability.TrackerComplete, Capability.TrackerSubmit], new PegasusPlugin().Manifest.Capabilities);

    // K16.2, risks 2 and 3: what it says of closing.

    /// <summary>MSFS closes with three programs ticked, and only this Pegasus plugin on this log.</summary>
    private static async Task<(string View, IReadOnlyList<string> Asked, string Everything)> Close(FaultyPegasus plugin, IProgramLog? log = null, int after = 0, PluginLimits? limits = null)
    {
        ConcurrentQueue<string> said = [];
        var tools = new Tooling { Guards = PegasusOn.Registry(() => plugin, log ?? new SaidReport(), limits, said.Enqueue).Filling<IClosingGuard>() };
        await using var host = await Host.Start(new QuietSource(), closing: tools.Parts);
        await host.Setup("tools", new { ticked = new[] { "msfs2024", "activeSky", "vpilot", "pegasus" } });
        await host.Setup("closing", new { on = true });
        await ClosingHostTests.Gone(host, tools);
        await ClosingHostTests.Countdown(host, tools, 29);
        Assert.Empty(tools.Closer.Asked);
        // Whatever the plugin does, the others are asked in the second they always were.
        await ClosingHostTests.Countdown(host, tools, 1);
        Assert.Equal([ProgramId.ActiveSky, ProgramId.VPilot], tools.Closer.Asked.Select(a => a.Tool).Where(t => t != ProgramId.Pegasus).Order());
        if (after > 0) await ClosingHostTests.Countdown(host, tools, after);
        var state = await host.State();
        var view = state.TryGetProperty("closing", out var closing)
            ? string.Join(" ", closing.GetProperty("tools").EnumerateArray().Select(t => $"{t.GetProperty("id").GetString()}:{t.GetProperty("state").GetString()}:{t.GetProperty("why").GetString()}")) : "";
        return (view, tools.Closer.Asked.Select(a => a.Tool).ToList(), string.Join('\n', [state.GetRawText(), .. host.Log, .. said]));
    }

    private const string CantTell = "pegasus:waiting:pegasusCantTell";

    public static TheoryData<string> Faults => ["fails at the start", "throws", "throws later", "answers nothing", "can't tell", "an empty reason", "a reason nobody knows", "a reason of another program"];

    [Theory]
    [MemberData(nameof(Faults))]
    public async Task With_no_proper_answer_Pegasus_stays_and_the_others_close_in_time(string how)
    {
        static Task<Answer<ClosingWait>> Because(string why) => Task.FromResult(Answer.Of(new ClosingWait(why)));
        var plugin = new FaultyPegasus
        {
            Starts = how == "fails at the start" ? () => throw new InvalidOperationException(@"C:\Example\marker") : null,
            Waits = how switch
            {
                "throws" => _ => throw new InvalidOperationException(@"C:\Example\marker"),
                "throws later" => async _ => { await Task.Yield(); throw new InvalidOperationException(@"C:\Example\marker"); },
                "answers nothing" => _ => Task.FromResult<Answer<ClosingWait>>(null!),
                "can't tell" => _ => Task.FromResult(Answer.CantTell<ClosingWait>("an example marker")),
                "an empty reason" => _ => Because(""),
                "a reason nobody knows" => _ => Because("marker"),
                "a reason of another program" => _ => Because("vpilotCantTell"),
                _ => null,
            },
        };
        // The log says that it may close: only the plugin's fault keeps it. Long after, and off by then, it still does.
        var (view, asked, everything) = await Close(plugin, after: 30);
        Assert.Equal(CantTell, view);
        Assert.DoesNotContain(ProgramId.Pegasus, asked);
        Assert.DoesNotContain("marker", everything);
    }

    [Fact]
    public async Task A_plugin_that_never_answers_holds_one_look_for_a_moment_and_nothing_else()
    {
        var never = new TaskCompletionSource<Answer<ClosingWait>>();
        var began = Stopwatch.GetTimestamp();
        var plugin = new FaultyPegasus { Waits = _ => never.Task };
        var (view, asked, _) = await Close(plugin);
        Assert.Equal((CantTell, false), (view, asked.Contains(ProgramId.Pegasus)));
        // Waiting a second at each of the 30 looks would take 30 s. An answer that comes too late closes nothing.
        Assert.True(Stopwatch.GetElapsedTime(began) < TimeSpan.FromSeconds(25));
        Assert.Single(plugin.Proven);
        never.SetResult(Answer.Of(new ClosingWait(null)));
    }

    [Fact]
    public async Task Without_a_fault_it_closes_when_the_log_lets_it()
    {
        var (view, asked, _) = await Close(new FaultyPegasus());
        Assert.Equal(("", true), (view, asked.Contains(ProgramId.Pegasus)));
    }

    /// <summary>Risk 1, X13: names, numbers and a path in the lines, and a reader that fails with the path in its words.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nothing_of_the_log_or_its_folder_reaches_the_page_or_wayPoint_s_log(bool held)
    {
        using var folder = new TempFolder();
        var logs = Directory.CreateDirectory(Path.Combine(folder.Path, "MarkerUser")).FullName;
        var day = Path.Combine(logs, "pegasus20260110.log");
        File.WriteAllText(day, $"{Started} for MarkerPilot #8200417 in C:\\{"Users"}\\MarkerUser\\AppData\r\nMarkerLast\r\n");
        ConcurrentQueue<string> said = [];
        var files = new DailyLogFiles("pegasus", "Pegasus", () => logs, said.Enqueue);
        using var holds = held ? new FileStream(day, FileMode.Open, FileAccess.Read, FileShare.None) : null;
        var (view, asked, everything) = await Close(new FaultyPegasus(), files);
        Assert.Equal(held ? CantTell : "pegasus:waiting:notReported", view);
        Assert.DoesNotContain(ProgramId.Pegasus, asked);
        Assert.Equal(held ? ["The Pegasus log was not read: IOException"] : [], said);
        everything += string.Join('\n', said) + new LogLines(true, ["MarkerLine"]) + await PegasusOn.Guards(files).Single().AskAsync((p, ct) => p.WaitAsync(true, ct), default);
        Assert.DoesNotContain("Marker", everything);
        Assert.DoesNotContain("8200417", everything);
    }

    [Theory]
    [InlineData("Sending PIREP", "reportUnproven")]
    [InlineData("a comment that says Sending PIREP", "reportUnproven")]
    [InlineData("Sending PIRE", "pegasusCantTell")]
    [InlineData("sending pirep", "pegasusCantTell")]
    [InlineData("PIREP sent", "pegasusCantTell")]
    [InlineData("Flight Phase: Completed", "pegasusCantTell")]
    public void A_line_made_to_look_like_a_sent_report_never_lets_it_close(string line, string because)
    {
        var log = new FixedLog(line);
        Assert.Equal(because, PegasusOn.Wait(log)?.Because);
        // And no proof helps where the log does not say that a report was sent.
        Assert.Equal(because == "reportUnproven" ? null : because, PegasusOn.Wait(log, proven: true)!.Because);
        Assert.Equal("notReported", PegasusOn.Wait(new FixedLog(line, Started), proven: true)!.Because);
    }

    /// <param name="lines">The oldest first.</param>
    private sealed class FixedLog(params string[] lines) : IProgramLog
    {
        public LogLines Since(string watch) => LogLines.Nothing;
        public bool? Back(Func<string, bool> found, CancellationToken ct = default) => lines.Reverse().Any(found);
    }

    /// <summary>Its program is known by its plugin alone, so without the plugin it is never asked to close.</summary>
    [Fact]
    public void Without_the_plugin_or_with_its_manifest_refused_there_is_no_Pegasus_to_close()
    {
        var others = WayPoint.Plugins.BuiltIn.All.Where(make => make() is not PegasusPlugin).ToList();
        var refused = new TestPlugin(new PegasusPlugin().Manifest with { Capabilities = [Capability.InstallRead, Capability.FilesRead] });
        foreach (var registry in new[] { Registries.Start(others, _ => { }), Registries.Start([.. others, () => refused], _ => { }) })
        {
            Assert.DoesNotContain(ProgramId.Pegasus, registry.Programs.Closable);
            Assert.False(registry.Programs.Has(ProgramId.Pegasus));
            Assert.Contains(ProgramId.VPilot, registry.Programs.Closable);
        }
    }

    /// <summary>
    /// The core's proof stands behind a sent report. It counts for nothing while lines wait that the plugin did not
    /// understand, and when it goes while the plugin is asked.
    /// </summary>
    /// <param name="off">The plugin throws until its tracker is off, instead of answering that it can't tell.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_proof_that_may_be_out_of_date_closes_nothing(bool off)
    {
        var plugin = new FaultyPegasus();
        var log = new SaidReport { Verdict = PegasusVerdict.SendUnproven };
        var builtIn = Registries.Start([.. WayPoint.Plugins.BuiltIn.All.Where(make => make() is not PegasusPlugin), () => plugin], _ => { },
            PluginPc.Invented("none", _ => null, logs: _ => log).For, new() { SimLoop = TimeSpan.FromSeconds(30) });
        var tools = new Tooling { Guards = builtIn.Filling<IClosingGuard>() };
        await using var run = await HandledRun.Start(closing: tools.Parts, plugins: builtIn);
        await run.Host.Setup("closing", new { on = true });
        await run.Fly(() => run.Pressed.Count == 2);
        await run.Run(15);
        Assert.True(await run.Host.Command((s, _) => s.TrackerReportProven));

        // Another line came, and nobody can say what it means.
        plugin.Hears = () => Fault(off ? "throws" : "can't tell");
        run.Log.Adds = "a line";
        for (var i = 0; i < 3; i++) await run.Host.PollLocal();
        await ClosingHostTests.Gone(run.Host, tools);
        await ClosingHostTests.Countdown(run.Host, tools);
        Assert.True(await run.Host.Command((s, _) => s.TrackerReportProven));
        Assert.All(plugin.Proven, Assert.False);
        Assert.NotEmpty(plugin.Proven);
        Assert.DoesNotContain(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);

        // It is not said that the report is unproven: nobody can tell.
        async Task<string?> Why() => (await run.Host.State()).GetProperty("closing").GetProperty("tools").EnumerateArray()
            .Single(t => t.GetProperty("id").GetString() == ProgramId.Pegasus).GetProperty("why").GetString();
        Assert.Equal("pegasusCantTell", await Why());
        if (off)
        {
            // For good, whatever it would answer now.
            plugin.Hears = null;
            await run.Host.PollLocal();
            await ClosingHostTests.Countdown(run.Host, tools, 12);
            Assert.Equal("pegasusCantTell", await Why());
            Assert.DoesNotContain(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);
            return;
        }

        // Understood again, but the proof goes in the middle of the question.
        plugin.Hears = null;
        await run.Host.PollLocal();
        plugin.Waits = async proven =>
        {
            Assert.True(proven);
            await run.Host.Setup("pegasus", new { on = false });
            return Answer.Of(new ClosingWait(null));
        };
        await ClosingHostTests.Countdown(run.Host, tools, 5);
        Assert.Contains(true, plugin.Proven);
        Assert.DoesNotContain(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);

        plugin.Waits = null;
        await run.Host.Setup("pegasus", new { on = true });
        await ClosingHostTests.Countdown(run.Host, tools, 5);
        Assert.Contains(tools.Closer.Asked, a => a.Tool == ProgramId.Pegasus);
    }

    // K16.3: its part of the page.

    [Fact]
    public void Its_line_stands_on_the_page_under_a_key_of_its_own_and_is_left_out_when_there_is_none()
    {
        FlightView view = new("id", FlightStatus.Open, Support.At(0), null, [], null, null!, null!, false, null, false);
        Assert.DoesNotContain("otStarted", JsonSerializer.Serialize(view, Snapshot.Json));
        var shown = JsonSerializer.SerializeToElement(view with { OfPlugins = new() { ["pegasusNotStarted"] = "a line" } }, Snapshot.Json);
        Assert.Equal("a line", shown.GetProperty("pegasusNotStarted").GetString());
        Assert.False(shown.TryGetProperty("ofPlugins", out _));
    }
}
