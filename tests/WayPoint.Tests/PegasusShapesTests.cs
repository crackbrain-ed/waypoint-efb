using System.Collections.Immutable;
using System.Globalization;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

/// <summary>Looks as Pegasus's pages give them, built from what was recorded.</summary>
internal static class Looks
{
    /// <summary>What the core is told of it.</summary>
    public static TrackerLook Told(this PegasusLook look) => PegasusShapes.Told(look);

    /// <summary>What wayPoint may press in a window with these names.</summary>
    public static HashSet<TrackerStep> Steps(this PegasusNames names) => [.. names.Window.Controls.SelectMany(c => c.For)];

    public static PegasusLook Look(
        ControlState refresh = ControlState.Missing, ControlState start = ControlState.Missing,
        ControlState complete = ControlState.Missing, ControlState submit = ControlState.Missing,
        bool noFlight = false, bool noBookings = false, int cancels = 0, int unnamed = 7, int fields = 0,
        bool? empty = null, bool question = false, int other = 0, string window = "w1",
        ControlState next = ControlState.Missing, ControlState cont = ControlState.Missing, PegasusView view = PegasusView.None,
        bool loggedOut = false, int steps = 0, FlightMatch line = FlightMatch.Unknown, FlightMatch booking = FlightMatch.Unknown,
        FlightMatch listed = FlightMatch.Unknown) =>
        new PegasusLook(WindowReach.Open)
        {
            Controls = new Dictionary<PegasusControl, ControlState>
            {
                [PegasusControl.Refresh] = refresh, [PegasusControl.Start] = start,
                [PegasusControl.CompleteFlight] = complete, [PegasusControl.Submit] = submit,
                [PegasusControl.Next] = next, [PegasusControl.Continue] = cont,
            },
            NoFlight = noFlight, NoBookings = noBookings, Cancels = cancels, UnnamedButtons = unnamed, TextFields = fields,
            FieldEmpty = empty, Question = question, OtherButtons = other, Window = window,
            View = view, NotLoggedIn = loggedOut, StepButtons = steps, UserLine = line, BookingFields = booking, Listed = listed,
        };

    public static PegasusLook Empty => Look(refresh: ControlState.Enabled, noFlight: true, noBookings: true, view: PegasusView.Select);
    public static PegasusLook Card(FlightMatch listed = FlightMatch.Same, ControlState refresh = ControlState.Enabled) =>
        Look(refresh: refresh, noFlight: true, view: PegasusView.Select, listed: listed);
    public static PegasusLook Notice => Look(cont: ControlState.Enabled, view: PegasusView.Notice, loggedOut: true);
    public static PegasusLook Pilot(FlightMatch line = FlightMatch.Same) =>
        Look(next: ControlState.Enabled, view: PegasusView.Pilot, cancels: 1, steps: 4, line: line);
    public static PegasusLook Booking => Start();
    public static PegasusLook Start(FlightMatch line = FlightMatch.Same, FlightMatch fields = FlightMatch.Same,
        ControlState start = ControlState.Enabled) =>
        Look(start: start, view: PegasusView.Booking, cancels: 1, steps: 4, line: line, booking: fields);
    public static PegasusLook Completed => Look(complete: ControlState.Enabled, cancels: 1);
    public static PegasusLook Summary => Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true);
}

internal static class RealPages
{
    public static readonly TrackedFlight Flight = new("EXA001", "XEXA", "XEXB");
    public static readonly IReadOnlyDictionary<string, string> Views = new Dictionary<string, string>
    {
        ["select"] = "BookingSelectView", ["pilot"] = "FlightPilotView", ["booking"] = "FlightBookingView", ["flight"] = "FlightActiveFlightView",
    };

    public static ImmutableList<WindowElement> Of(string page) => Read(page, "fixtures", "pegasus", "pages-2.0.19-beta12-20261228.txt");

