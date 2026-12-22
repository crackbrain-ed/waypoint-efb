using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// Pegasus's window without a window: a press is made by the rules of the real service (the core's press under way, its number
/// and plugin, the core's last word), and then counted, or handed to the script.
/// </summary>
internal sealed class CountedWindow : IOwnWindowReader, IOwnWindowPresser
{
    public WindowPresses Presses { get; } = new();
    public ConcurrentQueue<TrackerStep> Made { get; } = [];
    /// <summary>Holds the button's own action after the core gave its word.</summary>
    public Action Invoking { get; set; } = () => { };

    public Func<PluginManifest, Type, IHostService?> For(IProgramLog log) => (plugin, type) =>
        type == typeof(IOwnWindowReader) || type == typeof(IOwnWindowPresser) ? this : PluginPc.Invented("none", _ => null, logs: _ => log).For(plugin, type);

    public Task<Answer<WindowSeen>> ReadAsync(CancellationToken ct) => Task.FromResult(Answer.Of(new WindowSeen(WindowReach.CantRead)));

    public async Task<Answer<bool>> PressAsync(int press, Func<WindowSeen, string?> choose, CancellationToken ct)
    {
        if (Presses.UnderWay is not { } way || way.Number != press || way.Plugin != "pegasus" || !way.GoesOut()) return Answer.CantTell<bool>("not pressed");
        await Task.Run(() =>
        {
            Made.Enqueue(way.Step);
            Invoking();
            way.Made();
        }, CancellationToken.None).WaitAsync(ct);
        return Answer.Of(true);
    }
}

/// <summary>Pegasus's plugin, looking at the script's window, with a fault in how it looks or presses.</summary>
internal sealed class PressingPegasus : IPlugin, IFlightTracker, IStartsFlights, ICompletesFlights, ISubmitsReports, IClosingGuard
{
    private readonly PegasusPlugin _inner = new();
    public IOwnWindowPresser Presser { get; private set; } = null!;
    public PluginManifest Manifest => _inner.Manifest;
    public Func<TrackedFlight?, CancellationToken, Task<Answer<TrackerLook>>> Looks { get; set; } = (_, _) => Task.FromResult(Answer.Of(new TrackerLook(WindowReach.CantRead)));
    /// <summary>What it does in place of pressing once.</summary>
    public Func<TrackerPress, CancellationToken, Task<Answer<ActState>>>? Acts { get; set; }
    public ConcurrentQueue<(string Action, TrackerPress Press)> Asked { get; } = [];

    public void Start(IPluginHost host)
    {
        _inner.Start(host);
        Presser = host.Get<IOwnWindowPresser>();
    }

    public Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines) => _inner.Hear(lines);
    public Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct) => _inner.WaitAsync(reportProven, ct);
    public Task<Answer<TrackerLook>> LookAsync(TrackedFlight? flight, CancellationToken ct) => Looks(flight, ct);
    public Task<Answer<ActState>> StartAsync(TrackerPress press, CancellationToken ct) => Act(Capability.TrackerStart, press, ct);
    public Task<Answer<ActState>> CompleteAsync(TrackerPress press, CancellationToken ct) => Act(Capability.TrackerComplete, press, ct);
    public Task<Answer<ActState>> SubmitAsync(TrackerPress press, CancellationToken ct) => Act(Capability.TrackerSubmit, press, ct);

    private async Task<Answer<ActState>> Act(string action, TrackerPress press, CancellationToken ct)
    {
        Asked.Enqueue((action, press));
        if (Acts is { } acts) return await acts(press, ct);
        await Once(press, ct);
        return Answer.Of(ActState.Done);
    }

    public Task<Answer<bool>> Once(TrackerPress press, CancellationToken ct = default) => Presser.PressAsync(press.Number, _ => "submit", ct);
}

/// <summary>K17: a press in the tracker's window goes through its plugin, and the core alone says whether and that it was made.</summary>
public sealed class TrackerPressTests
{
    private static readonly TrackedFlight Flight = new("EXA001", "XEXA", "XEXB");

    private sealed class Rig
    {
        public PressingPegasus Plugin { get; } = new();
        public CountedWindow Window { get; } = new();
        public ConcurrentQueue<string> Said { get; } = [];
        public FlightRoles Roles { get; }
        public PluginRegistry Registry { get; }
        public PluginTrackerWindow Core { get; }

