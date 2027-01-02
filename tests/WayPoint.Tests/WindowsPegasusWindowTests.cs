using System.Diagnostics;
using WayPoint.App;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Plugins;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>
/// The real window class against a small program of our own, with invented names, and nothing else. It acts on every
/// process of that name and path: the name is this run's own, and it runs with the other window tests, one at a time.
/// </summary>
[Collection(WindowsProgramTests.Name)]
public sealed class WindowsPegasusWindowTests : IDisposable
{
    private static readonly string Name = OwnTestWindow.Name;
    private static readonly string Exe = OwnTestWindow.Exe;
    private static readonly PegasusNames Names = new(
        [
            new(PegasusControl.Refresh, "Reload Example", false), new(PegasusControl.Start, "Begin Example", true),
            new(PegasusControl.CompleteFlight, "Finish Example", true), new(PegasusControl.Submit, "Send Example", true),
        ],
        "Stop Example", "No Example", "No examples found");

    private static readonly string[] Page =
        ["button:", "button:", "button:Finish Example", "button:Stop Example", "text:Cruise", "--",
            "button:Send Example", "button:Stop Example", "field"];

    /// <summary>The names of the views mode, which stands in for Pegasus's own structure.</summary>
    private static readonly PegasusNames ViewNames = new(
        [
            new(PegasusControl.Refresh, null, true, PegasusFind.OnlyButtonIn, "ExampleSelectView"),
            new(PegasusControl.Start, "Begin Example", true), new(PegasusControl.Next, "Next Example", true),
            new(PegasusControl.Continue, "Continue Example", true),
            new(PegasusControl.CompleteFlight, "Finish Example", true), new(PegasusControl.Submit, "Send Example", true),
        ],
        "Stop Example", "No Example", "No examples found")
    {
        NotLoggedIn = "Not Logged Example", StepBar = ["Pilot Example", "Booking Example", "Flight Example", "Report Example"],
        Header = "ExampleHeader", UserInfo = "ExampleUserInfo", FlightView = "ExampleFlightView", PilotView = "ExamplePilotView",
        BookingView = "ExampleBookingView", SelectView = "ExampleSelectView", QuestionBox = "ExampleQuestion",
    };

    private static readonly TrackedFlight Flight = new("EXA001", "XEXA", "XEXB");
    private const string Line = "text:EXA001 — XEXA-XEXB";
    private static readonly string[] HeaderButtons = ["view:ExampleHeader", "button:~h1", "button:~h2", "button:~h3", "end"];
    private static readonly string[] SelectPage =
        [.. HeaderButtons, "view:ExampleSelectView", "button:~Refresh", "text:No Example", "text:No examples found", "end"];
    private static readonly string[] PilotPage =
    [
        .. HeaderButtons, "view:ExampleUserInfo", Line, "end", "view:ExampleFlightView", "view:ExamplePilotView", "button:Next Example", "end", "end",
        "button:Pilot Example", "button:Booking Example", "button:Flight Example", "button:Report Example", "button:Stop Example",
    ];
    private static readonly string[] BookingPage =
    [
        .. HeaderButtons, "view:ExampleUserInfo", Line, "end", "view:ExampleFlightView", "view:ExampleBookingView",
        "text:EXA001", "text:XEXA Example Airport", "text:XEXB Another Airport", "button:Begin Example", "end", "end",
        "button:Pilot Example", "button:Booking Example", "button:Flight Example", "button:Report Example", "button:Stop Example",
    ];

    private readonly List<Process> _started = [];

    public WindowsPegasusWindowTests() => OwnTestWindow.NoneOpen();

    public void Dispose()
    {
        foreach (var process in _started)
        {
            // Only what this test started.
            OwnTestWindow.End(process);
        }
    }