    public static ImmutableList<WindowElement> Read(string page, params string[] file)
    {
        var seen = ImmutableList.CreateBuilder<WindowElement>();
        List<int> holders = [];
        var lines = File.ReadAllLines(Path.Combine([AppContext.BaseDirectory, .. file]));
        foreach (var line in lines.SkipWhile(l => l != $"== {page}").Skip(1).TakeWhile(l => l.Length > 0))
        {
            var item = line.TrimStart();
            var depth = (line.Length - item.Length) / 2;
            var into = depth == 0 ? -1 : holders[depth - 1];
            var (kind, rest) = item.Split(' ', 2) is [var a, var b] ? (a, b.Split(" | ")) : throw new FormatException(line);
            seen.Add(kind switch
            {
                "button" => Button(seen, Name(rest[0]), into, enabled: rest.Length == 1),
                "text" => new(ElementKind.Text, Name(rest[1]), rest[0], into, Shown: Declared.Texts.Any(t => rest[1].StartsWith(t.Text, StringComparison.Ordinal)) ? true : null),
                "field" => new(ElementKind.Field, "", "", into) { Empty = rest.Length > 1 },
                "list" => new(ElementKind.List, "", rest[0], into),
                "other" => new(ElementKind.Other, "", rest[0], into),
                _ => throw new FormatException(line),
            });
            holders.RemoveRange(depth, holders.Count - depth);
            holders.Add(seen.Count - 1);
        }
        Assert.NotEmpty(seen);
        return seen.ToImmutable();
    }