        public Rig(TimeSpan? limit = null, PluginLimits? limits = null)
        {
            Registry = PluginRegistry.Start([() => Plugin], Said.Enqueue, Window.For(new SaidReport()), limits);
            Roles = new(Registry);
            Assert.Equal(RoleChoice.Chosen, Roles.Choose<IFlightTracker>("pegasus"));
            Core = new(Window.Presses, limit) { Allowed = _ => true };
        }

        public Task<PressAnswer> Press(TrackerStep step = TrackerStep.Submit, Func<bool>? goesOut = null, CancellationToken ct = default, FlightRoles? roles = null) =>
            Core.PressAsync(step, new(WindowReach.Open) { Window = "w", Shape = "s" }, roles ?? Roles, Flight, goesOut ?? (() => true), ct);
    }

    // Risk 3: the names.

    /// <summary>A copy by hand of what 1.0.12 shipped: a button more, or a name changed, must be put here too.</summary>
    [Fact]
    public void The_plugin_declares_the_buttons_shipped_before_and_no_other()
    {
        var window = new PegasusPlugin().Manifest.Window!;
        Assert.Equal(
        [
            "refresh = only button in BookingSelectView: Refresh", "start = Start Flight: Start", "completeFlight = Complete Flight: Complete",
            "submit = Submit: Submit, field empty", "continue = Continue: Continue Forward", "next = Next: Next Forward", "ok = OK: Forward",
        ], window.Controls.Select(c => $"{c.Key} = {c.Name ?? $"only button in {c.OnlyIn}"}: {string.Join(' ', c.For)}{(c.FieldEmpty ? ", field empty" : "")}"));
        Assert.Equal("HeaderControl", window.Header);
        // What the core takes from it: every step can be pressed.
        Assert.Equal(Enum.GetValues<TrackerStep>(), TrackerSteps.Of(new PegasusPlugin().Manifest).Order());
        Assert.Empty(TrackerSteps.Of(null));
    }

    public static TheoryData<string> WrongWindows =>
        ["no button", "no way to find it", "two ways", "the same name", "the same key", "the header", "an action it does not have", "two actions", "a step there is not", "no read", "no press", "no program", "twenty-one"];

    [Theory]
    [MemberData(nameof(WrongWindows))]
    public void A_window_that_is_not_declared_well_leaves_the_plugin_out(string what)
    {
        var good = new PegasusPlugin().Manifest;
        Assert.Null(ManifestCheck.Refuse(good));
        OwnControl submit = new("submit", [TrackerStep.Submit]) { Name = "Submit" }, next = new("next", [TrackerStep.Next]) { Name = "Next" };
        PluginManifest With(params OwnControl[] controls) => good with { Window = new([.. controls]) { Header = "HeaderControl" } };
        PluginManifest Without(string capability) => With(submit) with { Capabilities = good.Capabilities.Remove(capability) };
        var wrong = what switch
        {
            "no button" => With(), "no way to find it" => With(submit with { Name = null }), "two ways" => With(submit with { OnlyIn = "ExampleView" }),
            "the same name" => With(submit, next with { Name = "Submit" }), "the same key" => With(submit, next with { Key = "submit" }),
            "the header" => With(new OwnControl("refresh", [TrackerStep.Refresh]) { OnlyIn = "HeaderControl" }),
            "an action it does not have" => Without(Capability.TrackerSubmit),
            "two actions" => With(submit with { For = [TrackerStep.Next, TrackerStep.Submit] }), "a step there is not" => With(submit with { For = [(TrackerStep)77] }),
            "no read" => Without(Capability.WindowRead), "no press" => Without(Capability.WindowPress), "no program" => With(submit) with { Program = null, ReportFile = null },
            _ => With([.. Enumerable.Range(0, 21).Select(i => new OwnControl($"b{i}", []) { Name = $"B{i}" })]),
        };
        Assert.NotNull(ManifestCheck.Refuse(wrong));
    }

    // Risk 2, X21: each action by itself.

    public static TheoryData<TrackerStep, string> Steps => new()
    {
        { TrackerStep.Refresh, Capability.TrackerStart }, { TrackerStep.Continue, Capability.TrackerStart }, { TrackerStep.Next, Capability.TrackerStart },
        { TrackerStep.Forward, Capability.TrackerStart }, { TrackerStep.Start, Capability.TrackerStart },
        { TrackerStep.Complete, Capability.TrackerComplete }, { TrackerStep.Submit, Capability.TrackerSubmit },
    };