    private sealed class Window(Process process)
    {
        public async Task<string> Line() => (await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)))!;

        public async Task Order(string order)
        {
            process.StandardInput.WriteLine(order);
            Assert.Equal("ok", await Line());
        }

        /// <summary>Visible, position, the field's length and whether it was ever activated, as the window has them.</summary>
        public async Task<string> State()
        {
            process.StandardInput.WriteLine("state");
            return await Line();
        }
    }

    private Task<Window> Start(params string[] items) => StartIn("controls", items.Length == 0 ? Page : items);

    private async Task<Window> StartIn(string mode, string[] items)
    {
        var info = new ProcessStartInfo(Exe) { RedirectStandardOutput = true, RedirectStandardInput = true, UseShellExecute = false };
        foreach (var arg in (string[])[mode, .. items]) info.ArgumentList.Add(arg);
        var process = Process.Start(info)!;
        _started.Add(process);
        var window = new Window(process);
        Assert.Equal("ready", await window.Line());
        return window;
    }

    /// <summary>The test window stands off the screen, so what Windows says of that is stood in for.</summary>
    private static OwnWindowCalls Calls(string? offscreen = null, bool higher = false, Action? before = null,
        Func<Microsoft.Win32.SafeHandles.SafeProcessHandle, string?>? path = null, Action<string>? asks = null) =>
        OwnWindows.RealCalls with
        {
            Asks = asks ?? (_ => { }),
            Offscreen = (name, _) => name == offscreen, Higher = _ => higher, BeforePress = before ?? (() => { }),
            PathOf = path ?? OwnWindows.RealCalls.PathOf,
        };

    /// <summary>
    /// All that stands between the core and the window, for a plugin with this test's names and program: the core's press, its
    /// guard, Pegasus's reading, and the service that looks and presses.
    /// </summary>
    private sealed class RealWindow : IPlugin, IFlightTracker, IStartsFlights, ICompletesFlights, ISubmitsReports
    {
        private readonly WindowPresses _presses = new();
        private readonly PluginTrackerWindow _core;
        private readonly FlightRoles _roles;
        private readonly OwnWindows _windows;
        private PegasusWindow _window = null!;
        private string? _exe = Exe;

        public RealWindow(PegasusNames names, OwnWindowCalls calls)
        {
            var its = new PegasusPlugin().Manifest;
            Manifest = its with { Program = its.Program! with { Process = Name }, Window = names.Window };
            _windows = new OwnWindows(SimSourceKind.Real, _presses, _ => _exe, calls);
            var registry = Registries.Start([() => this], _ => { }, _windows.For);
            Assert.Null(registry.Find("pegasus")!.Failed);
            (_core, _roles) = (new(_presses) { Allowed = _ => true }, new(registry));
            Assert.Equal(RoleChoice.Chosen, _roles.Choose<IFlightTracker>("pegasus"));
            _names = names;
        }

        private readonly PegasusNames _names;
        public PluginManifest Manifest { get; }
        public void Start(IPluginHost host) => (_reader, _presser) = (host.Get<IOwnWindowReader>(), host.Get<IOwnWindowPresser>());
        private IOwnWindowReader _reader = null!;
        private IOwnWindowPresser _presser = null!;
        private PegasusWindow Window => _window ??= new(_names, _reader, _presser);

        public Answer<System.Collections.Immutable.ImmutableList<TrackerSign>> Hear(System.Collections.Immutable.ImmutableList<string> lines) => throw new NotSupportedException();
        public Task<Answer<TrackerLook>> LookAsync(TrackedFlight? flight, CancellationToken ct) => throw new NotSupportedException();
        public Task<Answer<ActState>> StartAsync(TrackerPress press, CancellationToken ct) => Press(press, ct);
        public Task<Answer<ActState>> CompleteAsync(TrackerPress press, CancellationToken ct) => Press(press, ct);
        public Task<Answer<ActState>> SubmitAsync(TrackerPress press, CancellationToken ct) => Press(press, ct);
        private async Task<Answer<ActState>> Press(TrackerPress press, CancellationToken ct)
        {
            await Window.PressAsync(press, ct);
            // What it says of the press counts for nothing.
            return Answer.Of(ActState.Done);
        }

        public Task<bool> ShowAsync(Func<bool>? may = null, string? executable = null, string plugin = "pegasus")
        {
            _exe = executable ?? Exe;
            return _windows.ShowAsync(plugin, may ?? (() => true), default);
        }

        public async Task<PegasusLook> LookAsync(string? executable, TrackedFlight? flight, CancellationToken ct)
        {
            _exe = executable;
            Assert.True((await Window.LookAsync(flight, ct)).Is(out var look));
            return look!;
        }

        public Task<PressAnswer> PressAsync(PegasusControl control, PegasusLook seen, string? executable, TrackedFlight? flight, Func<bool> may, CancellationToken ct)
        {
            _exe = executable;
            var step = Enum.GetValues<TrackerStep>().Single(s => s != TrackerStep.Forward && PegasusShapes.ControlOf(s, seen) == control);
            return _core.PressAsync(step, seen.Told(), _roles, flight, may, ct);
        }
    }

    private static RealWindow Real(OwnWindowCalls? calls = null) => new(Names, calls ?? Calls());

    private static Task<PegasusLook> Look(RealWindow real) => real.LookAsync(Exe, null, default);

    private static async Task<PressAnswer> Press(
        RealWindow real, PegasusControl control, PegasusLook? seen = null, Func<bool>? may = null) =>
        await real.PressAsync(control, seen ?? await Look(real), Exe, null, may ?? (() => true), default);

    private static RealWindow RealViews(OwnWindowCalls? calls = null) => new(ViewNames, calls ?? Calls());

    private static string[] Pages(string[] first, string[] second) => [.. first, "--", .. second];

    [Fact]
    public async Task Containers_are_found_by_their_class_name_and_the_four_pages_are_told_by_their_views()
    {
        string[] notice = [.. HeaderButtons, "text:Not Logged Example", "button:Continue Example"];
        var cases = new (string[] Page, PegasusView View, bool LoggedOut, int Steps, int Cancels, int Unnamed)[]
        {
            (notice, PegasusView.Notice, true, 0, 0, 3), (SelectPage, PegasusView.Select, false, 0, 0, 3),
            (PilotPage, PegasusView.Pilot, false, 4, 1, 3), (BookingPage, PegasusView.Booking, false, 4, 1, 3),
        };
        foreach (var c in cases)
        {
            await StartIn("views", c.Page);
            var look = await RealViews().LookAsync(Exe, Flight, default);
            Assert.Equal((WindowReach.Open, c.View, c.LoggedOut, c.Steps, c.Cancels, c.Unnamed, 0),
                (look.Reach, look.View, look.NotLoggedIn, look.StepButtons, look.Cancels, look.UnnamedButtons, look.OtherButtons));
            _started[^1].Kill();
            Assert.True(_started[^1].WaitForExit(90_000));
        }
    }

    [Fact]
    public async Task A_notice_with_links_more_buttons_and_warning_words_is_still_the_notice()
    {
        var window = await StartIn("views", [.. HeaderButtons, "text:Not Logged Example", "text:Known errors: a login is required",
            "link:Read more", "button:Support Example", "button:~Link", "button:Continue Example"]);
        var real = RealViews();
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((PegasusView.Notice, false, 1, true), (look.View, look.Question, look.OtherButtons, PegasusShapes.NoticePage(look)));
        Assert.Equal(new PressAnswer(PressResult.Pressed), await real.PressAsync(PegasusControl.Continue, look, Exe, Flight, () => true, default));
        Assert.Equal("pressed Continue Example", await window.Line());
    }

    /// <summary>The airline's news stands in a list of the pilot view; a warning of Pegasus's does not.</summary>
    [Theory]
    [InlineData("list:Inspection required|Today", false)]
    [InlineData("text:A setting is required", true)]
    public async Task A_warning_word_in_the_pilot_views_news_is_no_question(string item, bool question)
    {
        // The last "end"s close the flight view and the pilot view in it.
        var at = Array.IndexOf(PilotPage, "view:ExamplePilotView") + 1;
        await StartIn("views", [.. PilotPage[..at], item, .. PilotPage[at..]]);
        var look = await RealViews().LookAsync(Exe, Flight, default);
        Assert.Equal((PegasusView.Pilot, question, !question), (look.View, look.Question, PegasusShapes.PilotPage(look)));
    }

    [Theory]
    [InlineData("button:\uF2F1", "pressed ?")]
    [InlineData("button:~Refresh", "pressed Refresh")]
    public async Task Refresh_is_the_only_button_in_its_view_and_header_buttons_are_never_it(string button, string pressed)
    {
        var window = await StartIn("views", [.. SelectPage.Select(i => i == "button:~Refresh" ? button : i)]);
        var real = RealViews();
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((ControlState.Enabled, 3, true, true), (look.Control(PegasusControl.Refresh), look.UnnamedButtons, look.NoFlight, look.NoBookings));
        Assert.Equal(new PressAnswer(PressResult.Pressed),
            await real.PressAsync(PegasusControl.Refresh, look, Exe, Flight, () => true, default));
        // The view's own button, not one of the header's three. An icon comes through the pipe as "?".
        Assert.Equal(pressed, await window.Line());
        await window.Order("disable view:ExampleSelectView");
        Assert.Equal(ControlState.Disabled, (await real.LookAsync(Exe, Flight, default)).Control(PegasusControl.Refresh));
    }

    [Theory]
    [InlineData("two")]
    [InlineData("none")]
    [InlineData("header")]
    [InlineData("letters")]
    public async Task Two_buttons_in_the_view_or_no_view_is_not_refresh(string how)
    {
        string[] page = how switch
        {
            "two" => [.. HeaderButtons, "view:ExampleSelectView", "button:~A", "button:\uF2F1", "text:No Example", "text:No examples found", "end"],
            "none" => [.. HeaderButtons, "text:No Example", "text:No examples found", "button:~Refresh"],
            "letters" => [.. HeaderButtons, "view:ExampleSelectView", "button:\uF2F1\uF2F1", "text:No Example", "text:No examples found", "end"],
            // The view holds a header: its button is the header's, never Refresh.
            _ => ["view:ExampleSelectView", "view:ExampleHeader", "button:~H", "end", "text:No Example", "text:No examples found", "end"],
        };
        await StartIn("views", page);
        var real = RealViews();
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal(how == "two" ? ControlState.Several : ControlState.Missing, look.Control(PegasusControl.Refresh));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "control"),
            await real.PressAsync(PegasusControl.Refresh, look, Exe, Flight, () => true, default));
    }

    [Fact]
    public async Task A_user_line_for_another_flight_reads_differs_and_the_press_is_refused_when_it_changes()
    {
        var window = await StartIn("views", Pages(PilotPage, BookingPage));
        var real = RealViews();
        var other = new TrackedFlight("EXA002", "XEXA", "XEXB");
        Assert.Equal(FlightMatch.Differs, (await real.LookAsync(Exe, other, default)).UserLine);
        Assert.Equal(FlightMatch.Unknown, (await real.LookAsync(Exe, null, default)).UserLine);
        Assert.Equal(FlightMatch.Unknown, (await real.LookAsync(Exe, Flight with { To = null }, default)).UserLine);
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((FlightMatch.Same, ControlState.Enabled), (look.UserLine, look.Control(PegasusControl.Next)));
        // The page changes between the look and the press.
        await window.Order("next");
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"),
            await real.PressAsync(PegasusControl.Next, look, Exe, Flight, () => true, default));
        // The flight changes between them: the same page now reads differently.
        var booking = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((FlightMatch.Same, FlightMatch.Same), (booking.UserLine, booking.BookingFields));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"),
            await real.PressAsync(PegasusControl.Start, booking, Exe, other, () => true, default));
        Assert.Equal(PressResult.Pressed, (await real.PressAsync(PegasusControl.Start, booking, Exe, Flight, () => true, default)).Result);
        Assert.Equal("pressed Begin Example", await window.Line());
    }

    [Fact]
    public async Task Risk_6_a_question_that_opens_over_the_page_after_the_look_is_not_answered_and_nothing_behind_it_is_pressed()
    {
        var window = await StartIn("views", Pages(BookingPage, [.. BookingPage, "view:ExampleQuestion", "field", "button:Yes", "button:No", "end"]));
        var real = RealViews();
        var before = await real.LookAsync(Exe, Flight, default);
        await window.Order("next");
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"),
            await real.PressAsync(PegasusControl.Start, before, Exe, Flight, () => true, default));
        var asking = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((true, true, 0), (asking.Question, asking.Box, asking.OtherButtons));
    }

    [Fact]
    public async Task Start_flight_disabled_is_seen_disabled_and_not_pressed()
    {
        var window = await StartIn("views", BookingPage);
        var real = RealViews();
        await window.Order("disable Begin Example");
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal(ControlState.Disabled, look.Control(PegasusControl.Start));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "control"),
            await real.PressAsync(PegasusControl.Start, look, Exe, Flight, () => true, default));
        await window.Order("enable Begin Example");
        Assert.Equal(ControlState.Enabled, (await real.LookAsync(Exe, Flight, default)).Control(PegasusControl.Start));
    }

    [Theory]
    [InlineData("same", FlightMatch.Same)]
    [InlineData("callsign", FlightMatch.Differs)]
    [InlineData("from", FlightMatch.Differs)]
    [InlineData("to", FlightMatch.Differs)]
    [InlineData("hyphen", FlightMatch.Same)]
    [InlineData("none", FlightMatch.Unknown)]
    [InlineData("two", FlightMatch.Unknown)]
    [InlineData("noLine", FlightMatch.Unknown)]
    public void LineMatch_compares_the_user_line_with_the_flight(string what, FlightMatch expected)
    {
        string[] texts = what switch
        {
            "callsign" => ["EXA009 — XEXA-XEXB"], "from" => ["EXA001 — XEXC-XEXB"], "to" => ["EXA001 — XEXA-XEXC"],
            "hyphen" => [" exa001 - xexa-xexb "], "two" => ["EXA001 — XEXA-XEXB", "EXA001 — XEXA-XEXB"],
            "noLine" => ["No Flight"], _ => ["EXA001 — XEXA-XEXB"],
        };
        Assert.Equal(expected, PegasusWindow.LineMatch(texts, what == "none" ? new("EXA001", "XEXA", null) : Flight));
        if (what == "same") Assert.Equal(FlightMatch.Unknown, PegasusWindow.LineMatch(texts, null));
    }

    [Theory]
    [InlineData("EXA001 — XEXA-XEXB", FlightMatch.Same)]
    [InlineData("EXA009 — XEXA-XEXB", FlightMatch.Same)]
    [InlineData("EXA001 — XEXC-XEXB", FlightMatch.Differs)]
    [InlineData("EXA001 — XEXA-XEXC", FlightMatch.Differs)]
    [InlineData("EXA001 — XEXB-XEXA", FlightMatch.Differs)]
    [InlineData("No Flight", FlightMatch.Unknown)]
    [InlineData("EXA001", FlightMatch.Unknown)]
    public void Before_a_flight_the_two_airports_tell_what_is_tracked_and_an_unread_line_tells_nothing(string line, FlightMatch expected)
    {
        TrackedFlight route = new(null, "XEXA", "XEXB");
        Assert.Equal(expected, PegasusWindow.LineMatch([line], route));
        // What a press goes by is still told by all three alone.
        Assert.Equal(FlightMatch.Unknown, PegasusWindow.FieldsMatch(["EXA001", "XEXA", "XEXB"], route, FlightMatch.Same));
        Assert.Equal(FlightMatch.Unknown, PegasusWindow.CardMatch(["EXA001", "XEXA", "XEXB"], route));
    }

    [Theory]
    [InlineData("all", FlightMatch.Same, FlightMatch.Same)]
    [InlineData("noCallsign", FlightMatch.Same, FlightMatch.Unknown)]
    [InlineData("noArrival", FlightMatch.Same, FlightMatch.Unknown)]
    [InlineData("all", FlightMatch.Differs, FlightMatch.Differs)]
    [InlineData("all", FlightMatch.Unknown, FlightMatch.Same)]
    [InlineData("sameAirport", FlightMatch.Same, FlightMatch.Unknown)]
    public void FieldsMatch_looks_for_the_flights_values_and_only_the_line_says_differs(string what, FlightMatch line, FlightMatch expected)
    {
        string[] texts = what switch
        {
            "noCallsign" => ["XEXA Airport", "XEXB Airport"], "noArrival" => ["EXA001", "XEXA Airport"],
            "sameAirport" => ["EXA001", "XEXA Airport"], _ => ["EXA001", "XEXA - Airport", "XEXB"],
        };
        var flight = what == "sameAirport" ? new TrackedFlight("EXA001", "XEXA", "XEXA") : Flight;
        Assert.Equal(expected, PegasusWindow.FieldsMatch(texts, flight, line));
    }

    [Theory]
    [InlineData("card", FlightMatch.Same)]
    [InlineData("other", FlightMatch.Differs)]
    [InlineData("two", FlightMatch.Unknown)]
    [InlineData("route", FlightMatch.Unknown)]
    [InlineData("nothing", FlightMatch.Unknown)]
    public void CardMatch_knows_only_a_single_card_with_each_value_once(string what, FlightMatch expected)
    {
        string[] card = ["XEXA", "Example Airport", "EXA001", "XA1", "", "XEXB", "Another Airport"];
        string[] texts = what switch
        {
            "other" => [.. card.Select(t => t == "EXA001" ? "EXA002" : t)], "two" => [.. card, .. card.Select(t => t == "EXA001" ? "EXA002" : t)],
            "route" => [.. card.Select(t => t == "XEXB" ? "XEXC" : t)], "nothing" => [], _ => card,
        };
        Assert.Equal(expected, PegasusWindow.CardMatch(texts, Flight));
        Assert.Equal(FlightMatch.Unknown, PegasusWindow.CardMatch(texts, Flight with { To = null }));
        // There and back to one airport: its code stands twice.
        Assert.NotEqual(FlightMatch.Same, PegasusWindow.CardMatch([.. texts.Select(t => t == "XEXB" ? "XEXA" : t)], Flight with { To = "XEXA" }));
    }

    [Fact]
    public async Task A_listed_booking_is_compared_and_the_refresh_beside_it_still_found()
    {
        string[] page = [.. HeaderButtons, "view:ExampleSelectView", "button:~Refresh", "text:No Example",
            "list:XEXA|Example Airport|EXA001|XA1|XEXB|Another Airport", "end"];
        await StartIn("views", page);
        var look = await RealViews().LookAsync(Exe, Flight, default);
        Assert.Equal((FlightMatch.Same, ControlState.Enabled, PegasusView.Select, false), (look.Listed, look.Control(PegasusControl.Refresh), look.View, look.NoBookings));
        Assert.Equal(FlightMatch.Differs, (await RealViews().LookAsync(Exe, Flight with { Callsign = "EXA002" }, default)).Listed);
    }

    [Fact]
    public async Task It_reads_the_states_and_presses_exactly_the_one_asked_for()
    {
        var window = await Start();
        var real = Real();
        var look = await Look(real);
        // The look took no focus.
        Assert.EndsWith(" False", await window.State());
        Assert.Equal((WindowReach.Open, ControlState.Enabled, ControlState.Missing, 1, 2, 0, false),
            (look.Reach, look.Control(PegasusControl.CompleteFlight), look.Control(PegasusControl.Submit), look.Cancels,
                look.UnnamedButtons, look.OtherButtons, look.Question));
        Assert.Equal(new PressAnswer(PressResult.Pressed), await Press(real, PegasusControl.CompleteFlight, look));
        Assert.Equal("pressed Finish Example", await window.Line());

        await window.Order("next");
        var summary = await Look(real);
        Assert.Equal((1, (bool?)true, ControlState.Enabled), (summary.TextFields, summary.FieldEmpty, summary.Control(PegasusControl.Submit)));
        Assert.Equal(PressResult.Pressed, (await Press(real, PegasusControl.Submit, summary)).Result);
        // Cancel beside Submit is never pressed: the next line is Submit's.
        Assert.Equal("pressed Send Example", await window.Line());
        // Nothing was typed, shown or moved.
        // A press's own action may activate the window, so that is not claimed here.
        Assert.StartsWith("state True -20000 -20000 0 ", await window.State());
    }

    [Fact]
    public async Task Text_in_the_field_is_seen_only_as_not_empty()
    {
        var window = await Start("button:Send Example", "field");
        await window.Order("type a");
        var look = await Look(Real());
        Assert.Equal((false, 1), (look.FieldEmpty, look.TextFields));
    }

    [Fact]
    public async Task The_two_texts_an_unknown_button_and_a_warning_are_seen()
    {
        await Start("text:No Example", "text:No examples found for now", "button:Send example", "button:Send Example please");
        var look = await Look(Real());
        Assert.Equal((true, true, 2, ControlState.Missing, false),
            (look.NoFlight, look.NoBookings, look.OtherButtons, look.Control(PegasusControl.Submit), look.Question));
    }

    [Fact]
    public async Task A_warning_word_is_a_question()
    {
        await Start("text:Upload FAILED", "button:Finish Example");
        Assert.True((await Look(Real())).Question);
    }

    [Theory]
    [InlineData("disable Finish Example", ControlState.Disabled)]
    [InlineData("double Finish Example", ControlState.Several)]
    public async Task A_disabled_or_double_button_is_not_pressed(string order, ControlState state)
    {
        var window = await Start();
        var real = Real();
        await window.Order(order);
        var look = await Look(real);
        Assert.Equal(state, look.Control(PegasusControl.CompleteFlight));
        Assert.Equal(PressResult.NotPressed, (await Press(real, PegasusControl.CompleteFlight, look)).Result);
    }

    [Fact]
    public async Task Missing_unproven_offscreen_refused_and_changed_are_not_pressed()
    {
        var window = await Start("button:Reload Example", "button:Finish Example", "--", "button:Send Example");
        var real = Real();
        var look = await Look(real);
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "control"), await Press(real, PegasusControl.Submit, look));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "unproven"), await Press(real, PegasusControl.Refresh, look));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "may"), await Press(real, PegasusControl.CompleteFlight, look, () => false));
        var off = Real(Calls(offscreen: "Finish Example"));
        Assert.Equal(ControlState.Disabled, (await Look(off)).Control(PegasusControl.CompleteFlight));
        Assert.Equal(PressResult.NotPressed, (await Press(off, PegasusControl.CompleteFlight)).Result);
        await window.Order("next");
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"), await Press(real, PegasusControl.CompleteFlight, look));
        // No press reached the window: its next line is the answer to this.
        Assert.StartsWith("state ", await window.State());
    }

    /// <summary>The window changes after the second look, before the press: nothing is filed.</summary>
    [Theory]
    [InlineData("type a")]
    [InlineData("dialog")]
    [InlineData("hide")]
    [InlineData("minimise")]
    [InlineData("disable Send Example")]
    public async Task A_change_after_the_second_look_is_not_pressed(string order)
    {
        var window = await Start("button:Send Example", "field");
        var real = Real(Calls(before: () =>
        {
            window.Order(order).GetAwaiter().GetResult();
            // A dialog takes a moment to show.
            Thread.Sleep(500);
        }));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"), await Press(real, PegasusControl.Submit));
        // No press reached the window: its next line is the answer to this.
        Assert.StartsWith("state ", await window.State());
    }

    /// <summary>
    /// Each call into the window costs, and the view of a flight under way holds a long list of events. As in 1.0.12 a text costs its
    /// kind, its name and its class; whether it is enabled or on the screen is asked of what is declared alone.
    /// </summary>
    [Fact]
    public async Task A_long_list_of_events_costs_no_more_calls_than_it_did()
    {
        async Task<Dictionary<string, int>> Calls1(int events)
        {
            string[] page = ["button:", "button:Finish Example", "button:Stop Example", "button:Else Example", "text:No Example", "text:No examples found today",
                .. Enumerable.Range(0, events).Select(i => $"text:Example event {i}")];
            var window = await Start(page);
            Dictionary<string, int> asked;
            WindowReach reach;
            var looks = 0;
            do
            {
                // A look that takes too long on a busy PC says that it can't read, and may still be asking: the next one has its own count.
                var mine = asked = new() { ["type"] = 0, ["name"] = 0, ["class"] = 0, ["enabled"] = 0, ["offscreen"] = 0 };
                reach = (await Look(Real(Calls(asks: what => { lock (mine) mine[what]++; })))).Reach;
            }
            while (reach == WindowReach.CantRead && ++looks < 3);
            Assert.Equal(WindowReach.Open, reach);
            _started[^1].Kill();
            await _started[^1].WaitForExitAsync();
            return asked;
        }
        var (few, many) = (await Calls1(10), await Calls1(210));
        // The one known button, and the two known texts beside it: what 1.0.12 asked, however long the list.
        Assert.Equal((1, 3), (few["enabled"], few["offscreen"]));
        Assert.Equal((1, 3), (many["enabled"], many["offscreen"]));
        Assert.Equal((200, 200, 200), (many["type"] - few["type"], many["name"] - few["name"], many["class"] - few["class"]));
    }

    /// <summary>The press was decided on the window of a run that has ended since.</summary>
    [Fact]
    public async Task A_program_that_was_closed_and_started_again_is_not_pressed()
    {
        await Start();
        var real = Real();
        var look = await Look(real);
        _started[^1].Kill();
        await _started[^1].WaitForExitAsync();
        var again = await Start();
        Assert.Equal(look.Controls.Order(), (await Look(real)).Controls.Order());
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"), await Press(real, PegasusControl.CompleteFlight, look));
        Assert.StartsWith("state ", await again.State());
    }

    /// <summary>Risk 1: whatever the plugin chooses, only its own button for the step the core decided on, by the press under way.</summary>
    [Fact]
    public async Task The_service_presses_nothing_the_core_did_not_decide_and_the_plugin_did_not_declare()
    {
        var window = await Start();
        await window.Order("next");
        var presses = new WindowPresses();
        var its = new PegasusPlugin().Manifest;
        var mine = its with { Program = its.Program! with { Process = Name }, Window = Names.Window };
        var windows = new OwnWindows(SimSourceKind.Real, presses, _ => Exe, Calls());
        var presser = (IOwnWindowPresser)windows.For(mine, typeof(IOwnWindowPresser))!;
        var reader = (IOwnWindowReader)windows.For(mine, typeof(IOwnWindowReader))!;
        Assert.True((await reader.ReadAsync(default)).Is(out var stands));
        var seen = new TrackerLook(WindowReach.Open) { Window = stands!.Window, Shape = "example" };
        async Task<PressAnswer> Press(TrackerStep step, string? key, int number = 1, string plugin = "pegasus", IOwnWindowPresser? by = null, TrackerLook? decided = null)
        {
            var way = new WindowPress(plugin, 1, step, key, decided ?? seen, () => true);
            presses.UnderWay = way;
            // It says what it was asked with, whatever the window holds.
            await (by ?? presser).PressAsync(number, _ => decided ?? seen, default);
            presses.UnderWay = null;
            return way.End("nothing");
        }
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "unproven"), await Press(TrackerStep.Complete, "submit"));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "unproven"), await Press(TrackerStep.Submit, "Stop Example"));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "unproven"), await Press(TrackerStep.Submit, null));
        // The program was started again: the service's own reading says so, though the plugin does not.
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"), await Press(TrackerStep.Submit, "submit", decided: seen with { Window = "1-1" }));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "nothing"), await Press(TrackerStep.Submit, "submit", number: 2));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "nothing"), await Press(TrackerStep.Submit, "submit", plugin: "other"));
        // Another plugin with a window of its own: its program does not run, so there is nothing to press in.
        var other = (IOwnWindowPresser)windows.For(mine with { Id = "other", Program = its.Program! with { Process = "WayPointNoSuchExample" } }, typeof(IOwnWindowPresser))!;
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"), await Press(TrackerStep.Submit, "submit", plugin: "other", by: other));
        // With no press under way there is none at all.
        Assert.False((await presser.PressAsync(1, _ => seen, default)).Known);
        // The first line of the window is that of the one press that was right.
        Assert.Equal(PressResult.Pressed, (await Press(TrackerStep.Submit, "submit")).Result);
        Assert.Equal("pressed Send Example", await window.Line());
        Assert.Null(windows.For(mine with { Window = null }, typeof(IOwnWindowPresser)));
    }

    [Fact]
    public async Task A_press_given_up_before_it_is_made_is_never_made_later()
    {
        var window = await Start();
        using var hold = new ManualResetEventSlim();
        using var reached = new ManualResetEventSlim();
        var real = Real(Calls(before: () =>
        {
            reached.Set();
            hold.Wait(TimeSpan.FromSeconds(20));
        }));
        var look = await Look(real);
        using var cancel = new CancellationTokenSource();
        var pressing = real.PressAsync(PegasusControl.CompleteFlight, look, Exe, null, () => true, cancel.Token);
        Assert.True(reached.Wait(TimeSpan.FromSeconds(20)));
        await cancel.CancelAsync();
        Assert.Equal(PressResult.NotPressed, (await pressing).Result);
        // While it hangs, no new call is made.
        Assert.Equal(WindowReach.CantRead, (await Look(real)).Reach);
        hold.Set();
        await Task.Delay(500);
        Assert.StartsWith("state ", await window.State());
    }

    [Theory]
    [InlineData("hide", false, WindowReach.TrayOnly)]
    [InlineData("hide", true, WindowReach.TrayOnly)]
    [InlineData("minimise", false, WindowReach.TrayOnly)]
    [InlineData("minimise", true, WindowReach.TrayOnly)]
    public async Task A_window_that_is_not_open_is_left_so(string order, bool besideAnEmptyOne, WindowReach reach)
    {
        var window = await Start();
        await window.Order(order);
        if (besideAnEmptyOne) await window.Order("empty");
        var before = await window.State();
        Assert.Equal(reach, (await Look(Real())).Reach);
        Assert.Equal(before, await window.State());
    }

    /// <summary>Beside Windows' own empty window it comes back too. That one on the screen reads as a question, so the pilot is asked and nothing is pressed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_minimised_window_comes_back_as_it_was_without_the_keyboard_and_can_be_read(bool besideAnEmptyOne)
    {
        var window = await Start();
        if (besideAnEmptyOne) await window.Order("empty");
        var before = await window.State();
        Assert.EndsWith(" False", before);
        await window.Order("minimise");
        var real = Real();
        Assert.True(await real.ShowAsync());
        var look = await Look(real);
        Assert.Equal((WindowReach.Open, besideAnEmptyOne), (look.Reach, look.Question));
        Assert.Equal(before, await window.State());
    }

    [Theory]
    [InlineData("taken back")]
    [InlineData("another folder")]
    [InlineData("another plugin")]
    [InlineData("runs above wayPoint")]
    [InlineData("taken off the screen")]
    [InlineData("open")]
    [InlineData("asks something")]
    [InlineData("two programs")]
    [InlineData("only an empty one left")]
    [InlineData("beside a second one")]
    public async Task Any_other_window_is_left_as_it_is(string what)
    {
        var window = await Start();
        if (what == "asks something") await window.Order("block");
        if (what != "open") await window.Order(what is "taken off the screen" or "only an empty one left" ? "hide" : "minimise");
        if (what == "only an empty one left") await window.Order("empty");
        if (what == "beside a second one") await window.Order("minimised");
        if (what == "two programs") await Start();
        var before = await window.State();
        var shown = 0;
        var real = Real(Calls(higher: what == "runs above wayPoint") with { Show = _ => shown++ });
        Assert.False(await real.ShowAsync(() => what != "taken back", what == "another folder" ? @"C:\ExampleTools\other\" + Name + ".exe" : null,
            what == "another plugin" ? "other" : "pegasus"));
        Assert.Equal((0, before), (shown, await window.State()));
    }

    [Theory]
    [InlineData("dialog", false)]
    [InlineData("empty", false)]
    [InlineData("question", true)]
    public async Task A_second_window_is_a_question(string second, bool inTheTray)
    {
        var window = await Start();
        if (inTheTray) await window.Order("hide");
        await window.Order(second);
        await Task.Delay(500);
        var look = await Look(Real());
        Assert.Equal((WindowReach.Open, true), (look.Reach, look.Question));
    }

    [Fact]
    public async Task Only_the_one_program_at_the_right_path_is_read()
    {
        Assert.Equal(WindowReach.NotRunning, (await Look(Real())).Reach);
        await Start();
        Assert.Equal(WindowReach.OtherPlace, (await Real().LookAsync(@"C:\ExampleTools\other\" + Name + ".exe", null, default)).Reach);
        Assert.Equal(WindowReach.NoPath, (await Real().LookAsync(null, null, default)).Reach);
        Assert.Equal(WindowReach.CantRead, (await Look(Real(Calls(path: _ => null)))).Reach);
        Assert.Equal(WindowReach.Elevated, (await Look(Real(Calls(higher: true)))).Reach);
        Assert.False(OwnWindows.RealCalls.Higher(Process.GetCurrentProcess().SafeHandle));
        await Start();
        Assert.Equal(WindowReach.SeveralPrograms, (await Look(Real())).Reach);
    }

    [Fact]
    public void The_real_class_is_built_only_for_a_real_run()
    {
        Assert.Throws<InvalidOperationException>(() => new OwnWindows(SimSourceKind.Replay, new(), _ => Exe));
        var tests = new DirectoryInfo(AppContext.BaseDirectory);
        while (tests is not null && !File.Exists(Path.Combine(tests.FullName, "WayPoint.slnx"))) tests = tests.Parent;
        var others = Directory.EnumerateFiles(Path.Combine(tests!.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != nameof(WindowsPegasusWindowTests) + ".cs" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("new " + nameof(OwnWindows) + "(", StringComparison.Ordinal));
        Assert.Empty(others);
    }
}
