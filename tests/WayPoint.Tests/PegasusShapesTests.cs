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

public sealed class PegasusShapesTests
{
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