    [Theory]
    [MemberData(nameof(Steps))]
    public async Task With_its_switch_off_the_plugin_is_not_called_and_with_it_on_the_step_is_its_own_action(TrackerStep step, string action)
    {
        var rig = new Rig();
        rig.Core.Allowed = a => a != action;
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "may"), await rig.Press(step));
        Assert.Empty(rig.Plugin.Asked);
        rig.Core.Allowed = a => a == action;
        Assert.Equal(new PressAnswer(PressResult.Pressed), await rig.Press(step));
        var (called, press) = Assert.Single(rig.Plugin.Asked);
        Assert.Equal((action, step, "w", "s", Flight), (called, press.Step, press.Window, press.Shape, press.Flight));
        Assert.Equal([step], rig.Window.Made);
        // Nobody said yet how the switches stand.
        Assert.Equal(PressResult.NotPressed, (await new PluginTrackerWindow(rig.Window.Presses).PressAsync(step, new(WindowReach.Open), rig.Roles, null, () => true, default)).Result);
        Assert.Single(rig.Window.Made);
    }

    [Fact]
    public async Task A_plugin_that_presses_twice_or_again_later_presses_once()
    {
        var rig = new Rig();
        rig.Plugin.Acts = async (press, _) =>
        {
            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => rig.Plugin.Once(press)));
            return Answer.Of(ActState.Done);
        };
        Assert.Equal(PressResult.Pressed, (await rig.Press()).Result);
        Assert.Single(rig.Window.Made);
        var (_, old) = Assert.Single(rig.Plugin.Asked);
        await rig.Plugin.Once(old);
        // Also while the next one is under way: the number is that of an action that is over.
        rig.Plugin.Acts = async (_, _) =>
        {
            await rig.Plugin.Once(old);
            return Answer.Of(ActState.Done);
        };
        Assert.Equal(PressResult.NotPressed, (await rig.Press()).Result);
        Assert.Single(rig.Window.Made);
    }

    // What the plugin says of the press counts for nothing.

    [Theory]
    [InlineData("done without a press", PressResult.NotPressed)]
    [InlineData("throws before", PressResult.NotPressed)]
    [InlineData("nothing", PressResult.NotPressed)]
    [InlineData("throws after", PressResult.Pressed)]
    [InlineData("can't tell after", PressResult.Pressed)]
    [InlineData("needs the pilot after", PressResult.Pressed)]
    public async Task Whether_it_was_pressed_the_core_knows_by_itself(string how, PressResult expected)
    {
        var rig = new Rig();
        rig.Plugin.Acts = async (press, ct) =>
        {
            if (how.EndsWith("after", StringComparison.Ordinal)) await rig.Plugin.Once(press, ct);
            return how switch
            {
                "nothing" => null!, "can't tell after" => Answer.CantTell<ActState>("ExampleMarker"), "needs the pilot after" => Answer.Of(ActState.NeedsPilot),
                "done without a press" => Answer.Of(ActState.Done), _ => throw new InvalidOperationException("ExampleMarker"),
            };
        };
        var answer = await rig.Press();
        Assert.Equal(expected, answer.Result);
        Assert.Equal(expected == PressResult.Pressed ? 1 : 0, rig.Window.Made.Count);
        // Nothing of its words goes on: not to the page, whose words are chosen by this answer, and not to the log.
        Assert.DoesNotContain("ExampleMarker", string.Join('\n', [answer.Why ?? "", .. rig.Said]));
    }

    [Fact]
    public async Task A_button_that_was_pressed_and_never_came_back_is_can_t_tell_and_not_not_sent()
    {
        using var hold = new ManualResetEventSlim();
        var rig = new Rig(TimeSpan.FromMilliseconds(200));
        rig.Window.Invoking = () => hold.Wait(TimeSpan.FromSeconds(20));
        Assert.Equal(new PressAnswer(PressResult.CantTell, "time"), await rig.Press());
        hold.Set();
        // The same when the pilot takes it back in that moment: it may have been made.
        using var again = new ManualResetEventSlim();
        using var back = new CancellationTokenSource();
        rig.Window.Invoking = () => { back.Cancel(); again.Wait(TimeSpan.FromSeconds(20)); };
        Assert.Equal(new PressAnswer(PressResult.CantTell, "given up"), await rig.Press(ct: back.Token));
        again.Set();
    }

    /// <summary>Slow, and deaf to its token: given up for its time, or as the pilot took the press back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_press_that_was_given_up_is_never_made_later(bool takenBack)
    {
        var rig = new Rig(takenBack ? null : TimeSpan.FromMilliseconds(200));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Plugin.Acts = async (press, _) =>
        {
            await gate.Task;
            late.SetResult((await rig.Plugin.Once(press, CancellationToken.None)).Known);
            return Answer.Of(ActState.Done);
        };
        using var back = new CancellationTokenSource();
        var pressing = rig.Press(ct: back.Token);
        while (rig.Plugin.Asked.IsEmpty) await Task.Delay(10);
        if (takenBack)
        {
            var began = Stopwatch.GetTimestamp();
            await back.CancelAsync();
            Assert.Equal(new PressAnswer(PressResult.NotPressed, "given up"), await pressing);
            Assert.True(Stopwatch.GetElapsedTime(began) < TimeSpan.FromSeconds(5));
        }
        else Assert.Equal(new PressAnswer(PressResult.NotPressed, "time"), await pressing);
        gate.SetResult();
        Assert.False(await late.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Empty(rig.Window.Made);
    }

    /// <summary>
    /// The one who said "not made" and the one who presses can't both be right: ending the press and its going out exclude each
    /// other, whatever the moment.
    /// </summary>
    [Fact]
    public async Task Ending_a_press_and_its_going_out_exclude_each_other()
    {
        for (var i = 0; i < 2000; i++)
        {
            var way = new WindowPress("pegasus", i, TrackerStep.Submit, () => true);
            using var both = new Barrier(2);
            var goes = Task.Run(() => { both.SignalAndWait(); return way.GoesOut(); });
            both.SignalAndWait();
            var end = way.End("time");
            Assert.Equal(await goes ? PressResult.CantTell : PressResult.NotPressed, end.Result);
            Assert.False(way.GoesOut());
        }
    }

    [Fact]
    public async Task The_core_is_asked_last_and_its_no_presses_nothing()
    {
        var rig = new Rig();
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "may"), await rig.Press(goesOut: () => false));
        Assert.Empty(rig.Window.Made);
        Assert.Single(rig.Plugin.Asked);
    }

    [Fact]
    public async Task A_plugin_that_is_off_presses_nothing_and_that_is_said_as_not_pressed()
    {
        var rig = new Rig(limits: new() { FailuresInARow = 1 });
        rig.Plugin.Acts = (_, _) => throw new InvalidOperationException();
        Assert.Equal(PressResult.NotPressed, (await rig.Press()).Result);
        rig.Plugin.Acts = null;
        Assert.Equal(PressResult.NotPressed, (await rig.Press()).Result);
        Assert.Single(rig.Plugin.Asked);
        Assert.Empty(rig.Window.Made);
    }

    // The look.

    [Theory]
    [InlineData("throws")]
    [InlineData("nothing")]
    [InlineData("can't tell")]
    [InlineData("a page there is not")]
    [InlineData("a step there is not")]
    [InlineData("submit as a page to prepare")]
    [InlineData("no buttons")]
    [InlineData("a button there is not")]
    [InlineData("a long mark")]
    public async Task A_look_without_a_proper_answer_is_a_window_that_can_t_be_read(string how)
    {
        var rig = new Rig();
        var good = new TrackerLook(WindowReach.Open) { Window = "w", Shape = "s" };
        rig.Plugin.Looks = (_, _) => how switch
        {
            "throws" => throw new InvalidOperationException("ExampleMarker"), "nothing" => Task.FromResult<Answer<TrackerLook>>(null!),
            "can't tell" => Task.FromResult(Answer.CantTell<TrackerLook>("ExampleMarker")),
            _ => Task.FromResult(Answer.Of(how switch
            {
                "a page there is not" => good with { Page = (TrackerPage)77 }, "a step there is not" => good with { Step = (TrackerStep)77 },
                "submit as a page to prepare" => good with { Step = TrackerStep.Submit }, "no buttons" => good with { Buttons = null! },
                "a button there is not" => good with { Buttons = good.Buttons.Add((TrackerStep)77, ControlState.Enabled) },
                _ => good with { Shape = new('x', 3000) },
            })),
        };
        Assert.Equal(new TrackerLook(WindowReach.CantRead), await rig.Core.LookAsync(rig.Roles, Flight, default));
        Assert.DoesNotContain("ExampleMarker", string.Join('\n', rig.Said));
        rig.Plugin.Looks = (_, _) => Task.FromResult(Answer.Of(good));
        Assert.Equal(good, await rig.Core.LookAsync(rig.Roles, Flight, default));
    }

    // Risk 6, X33: another tracker.

    [Fact]
    public async Task Only_the_tracker_of_the_flight_is_looked_at_and_pressed_in()
    {
        var rig = new Rig();
        Assert.Equal(new TrackerLook(WindowReach.CantRead), await rig.Core.LookAsync(null, Flight, default));
        Assert.Equal(new TrackerLook(WindowReach.CantRead), await rig.Core.LookAsync(new(rig.Registry), Flight, default));
        Assert.Equal(PressResult.NotPressed, (await rig.Press(roles: new(rig.Registry))).Result);

        var done = new List<string>();
        var other = Whatever.Make(Manifested("other", PluginKind.App, [Capability.TrackerSubmit]), m => { lock (done) done.Add(m.Name); return Task.FromResult(Answer.Of(ActState.Done)); });
        var both = PluginRegistry.Start([() => other, () => rig.Plugin], _ => { }, rig.Window.For(new SaidReport()));
        var flight = new FlightRoles(both);
        flight.Choose<IFlightTracker>("pegasus");
        Assert.Equal(PressResult.Pressed, (await rig.Press(roles: flight)).Result);
        Assert.Empty(done);
        // And what the other one does can't be a press of this one's: the press under way is the first one's.
        var its = new FlightRoles(both);
        its.Choose<IFlightTracker>("other");
        Assert.Equal(PressResult.NotPressed, (await rig.Press(roles: its)).Result);
        Assert.Equal(["SubmitAsync"], done);
    }

    // The whole program: the worker, the real path to the plugin, and the script behind the window.

    /// <summary>The script's window behind the plugin, as the worker has it in a real run.</summary>
    private sealed class Through
    {
        public PressingPegasus Plugin { get; } = new();
        public CountedWindow Window { get; } = new();
        public ScriptedTracker? Script { get; private set; }
        public PluginRegistry Registry { get; }
        private TrackerLook _seen = new(WindowReach.CantRead);
        private TrackedFlight? _flight;

        public Through() => Registry = PluginRegistry.Start([.. WayPoint.Plugins.BuiltIn.All.Where(make => make() is not PegasusPlugin), () => Plugin], _ => { }, Window.For(new SaidReport()),
            new() { SimLoop = TimeSpan.FromSeconds(30) });

        public ITrackerWindow Over(ScriptedTracker script)
        {
            Script = script;
            Plugin.Looks = async (flight, ct) =>
            {
                _flight = flight;
                return Answer.Of(_seen = await script.LookAsync(null, flight, ct));
            };
            // The core gave its word already: the script only shows what the press leads to.
            Window.Invoking = () => script.PressAsync(Window.Made.Last(), _seen, null, _flight, () => true, default).Wait();
            return new PluginTrackerWindow(Window.Presses);
        }
    }

    [Fact]
    public async Task Through_the_plugin_the_flight_is_completed_and_sent_once_each_after_both_countdowns()
    {
        var through = new Through();
        await using var run = await HandledRun.Start(plugins: through.Registry, window: through.Over);
        await run.Fly(() => run.Pressed.Count == 2);
        await run.Run(30);
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start, TrackerStep.Complete, TrackerStep.Submit], run.Script.Presses);
        Assert.Equal(run.Script.Presses, through.Window.Made);
        Assert.Equal("seen", (await run.Ask("completePegasus")).GetProperty("kind").GetString());
    }

    /// <summary>Risk 2: the switch goes off while a slow plugin has the press. The answer comes at once, and nothing is pressed after it.</summary>
    [Theory]
    [InlineData("pegasus/submit")]
    [InlineData("pegasus")]
    public async Task A_slow_plugin_neither_holds_the_switch_nor_presses_after_it(string route)
    {
        var through = new Through();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        through.Plugin.Acts = async (press, _) =>
        {
            if (press.Step == TrackerStep.Submit) { held.SetResult(); await gate.Task; }
            await through.Plugin.Once(press);
            return Answer.Of(ActState.Done);
        };
        await using var run = await HandledRun.Start(plugins: through.Registry, window: through.Over);
        run.HeldBy = held.Task;
        await run.Fly(() => held.Task.IsCompleted);
        Assert.Equal([TrackerStep.Complete], run.Pressed);
        var began = Stopwatch.GetTimestamp();
        Assert.True(await run.Host.Command((_, _) => true));
        await run.Host.Setup(route, new { on = false });
        Assert.True(Stopwatch.GetElapsedTime(began) < TimeSpan.FromSeconds(5));
        gate.SetResult();
        await run.Finish();
        run.HeldBy = null;
        await run.Run(15);
        Assert.Equal([TrackerStep.Complete], run.Pressed);
        Assert.Equal("open", await run.Host.Command((s, _) => s.Snapshot(run.Source.Hand.GetUtcNow()).Flight!.Report is null ? "gone" : "open"));
    }

    /// <summary>The plugin's words for the log are not the core's: the line is left out, and the flight goes on.</summary>
    [Fact]
    public async Task Words_of_a_look_that_are_not_the_core_s_are_not_written()
    {
        var through = new Through();
        await using var run = await HandledRun.Start("question", plugins: through.Registry, window: through.Over);
        var looks = through.Plugin.Looks;
        through.Plugin.Looks = async (flight, ct) =>
        {
            var said = await looks(flight, ct);
            return said.Is(out var look) ? Answer.Of(look with { Words = "reach=open callsign=EXA001 <b>ExampleMarker</b>", Shape = "ExampleMarker" + look.Shape }) : said;
        };
        await run.Fly(() => false);
        Assert.DoesNotContain(run.Host.Log, l => l.Contains("ExampleMarker") || l.Contains(LookWords.Mark));
        Assert.Contains(run.Host.Log, l => l.StartsWith("Pegasus: ", StringComparison.Ordinal));
        Assert.DoesNotContain("ExampleMarker", (await run.Host.State()).GetRawText());
    }

    // Risk 5: the reminder's file is the plugin's declaration, and what it holds is not trusted.

    [Theory]
    [InlineData("""{"flightId":"example","callsign":"WPT101","left":true}""", "example", "WPT101")]
    [InlineData("""{"flightId":"example","callsign":"<b>WPT</b>","left":true}""", "example", "")]
    [InlineData("""{"flightId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","callsign":"WPT101","left":true}""", null, null)]
    public void The_reminder_of_the_version_before_is_read_from_the_file_the_plugin_declares(string text, string? flight, string? callsign)
    {
        using var folder = new TempFolder();
        File.WriteAllText(Path.Combine(folder.Path, "pegasus-report.json"), text);
        var keeper = ReportKeeperFile.For(Support.BuiltIns(), folder.Path, _ => { })!;
        Assert.Equal("pegasus", keeper.Tracker);
        var kept = keeper.Load();
        Assert.Equal((flight, callsign), (kept?.FlightId, kept?.Callsign));
        Assert.True(keeper.Save(new("example", "WPT101", false)));
        Assert.Equal(["pegasus-report.json"], Directory.GetFiles(folder.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("../pegasus-report.json")]
    [InlineData("pegasus-report.json.exe")]
    [InlineData("Pegasus-report.json")]
    [InlineData("pegasus-report.json\n")]
    [InlineData("")]
    public void No_other_file_can_be_declared_for_it(string name) =>
        Assert.Equal("it declares a file for its report that is not valid", ManifestCheck.Refuse(new PegasusPlugin().Manifest with { ReportFile = name }));

    [Fact]
    public void A_second_plugin_can_not_have_the_first_one_s_file_and_without_a_tracker_there_is_none()
    {
        var pegasus = new PegasusPlugin().Manifest;
        IReadOnlyList<string> InUse(string file)
        {
            var other = Whatever.Make(pegasus with { Id = "other", Name = "Other", Program = pegasus.Program! with { Process = "OtherExample", Called = "Other", Record = new(RecordBy.UserKey, "Other-Example") }, Routes = [], Settings = [], ReportFile = file }, _ => null);
            return PluginRegistry.Start([() => new PegasusPlugin(), () => other], _ => { }).All.Where(p => p.Failed is null).Select(p => p.Id).ToList();
        }
        Assert.Equal(["pegasus"], InUse("pegasus-report.json"));
        Assert.Equal(["pegasus", "other"], InUse("other-report.json"));
        using var folder = new TempFolder();
        Assert.Null(ReportKeeperFile.For(PluginRegistry.Start([], _ => { }), folder.Path, _ => { }));
    }
}