    private static string Name(string said) => said == "~" ? "" : said.StartsWith("U+", StringComparison.Ordinal)
        ? ((char)int.Parse(said[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString() : said;

    private static readonly OwnWindow Declared = PegasusNames.Shipped.Window;

    // As the service gives it: its control by the service's own rule, and its state for a declared one alone.
    private static WindowElement Button(IReadOnlyList<WindowElement> page, string name, int into, bool enabled = true)
    {
        List<string> holders = [];
        for (var up = into; up >= 0; up = page[up].In) holders.Add(page[up].Class);
        var onlyOne = holders.Select(h => Declared.Controls.FirstOrDefault(c => c.OnlyIn == h && h.Length > 0)?.Key).FirstOrDefault(k => k is not null);
        var control = WayPoint.App.OwnWindows.ControlOf(Declared, name, holders.Contains(Declared.Header!), onlyOne);
        return new(ElementKind.Button, name, "", into, control is null ? null : enabled, control is not null && enabled ? true : null) { Control = control };
    }

    public static ImmutableList<WindowElement> With(this ImmutableList<WindowElement> page, string name, string inClass) =>
        page.Add(Button(page, name, page.FindIndex(e => e.Class == inClass) is >= 0 and var at ? at : throw new ArgumentException(inClass)));

    public static ImmutableList<WindowElement> Saying(this ImmutableList<WindowElement> page, string was, string now) =>
        [.. page.Select(e => e.Kind == ElementKind.Text ? e with { Name = e.Name.Replace(was, now) } : e)];

    public static ImmutableList<WindowElement> End { get; } =
        [.. Of("flight").Select(e => e.Name == "Complete Flight" ? e with { Enabled = true, Shown = true } : e),
            new(ElementKind.Text, PegasusNames.Shipped.MayEnd, "TextBlock", Of("flight").FindIndex(e => e.Class == "DataGrid"), null, true)];

    // The box Pegasus opens over the page after Cancel, with these buttons.
    public static ImmutableList<WindowElement> Asking(this ImmutableList<WindowElement> page, params string[] buttons)
    {
        var box = Of("question");
        ImmutableList<WindowElement> asking = [.. page, .. box.Where(e => e.Kind != ElementKind.Button).Select(e => e with { In = e.In < 0 ? -1 : e.In + page.Count })];
        return buttons.Aggregate(asking, (all, name) => all.With(name, "MsBoxStandardView"));
    }

    public static ImmutableList<WindowElement> Page(string page) => page == "end" ? End : Of(page);

    public static PegasusLook Look(this ImmutableList<WindowElement> page, TrackedFlight? flight = null) =>
        new PegasusWindow(PegasusNames.Shipped, null!, null!).Read(new(WindowReach.Open) { Window = "w1", Elements = page }, flight ?? Flight);

    public static TrackerStep? Known(this PegasusLook look) => look.Told() is var told && told.Completes ? TrackerStep.Complete : told.Step;
}

public sealed class PegasusShapesTests
{
    private static readonly string[] Real = ["pilot", "booking", "flight", "end"];

    [Fact]
    public void The_pages_of_2_0_19_Beta_12_are_known_and_what_is_never_pressed_is_counted_apart()
    {
        (int, int, int, int, int, int) Counts(string page) => RealPages.Page(page).Look() is var l
            ? (l.OtherButtons, l.HeaderIcons, l.AirportButtons, l.ScrollButtons, l.UnnamedButtons, l.Cancels) : default;
        Assert.Equal((0, 3, 0, 0, 4, 1), Counts("pilot"));
        Assert.Equal((0, 3, 2, 0, 4, 1), Counts("booking"));
        Assert.Equal((0, 4, 0, 4, 4, 1), Counts("flight"));
        Assert.Equal(FlightMatch.Same, RealPages.Of("flight").Look().UserLine);
        Assert.False(PegasusShapes.EndPage(RealPages.Of("flight").Look()));
        Assert.Equal([TrackerStep.Next, TrackerStep.Start, TrackerStep.Complete, TrackerStep.Complete], Real.Select(p => RealPages.Page(p).Look().Known()!.Value));
        Assert.True(PegasusShapes.PilotPage(RealPages.Of("pilot").Look()));
        Assert.True(PegasusShapes.StartPage(RealPages.Of("booking").Look()));
        Assert.Equal(ControlState.Disabled, RealPages.Of("flight").Look().Told().Button(TrackerStep.Complete));
        Assert.True(PegasusShapes.EndPage(RealPages.End.Look()));
        // The line may be scrolled out of the table's sight.
        Assert.True(PegasusShapes.CompletePage(RealPages.End.Look()));
        // None of them is a button wayPoint could press.
        foreach (var name in (string[])["Airport Info", "Line up", "\uF013", "Cancel"])
            Assert.DoesNotContain(PegasusNames.Shipped.Window.Controls, c => c.Name == name);
    }

    [Theory]
    [InlineData("\uF2F1", true)]
    [InlineData("", true)]
    [InlineData("\uF2F1\uF2F1", false)]
    [InlineData("R", false)]
    [InlineData("Reload Example", false)]
    public void The_lone_button_of_the_bookings_is_Refresh_only_with_an_icon_or_nothing_for_a_name(string name, bool known)
    {
        var page = RealPages.Of("select");
        var look = page.SetItem(page.FindIndex(e => e.Name == "\uF2F1"), Renamed(page, name)).Look();
        Assert.Equal(known ? ControlState.Enabled : ControlState.Missing, look.Control(PegasusControl.Refresh));
        Assert.Equal(known ? TrackerStep.Refresh : null, look.Known());
        // The name of a control is that control wherever it stands.
        Assert.Equal("next", RealPages.Of("select").With("Next", "BookingSelectView")[^1].Control);
    }

    [Theory]
    [InlineData("flight")]
    [InlineData("end")]
    [InlineData("pilot")]
    [InlineData("booking")]
    [InlineData("select")]
    public void Risk_6_a_question_of_Pegasuss_over_a_page_is_the_pilots_whatever_buttons_it_has(string page)
    {
        var real = RealPages.Page(page);
        foreach (var buttons in new[] { new[] { "Yes", "No" }, ["OK"], ["Continue"], ["Submit", "Cancel"] })
        {
            var look = real.Asking(buttons).Look();
            var told = look.Told();
            Assert.Equal((true, true, null, false, false, false), (told.Question, told.AsksPilot, told.Forward, told.Completes, told.ReportOpen, told.ReportReady));
            Assert.Null(told.Step);
            // Nothing of it is counted to the page, so what is behind it stays known as what it is.
            Assert.Equal(real.Look() with { Question = true, Box = true, Controls = look.Controls }, look);
            Assert.Equal(real.Look().Controls, look.Controls);
        }
    }

    private static WindowElement Renamed(ImmutableList<WindowElement> page, string name) =>
        page.With(name, "BookingSelectView")[^1];

    [Fact]
    public void Two_buttons_in_the_bookings_or_one_of_the_header_are_not_Refresh()
    {
        var page = RealPages.Of("select");
        foreach (var second in new[] { "\uF013", "" })
        {
            var look = page.With(second, "BookingSelectView").Look();
            Assert.Equal((ControlState.Several, null), (look.Control(PegasusControl.Refresh), look.Known()));
        }
        var into = page.FindIndex(e => e.Class == "HeaderControl");
        Assert.All(page.Where(e => e.In == into), e => Assert.Null(e.Control));
        // A header inside the view keeps its buttons too.
        var inside = page.Add(new(ElementKind.Other, "", "HeaderControl", page.FindIndex(e => e.Class == "BookingSelectView")));
        inside = inside.Add(WayPoint.App.OwnWindows.ControlOf(PegasusNames.Shipped.Window, "\uF013", header: true, "refresh") is null
            ? new(ElementKind.Button, "\uF013", "", inside.Count - 1) : throw new InvalidOperationException());
        Assert.Equal(TrackerStep.Refresh, inside.Look().Known());
    }

    [Fact]
    public void Risk_5_an_older_Pegasus_whose_header_has_no_names_and_whose_pages_lack_the_new_buttons_is_known()
    {
        foreach (var page in Real)
        {
            // It had no fourth button in the header. The places are kept: a button that is gone becomes an element that holds nothing.
            ImmutableList<WindowElement> older = [.. RealPages.Page(page).Select(e =>
                e.Kind != ElementKind.Button ? e : e.Name == "\uF04C" ? new(ElementKind.Other, "", "", e.In) : e.Name is [>= '\uE000' and <= '\uF8FF'] ? e with { Name = "" }
                : PegasusNames.Shipped.ScrollButtons.Append("Airport Info").Contains(e.Name) ? new(ElementKind.Other, "", "", e.In) : e)];
            var look = older.Look();
            Assert.Equal((0, 0, 0, 7), (look.HeaderIcons, look.AirportButtons, look.ScrollButtons, look.UnnamedButtons));
            Assert.Equal(RealPages.Page(page).Look().Known(), look.Known());
        }
    }

    public static TheoryData<string, string> Planted
    {
        get
        {
            TheoryData<string, string> all = [];
            foreach (var page in Real)
                foreach (var what in new[] { "unknown", "cancel", "icon", "two icons as one name", "word in the header", "scroll name", "airport name", "otherFlight" })
                    all.Add(page, what);
            return all;
        }
    }

    [Theory]
    [MemberData(nameof(Planted))]
    public void Risk_1_one_thing_more_on_a_real_page_and_it_is_unknown(string page, string what)
    {
        var (real, view) = (RealPages.Page(page), RealPages.Views[page == "end" ? "flight" : page]);
        var look = what switch
        {
            "unknown" => real.With("Example", view),
            "cancel" => real.With("Cancel", view),
            "icon" => real.With("\uF013", view),
            "two icons as one name" => real.With("\uF013\uF013", "HeaderControl"),
            "word in the header" => real.With("Example", "HeaderControl"),
            "scroll name" => real.With("Line up", view),
            "airport name" => real.With("Airport Info", page == "booking" ? view : "FlightView"),
            _ => real.Saying("EXA001", "EXA009"),
        };
        Assert.NotNull(real.Look().Known());
        Assert.Null(look.Look().Known());
        if (what == "airport name") Assert.Equal(page == "booking" ? (0, 3) : (1, 0), (look.Look().OtherButtons, look.Look().AirportButtons));
    }

    [Fact]
    public void The_completed_page_and_each_number_one_off()
    {
        Assert.True(PegasusShapes.CompletePage(Looks.Completed));
        Assert.True(PegasusShapes.CompletePage(Looks.Look(complete: ControlState.Enabled, cancels: 1, unnamed: 3)));
        foreach (var off in new[]
        {
            Looks.Look(complete: ControlState.Disabled, cancels: 1), Looks.Look(complete: ControlState.Several, cancels: 1),
            Looks.Look(complete: ControlState.Enabled, cancels: 0), Looks.Look(complete: ControlState.Enabled, cancels: 2),
            Looks.Look(complete: ControlState.Enabled, cancels: 1, unnamed: 8),
            Looks.Look(complete: ControlState.Enabled, cancels: 1, other: 1),
            Looks.Look(complete: ControlState.Enabled, cancels: 1, question: true),
            Looks.Look(complete: ControlState.Enabled, cancels: 1, noFlight: true),
            Looks.Look(complete: ControlState.Enabled, cancels: 1, submit: ControlState.Enabled),
            Looks.Completed with { Reach = WindowReach.CantRead },
        }) Assert.False(PegasusShapes.CompletePage(off), off.ToString());
    }

    [Fact]
    public void The_summary_open_and_pressable()
    {
        Assert.True(PegasusShapes.SummaryPage(Looks.Summary));
        Assert.True(PegasusShapes.SummaryPage(Looks.Look(submit: ControlState.Enabled, cancels: 2, fields: 1, empty: true, complete: ControlState.Enabled)));
        foreach (var off in new[]
        {
            Looks.Look(submit: ControlState.Disabled, cancels: 1, fields: 1, empty: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 0, fields: 1, empty: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 3, fields: 1, empty: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 0, empty: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 2, empty: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: false),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, complete: ControlState.Several),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, noFlight: true),
            Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, question: true),
        }) Assert.False(PegasusShapes.SummaryPage(off), off.ToString());
        // Open, but not pressable: enough to end Complete.
        Assert.True(PegasusShapes.SummaryOpen(Looks.Look(submit: ControlState.Disabled, question: true, unnamed: 12, other: 3)));
        Assert.False(PegasusShapes.SummaryOpen(Looks.Completed));
        Assert.False(PegasusShapes.SummaryOpen(Looks.Look(submit: ControlState.Enabled, noFlight: true)));
    }

