using System.Diagnostics;
using WayPoint.App;
using WayPoint.Core.Pegasus;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>
/// The real window class against a small program of our own, with invented names, and nothing else. It acts on every
/// process of that name and path, so it runs with the other window tests, one at a time.
/// </summary>
[Collection(WindowsProgramTests.Name)]
public sealed class WindowsPegasusWindowTests : IDisposable
{
    private const string Name = "WayPoint.TestWindow";
    private static readonly string Exe = Path.Combine(AppContext.BaseDirectory, Name + ".exe");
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
        BookingView = "ExampleBookingView", SelectView = "ExampleSelectView",
    };

    private static readonly PegasusFlight Flight = new("EXA001", "XEXA", "XEXB");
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

    public WindowsPegasusWindowTests()
    {
        var others = Process.GetProcessesByName(Name);
        foreach (var other in others) other.Dispose();
        Assert.True(others.Length == 0, "A test window from elsewhere is running; nothing may be pressed.");
    }

    public void Dispose()
    {
        foreach (var process in _started)
        {
            // Only what this test started.
            if (!process.HasExited) process.Kill();
            process.WaitForExit(5000);
            process.Dispose();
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
    private static PegasusCalls Calls(string? offscreen = null, bool higher = false, Action? before = null,
        Func<Microsoft.Win32.SafeHandles.SafeProcessHandle, string?>? path = null) =>
        WindowsPegasusWindow.RealCalls with
        {
            Offscreen = (name, _) => name == offscreen, Higher = _ => higher, BeforePress = before ?? (() => { }),
            PathOf = path ?? WindowsPegasusWindow.RealCalls.PathOf,
        };

    private static WindowsPegasusWindow Real(PegasusCalls? calls = null) =>
        new(SimSourceKind.Real, Names, () => Name, calls ?? Calls());

    private static Task<PegasusLook> Look(WindowsPegasusWindow real) => real.LookAsync(Exe, null, default);

    private static async Task<PressAnswer> Press(
        WindowsPegasusWindow real, PegasusControl control, PegasusLook? seen = null, Func<bool>? may = null) =>
        await real.PressAsync(control, seen ?? await Look(real), Exe, null, may ?? (() => true), default);

    private static WindowsPegasusWindow RealViews(PegasusCalls? calls = null) =>
        new(SimSourceKind.Real, ViewNames, () => Name, calls ?? Calls());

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
            _started[^1].WaitForExit(5000);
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

    [Fact]
    public async Task Refresh_is_the_only_button_in_its_view_and_header_buttons_are_never_it()
    {
        var window = await StartIn("views", SelectPage);
        var real = RealViews();
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((ControlState.Enabled, 3, true, true), (look.Control(PegasusControl.Refresh), look.UnnamedButtons, look.NoFlight, look.NoBookings));
        Assert.Equal(new PressAnswer(PressResult.Pressed),
            await real.PressAsync(PegasusControl.Refresh, look, Exe, Flight, () => true, default));
        // The view's own button, not one of the header's three.
        Assert.Equal("pressed Refresh", await window.Line());
        await window.Order("disable view:ExampleSelectView");
        Assert.Equal(ControlState.Disabled, (await real.LookAsync(Exe, Flight, default)).Control(PegasusControl.Refresh));
    }

    [Theory]
    [InlineData("two")]
    [InlineData("none")]
    [InlineData("header")]
    public async Task Two_buttons_in_the_view_or_no_view_is_not_refresh(string how)
    {
        string[] page = how switch
        {
            "two" => [.. HeaderButtons, "view:ExampleSelectView", "button:~A", "button:~B", "text:No Example", "text:No examples found", "end"],
            "none" => [.. HeaderButtons, "text:No Example", "text:No examples found", "button:~Refresh"],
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
        var other = new PegasusFlight("EXA002", "XEXA", "XEXB");
        Assert.Equal(BookingMatch.Differs, (await real.LookAsync(Exe, other, default)).UserLine);
        Assert.Equal(BookingMatch.Unknown, (await real.LookAsync(Exe, null, default)).UserLine);
        Assert.Equal(BookingMatch.Unknown, (await real.LookAsync(Exe, Flight with { To = null }, default)).UserLine);
        var look = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((BookingMatch.Same, ControlState.Enabled), (look.UserLine, look.Control(PegasusControl.Next)));
        // The page changes between the look and the press.
        await window.Order("next");
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"),
            await real.PressAsync(PegasusControl.Next, look, Exe, Flight, () => true, default));
        // The flight changes between them: the same page now reads differently.
        var booking = await real.LookAsync(Exe, Flight, default);
        Assert.Equal((BookingMatch.Same, BookingMatch.Same), (booking.UserLine, booking.BookingFields));
        Assert.Equal(new PressAnswer(PressResult.NotPressed, "changed"),
            await real.PressAsync(PegasusControl.Start, booking, Exe, other, () => true, default));
        Assert.Equal(PressResult.Pressed, (await real.PressAsync(PegasusControl.Start, booking, Exe, Flight, () => true, default)).Result);
        Assert.Equal("pressed Begin Example", await window.Line());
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
    [InlineData("same", BookingMatch.Same)]
    [InlineData("callsign", BookingMatch.Differs)]
    [InlineData("from", BookingMatch.Differs)]
    [InlineData("to", BookingMatch.Differs)]
    [InlineData("hyphen", BookingMatch.Same)]
    [InlineData("none", BookingMatch.Unknown)]
    [InlineData("two", BookingMatch.Unknown)]
    [InlineData("noLine", BookingMatch.Unknown)]
    public void LineMatch_compares_the_user_line_with_the_flight(string what, BookingMatch expected)
    {
        string[] texts = what switch
        {
            "callsign" => ["EXA009 — XEXA-XEXB"], "from" => ["EXA001 — XEXC-XEXB"], "to" => ["EXA001 — XEXA-XEXC"],
            "hyphen" => [" exa001 - xexa-xexb "], "two" => ["EXA001 — XEXA-XEXB", "EXA001 — XEXA-XEXB"],
            "noLine" => ["No Flight"], _ => ["EXA001 — XEXA-XEXB"],
        };
        Assert.Equal(expected, WindowsPegasusWindow.LineMatch(texts, what == "none" ? new("EXA001", "XEXA", null) : Flight));
        if (what == "same") Assert.Equal(BookingMatch.Unknown, WindowsPegasusWindow.LineMatch(texts, null));
    }

    [Theory]
    [InlineData("all", BookingMatch.Same, BookingMatch.Same)]
    [InlineData("noCallsign", BookingMatch.Same, BookingMatch.Unknown)]
    [InlineData("noArrival", BookingMatch.Same, BookingMatch.Unknown)]
    [InlineData("all", BookingMatch.Differs, BookingMatch.Differs)]
    [InlineData("all", BookingMatch.Unknown, BookingMatch.Same)]
    [InlineData("sameAirport", BookingMatch.Same, BookingMatch.Unknown)]
    public void FieldsMatch_looks_for_the_flights_values_and_only_the_line_says_differs(string what, BookingMatch line, BookingMatch expected)
    {
        string[] texts = what switch
        {
            "noCallsign" => ["XEXA Airport", "XEXB Airport"], "noArrival" => ["EXA001", "XEXA Airport"],
            "sameAirport" => ["EXA001", "XEXA Airport"], _ => ["EXA001", "XEXA - Airport", "XEXB"],
        };
        var flight = what == "sameAirport" ? new PegasusFlight("EXA001", "XEXA", "XEXA") : Flight;
        Assert.Equal(expected, WindowsPegasusWindow.FieldsMatch(texts, flight, line));
    }

    [Theory]
    [InlineData("card", BookingMatch.Same)]
    [InlineData("other", BookingMatch.Differs)]
    [InlineData("two", BookingMatch.Unknown)]
    [InlineData("route", BookingMatch.Unknown)]
    [InlineData("nothing", BookingMatch.Unknown)]
    public void CardMatch_knows_only_a_single_card_with_each_value_once(string what, BookingMatch expected)
    {
        string[] card = ["XEXA", "Example Airport", "EXA001", "XA1", "", "XEXB", "Another Airport"];
        string[] texts = what switch
        {
            "other" => [.. card.Select(t => t == "EXA001" ? "EXA002" : t)], "two" => [.. card, .. card.Select(t => t == "EXA001" ? "EXA002" : t)],
            "route" => [.. card.Select(t => t == "XEXB" ? "XEXC" : t)], "nothing" => [], _ => card,
        };
        Assert.Equal(expected, WindowsPegasusWindow.CardMatch(texts, Flight));
        Assert.Equal(BookingMatch.Unknown, WindowsPegasusWindow.CardMatch(texts, Flight with { To = null }));
        // There and back to one airport: its code stands twice.
        Assert.NotEqual(BookingMatch.Same, WindowsPegasusWindow.CardMatch([.. texts.Select(t => t == "XEXB" ? "XEXA" : t)], Flight with { To = "XEXA" }));
    }

    [Fact]
    public async Task A_listed_booking_is_compared_and_the_refresh_beside_it_still_found()
    {
        string[] page = [.. HeaderButtons, "view:ExampleSelectView", "button:~Refresh", "text:No Example",
            "list:XEXA|Example Airport|EXA001|XA1|XEXB|Another Airport", "end"];
        await StartIn("views", page);
        var look = await RealViews().LookAsync(Exe, Flight, default);
        Assert.Equal((BookingMatch.Same, ControlState.Enabled, PegasusView.Select, false), (look.Listed, look.Control(PegasusControl.Refresh), look.View, look.NoBookings));
        Assert.Equal(BookingMatch.Differs, (await RealViews().LookAsync(Exe, Flight with { Callsign = "EXA002" }, default)).Listed);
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
    [InlineData("hide", WindowReach.TrayOnly)]
    [InlineData("minimise", WindowReach.TrayOnly)]
    public async Task A_window_that_is_not_open_is_left_so(string order, WindowReach reach)
    {
        var window = await Start();
        await window.Order(order);
        var before = await window.State();
        Assert.Equal(reach, (await Look(Real())).Reach);
        Assert.Equal(before, await window.State());
    }

    [Fact]
    public async Task A_second_window_is_a_question()
    {
        var window = await Start();
        await window.Order("dialog");
        await Task.Delay(500);
        Assert.True((await Look(Real())).Question);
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
        Assert.False(WindowsPegasusWindow.RealCalls.Higher(Process.GetCurrentProcess().SafeHandle));
        await Start();
        Assert.Equal(WindowReach.SeveralPrograms, (await Look(Real())).Reach);
    }

    [Fact]
    public void The_real_class_is_built_only_for_a_real_run()
    {
        Assert.Throws<InvalidOperationException>(() => new WindowsPegasusWindow(SimSourceKind.Replay, Names, () => Name));
        var tests = new DirectoryInfo(AppContext.BaseDirectory);
        while (tests is not null && !File.Exists(Path.Combine(tests.FullName, "WayPoint.slnx"))) tests = tests.Parent;
        var others = Directory.EnumerateFiles(Path.Combine(tests!.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != nameof(WindowsPegasusWindowTests) + ".cs" && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("new " + nameof(WindowsPegasusWindow) + "(", StringComparison.Ordinal));
        Assert.Empty(others);
    }
}