    [Fact]
    public void The_empty_page()
    {
        Assert.True(TrackerHandling.NothingLeft(Looks.Empty.Told()));
        Assert.False(TrackerHandling.NothingLeft(Looks.Look(noFlight: true).Told()));
        Assert.False(TrackerHandling.NothingLeft(Looks.Look(noBookings: true).Told()));
    }

    [Fact]
    public void The_four_prepare_pages()
    {
        Assert.True(PegasusShapes.NoticePage(Looks.Notice));
        // What else the notice holds changes with every version.
        Assert.True(PegasusShapes.NoticePage(Looks.Notice with { OtherButtons = 1, UnnamedButtons = 9 }));
        Assert.True(PegasusShapes.SelectEmptyPage(Looks.Empty));
        Assert.True(PegasusShapes.SelectListedPage(Looks.Card()));
        Assert.True(PegasusShapes.SelectListedPage(Looks.Card(refresh: ControlState.Disabled)));
        Assert.True(PegasusShapes.PilotPage(Looks.Pilot()));
        Assert.True(PegasusShapes.StartPage(Looks.Start()));
        Assert.True(PegasusShapes.StartPage(Looks.Start(start: ControlState.Disabled)));
        Assert.True(TrackerHandling.FlightShown(Looks.Pilot().Told()));
        Assert.True(TrackerHandling.FlightShown(Looks.Start().Told()));
        Assert.False(TrackerHandling.FlightShown(Looks.Empty.Told()));
        foreach (var off in new[]
        {
            Looks.Notice with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Continue] = ControlState.Several } },
            Looks.Notice with { Controls = new Dictionary<PegasusControl, ControlState>() }, Looks.Notice with { Cancels = 1 }, Looks.Notice with { NotLoggedIn = false },
            Looks.Notice with { View = PegasusView.Other }, Looks.Notice with { Question = true },
        }) Assert.False(PegasusShapes.NoticePage(off));
        foreach (var off in new[]
        {
            Looks.Empty with { OtherButtons = 1 }, Looks.Empty with { View = PegasusView.Other },
            Looks.Empty with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Refresh] = ControlState.Several } },
            Looks.Empty with { Controls = new Dictionary<PegasusControl, ControlState>() }, Looks.Empty with { NoBookings = false },
            Looks.Empty with { Question = true },
        }) Assert.False(PegasusShapes.SelectEmptyPage(off));
        foreach (var off in new[]
        {
            Looks.Card(FlightMatch.Unknown), Looks.Card(FlightMatch.Differs), Looks.Card(refresh: ControlState.Several),
            Looks.Card() with { NoFlight = false }, Looks.Card() with { NoBookings = true }, Looks.Card() with { OtherButtons = 1 },
            Looks.Card() with { Question = true }, Looks.Card() with { View = PegasusView.Other }, Looks.Empty,
        }) Assert.False(PegasusShapes.SelectListedPage(off));
        foreach (var off in new[]
        {
            Looks.Pilot() with { Cancels = 2 }, Looks.Pilot() with { OtherButtons = 1 }, Looks.Pilot() with { View = PegasusView.Booking },
            Looks.Pilot() with { StepButtons = 5 }, Looks.Pilot() with { Question = true },
        }) Assert.False(PegasusShapes.PilotPage(off));
        foreach (var off in new[]
        {
            Looks.Start() with { Cancels = 2 }, Looks.Start() with { OtherButtons = 1 }, Looks.Start() with { View = PegasusView.Pilot },
            Looks.Start() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Start] = ControlState.Several } },
        }) Assert.False(PegasusShapes.StartPage(off));
    }

    [Fact]
    public void The_mark_changes_with_the_page_and_the_matches()
    {
        var marks = new[]
        {
            Looks.Pilot().Told().Shape, Looks.Pilot(FlightMatch.Differs).Told().Shape, Looks.Pilot(FlightMatch.Unknown).Told().Shape,
            Looks.Start().Told().Shape, Looks.Start(fields: FlightMatch.Unknown).Told().Shape, Looks.Notice.Told().Shape,
            (Looks.Pilot() with { StepButtons = 3 }).Told().Shape, (Looks.Pilot() with { View = PegasusView.Other }).Told().Shape,
            (Looks.Notice with { NotLoggedIn = false }).Told().Shape,
            Looks.Card().Told().Shape, Looks.Card(FlightMatch.Differs).Told().Shape,
        };
        Assert.Equal(marks.Length, marks.Distinct().Count());
    }

    [Fact]
    public void A_look_holds_no_text_but_the_windows_mark()
    {
        var texts = typeof(PegasusLook).GetProperties().Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).Order();
        Assert.Equal(["Window"], texts);
        Assert.NotEqual(Looks.Summary.Told().Shape, Looks.Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: false).Told().Shape);
        Assert.Equal(Looks.Summary.Told().Shape, Looks.Summary.Told().Shape);
    }
}

public sealed class PegasusShapeLogTests
{
    private static readonly PegasusLook[] Pages =
    [
        Looks.Empty, Looks.Card(), Looks.Card(FlightMatch.Differs), Looks.Notice, Looks.Pilot(), Looks.Pilot(FlightMatch.Differs),
        Looks.Start(), Looks.Completed, Looks.Summary, new PegasusLook(WindowReach.TrayOnly), new PegasusLook(WindowReach.CantRead),
        RealPages.Of("pilot").Look(), RealPages.Of("booking").Look(), RealPages.Of("flight").Look(), RealPages.End.Look(),
    ];

    [Fact]
    public void The_shape_line_holds_states_and_counts_only()
    {
        foreach (var look in Pages)
        {
            var said = PegasusShapes.Describe(look);
            Assert.True(LookWords.Are(said), said);
            // Nothing a window could have written: an invented callsign, airports, a pilot's name, or the window's own mark.
            foreach (var needle in new[] { "EXA001", "XEXA", "XEXB", "Example Pilot", look.Window ?? "-" })
                Assert.DoesNotContain(needle, said);
        }
        Assert.Equal(Pages.Length, Pages.Select(PegasusShapes.Describe).Distinct().Count());
    }

    [Fact]
    public void A_line_with_anything_else_is_no_shape()
    {
        var said = PegasusShapes.Describe(Looks.Pilot());
        Assert.False(LookWords.Are(said.Replace("line=same", "line=XEXA")));
        Assert.False(LookWords.Are(said + " callsign=EXA001"));
        Assert.False(LookWords.Are(said.Replace("unnamed=7", "unnamed=8200417")));
        Assert.False(LookWords.Are(said.Replace("reach=", "where=")));
        Assert.False(LookWords.Are(""));
    }
}
