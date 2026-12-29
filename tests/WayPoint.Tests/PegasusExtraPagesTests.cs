using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Looks;

namespace WayPoint.Tests;

/// <summary>
/// The pages wayPoint learned to press without the pilot, each beside a twin it refuses: an extra page with one plain
/// forward button, and Pegasus's flight view at the end of a flight. The values are invented.
/// </summary>
public sealed class PegasusExtraPagesTests
{
    private const string Id = "flight";
    private const string OtherFlight = "Pegasus has another flight loaded, not this one. wayPoint presses nothing there.";

    /// <summary>An extra page: one OK, the header's seven icons, nothing else.</summary>
    internal static PegasusLook Extra(PegasusControl button = PegasusControl.Ok, int unnamed = 7) =>
        Look(view: PegasusView.Other, unnamed: unnamed) with
        {
            Buttons = 1,
            Controls = new Dictionary<PegasusControl, ControlState> { [button] = ControlState.Enabled },
        };

    /// <summary>The flight view at its end: Cancel and Complete Flight, the step bar, this flight's line and more icons.</summary>
    internal static PegasusLook End(FlightMatch line = FlightMatch.Same) =>
        (Look(complete: ControlState.Enabled, cancels: 1, unnamed: 9, steps: 4, line: line, view: PegasusView.Other) with { MayEnd = true, Buttons = 6 });

    private static PegasusLook M(PegasusLook look) => look;

    private static readonly TrackerLogFacts Log = new(true, false, 0, 0, 0);

    private static TrackerFacts Prepare => new(
        Submits: true, Booked: true, Running: true, SimRunning: true, SimGone: false, Unmoved: true, OnStand: false,
        AtOrigin: true, AtDestination: false, OnGround: true, StoodStill: true, EnginesOff: true, BrakeSet: true,
        Log, ScreenSeen: true, Look: null, LogAtLook: null)
    { RefreshAsk = true, StartAsk = true, CompleteAsk = false };

    private static TrackerFacts Stand => Prepare with
    {
        Unmoved = false, OnStand = true, AtOrigin = false, AtDestination = true, Log = Log with { Completed = true },
        RefreshAsk = false, StartAsk = false, CompleteAsk = true, EndedAsPlanned = true,
    };

    private sealed class Run(TrackerFacts facts)
    {
        public TrackerFacts Facts { get; set; } = facts;
        private readonly HashSet<TrackerStep> _pressed = [];
        public TrackerHandling Handling { get; } = new(Id, "Pegasus", PegasusNames.Shipped.Steps(), _ => false);
        public List<(TrackerStep Step, PegasusControl Control)> Presses { get; } = [];
        private double _now;

        public void Turns(PegasusLook look, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var at = TimeSpan.FromSeconds(++_now);
                if (Handling.Step(Facts with { Look = look.Told(), LogAtLook = Facts.Log }, at) is not { } press) continue;
                Presses.Add((press.Step, PegasusShapes.ControlOf(press.Step, look)!.Value));
                _pressed.Add(press.Step);
                Handling.Answered(press.Step, new(PressResult.Pressed), at);
            }
        }

        public string? Line => (Handling.Words.Complete ?? Handling.Words.Refresh ?? Handling.Words.Start)?.Line;
    }

    [Fact]
    public void An_extra_page_is_the_one_with_a_single_plain_forward_button_and_nothing_else()
    {
        foreach (var button in PegasusShapes.Forwards) Assert.Equal(button, PegasusShapes.ForwardOf(M(Extra(button))));
        foreach (var twin in new[]
        {
            Extra() with { UserLine = FlightMatch.Differs }, Extra() with { BookingFields = FlightMatch.Differs },
            Extra() with { Listed = FlightMatch.Differs }, Extra() with { Buttons = 2 }, Extra() with { Buttons = 2, Cancels = 1 },
            Extra() with { OtherButtons = 1 }, Extra() with { TextFields = 1 }, Extra() with { Question = true },
            Extra() with { View = PegasusView.Select }, Extra() with { StepButtons = 1 }, Extra() with { Reach = WindowReach.TrayOnly },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Ok] = ControlState.Disabled } },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Ok] = ControlState.Several } },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Ok] = ControlState.Enabled, [PegasusControl.Next] = ControlState.Enabled } },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Ok] = ControlState.Enabled, [PegasusControl.CompleteFlight] = ControlState.Disabled } },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState> { [PegasusControl.Start] = ControlState.Enabled } },
            Extra() with { Controls = new Dictionary<PegasusControl, ControlState>() },
        }) Assert.Null(PegasusShapes.ForwardOf(M(twin)));
        Assert.Null(PegasusShapes.ForwardOf(null));
        // A known page never counts as an extra one, and an OK makes a known page unknown.
        Assert.False(PegasusShapes.CompletePage(M(Completed with { Controls = new Dictionary<PegasusControl, ControlState>(Completed.Controls) { [PegasusControl.Ok] = ControlState.Enabled } })));
    }

    [Fact]
    public void An_extra_page_is_pressed_after_its_countdown_and_the_known_pages_follow()
    {
        var run = new Run(Prepare);
        run.Turns(M(Extra()), 10);
        Assert.Empty(run.Presses);
        Assert.Equal("forward", run.Handling.View?.Step);
        run.Turns(M(Extra()), 1);
        Assert.Equal([(TrackerStep.Forward, PegasusControl.Ok)], run.Presses);
        Assert.Equal("wayPoint pressed the one button of an extra page. Waiting for the next page.", run.Line);
        run.Turns(Empty, 12);
        Assert.Equal([TrackerStep.Forward, TrackerStep.Refresh], run.Presses.Select(p => p.Step));
    }

    [Fact]
    public void Its_twins_are_never_pressed()
    {
        foreach (var twin in new[] { Extra() with { UserLine = FlightMatch.Differs }, Extra() with { Buttons = 2, Cancels = 1 }, Extra() with { Buttons = 2, OtherButtons = 1 } })
        {
            var run = new Run(Prepare);
            run.Turns(M(twin), 60);
            Assert.Empty(run.Presses);
        }
    }

    [Fact]
    public void A_page_that_stays_after_its_press_is_not_pressed_again()
    {
        var run = new Run(Prepare);
        run.Turns(M(Extra()), 80);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void At_most_three_extra_pages_are_passed()
    {
        var run = new Run(Prepare);
        // Four extra pages, each told from the one before by its icons.
        foreach (var icons in new[] { 4, 5, 6, 7 }) run.Turns(M(Extra(unnamed: icons)), 15);
        Assert.Equal(TrackerHandling.MaxForwards, run.Presses.Count);
        Assert.All(run.Presses, p => Assert.Equal(TrackerStep.Forward, p.Step));
    }

    [Fact]
    public void Nothing_is_pressed_once_the_flight_moved()
    {
        var run = new Run(Prepare with { Unmoved = false });
        run.Turns(M(Extra()), 30);
        Assert.Empty(run.Presses);
    }

    [Fact]
    public void Forward_presses_only_the_button_of_the_page_seen()
    {
        Assert.Equal(PegasusControl.Next, PegasusShapes.ControlOf(TrackerStep.Forward, M(Extra(PegasusControl.Next))));
        Assert.Null(PegasusShapes.ControlOf(TrackerStep.Forward, Completed));
    }

    [Fact]
    public void The_end_of_a_flight_is_its_flight_view_with_this_flights_line_cancel_and_complete_flight()
    {
        Assert.True(PegasusShapes.EndPage(End()));
        // More icons than the page recorded first: only the end's own line and this flight's let it count.
        Assert.False(PegasusShapes.CompletePage(End()));
        foreach (var twin in new[]
        {
            End(FlightMatch.Differs), End(FlightMatch.Unknown), M(End() with { MayEnd = false }), M(End() with { AirportButtons = 2 }), M(End() with { OtherButtons = 1 }),
            M(End() with { Cancels = 0 }), M(End() with { Cancels = 2 }), M(End() with { Question = true }), M(End() with { UnnamedButtons = 13 }),
            M(End() with { NoFlight = true }), M(End() with { TextFields = 1 }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.Submit] = ControlState.Enabled } }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.Ok] = ControlState.Enabled } }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.CompleteFlight] = ControlState.Several } }),
        }) Assert.False(PegasusShapes.EndPage(twin), twin.ToString());
    }

    [Fact]
    public void On_the_real_flight_page_nothing_is_pressed_before_the_flight_may_be_ended()
    {
        var run = new Run(Stand);
        run.Turns(RealPages.Of("flight").Look(), 60);
        Assert.Empty(run.Presses);
        run.Turns(RealPages.End.Look(), 15);
        Assert.Equal([(TrackerStep.Complete, PegasusControl.CompleteFlight)], run.Presses);
    }

    [Fact]
    public void Risk_6_wayPoint_answers_no_question_of_Pegasuss_and_goes_on_after_the_pilots_answer()
    {
        const string asks = "Pegasus asks you something. Answer it there: wayPoint presses nothing until then.";
        var run = new Run(Stand);
        run.Turns(RealPages.End.Look(), 5);
        Assert.NotNull(run.Handling.View);
        run.Turns(RealPages.End.Asking("Yes", "No").Look(), 90);
        Assert.Equal((asks, null), (run.Handling.Words.Complete!.Line, run.Handling.View));
        Assert.Empty(run.Presses);
        // "No": the page is back, and the countdown runs again in full.
        run.Turns(RealPages.End.Look(), 9);
        Assert.Empty(run.Presses);
        run.Turns(RealPages.End.Look(), 3);
        Assert.Equal([(TrackerStep.Complete, PegasusControl.CompleteFlight)], run.Presses);
        // The summary with a question over it is not sent either.
        run.Turns(Summary, 5);
        run.Turns(M(Summary with { Question = true, Box = true }), 90);
        Assert.Single(run.Presses);
        run.Turns(Summary, 12);
        Assert.Equal(PegasusControl.Submit, run.Presses[^1].Control);

        run = new Run(Prepare);
        run.Turns(RealPages.Of("pilot").Look(), 5);
        run.Turns(RealPages.Of("pilot").Asking("Yes", "No").Look(), 90);
        Assert.Empty(run.Presses);
        Assert.Equal(asks, (run.Handling.Words.Refresh ?? run.Handling.Words.Start)!.Line);
        run.Turns(RealPages.Of("pilot").Look(), 12);
        Assert.Equal(TrackerStep.Next, Assert.Single(run.Presses).Step);
    }

    // Tracked false: Pegasus's log says nothing, only the window showed the flight under way.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_flight_the_pilot_cancelled_in_Pegasus_is_not_started_again_by_itself(bool tracked)
    {
        var run = new Run(Prepare);
        run.Turns(RealPages.Of("flight").Look(), 5);
        if (tracked) run.Facts = run.Facts with { Log = Log with { Tracked = 1 } };
        run.Turns(RealPages.Of("flight").Asking("Yes", "No").Look(), 5);
        foreach (var page in new[] { "select", "pilot", "booking" })
        {
            run.Turns(RealPages.Of(page).Look(), 60);
            // The pilot is not sent to a second start either.
            if (!tracked) Assert.Equal((null, null), (run.Handling.Words.Refresh, run.Handling.Words.Start));
        }
        Assert.Empty(run.Presses);
        Assert.False(run.Handling.Wants(run.Facts, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void At_the_end_Complete_Flight_then_Submit_are_pressed_and_Cancel_never()
    {
        var run = new Run(Stand);
        run.Turns(End(), 11);
        Assert.Equal([(TrackerStep.Complete, PegasusControl.CompleteFlight)], run.Presses);
        run.Turns(Summary, 12);
        Assert.Equal([PegasusControl.CompleteFlight, PegasusControl.Submit], run.Presses.Select(p => p.Control));
        Assert.DoesNotContain(run.Presses, p => p.Control is not (PegasusControl.CompleteFlight or PegasusControl.Submit));
    }

    [Fact]
    public void Another_flights_line_at_the_end_presses_nothing_and_says_so()
    {
        foreach (var look in new[] { End(FlightMatch.Differs), M(Completed with { UserLine = FlightMatch.Differs }) })
        {
            var run = new Run(Stand);
            run.Turns(look, 90);
            Assert.Empty(run.Presses);
            Assert.Equal(OtherFlight, run.Line);
        }
    }

    [Fact]
    public void An_end_with_another_button_is_not_pressed()
    {
        var run = new Run(Stand);
        run.Turns(M(End() with { OtherButtons = 1 }), 90);
        Assert.Empty(run.Presses);
    }

    [Fact]
    public void A_summary_with_another_flights_line_is_not_sent()
    {
        var run = new Run(Stand);
        run.Turns(End(), 11);
        run.Turns(M(Summary with { UserLine = FlightMatch.Differs }), 40);
        Assert.Equal([TrackerStep.Complete], run.Presses.Select(p => p.Step));
    }

    [Fact]
    public void After_a_start_was_made_no_extra_page_is_pressed()
    {
        var run = new Run(Prepare);
        run.Turns(Empty, 15);
        run.Turns(Pilot(), 15);
        run.Turns(Start(), 15);
        Assert.Contains(run.Presses, p => p.Step == TrackerStep.Start);
        var before = run.Presses.Count;
        // Past the start's own wait for tracking, after which it stops: still nothing.
        run.Turns(M(Extra()), 100);
        Assert.Equal(before, run.Presses.Count);
        Assert.DoesNotContain(run.Presses, p => p.Step == TrackerStep.Forward);
    }

    [Fact]
    public void A_countdown_begun_on_one_extra_page_starts_again_in_full_on_another()
    {
        var run = new Run(Prepare);
        run.Turns(M(Extra(unnamed: 4)), 8);
        Assert.Equal("forward", run.Handling.View?.Step);
        // Another page with one OK, in the same window: not a second sooner than its own whole countdown.
        run.Turns(M(Extra(unnamed: 5)), 10);
        Assert.Empty(run.Presses);
        run.Turns(M(Extra(unnamed: 5)), 3);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void A_page_pressed_once_is_never_pressed_again_after_another()
    {
        var run = new Run(Prepare);
        run.Turns(M(Extra(unnamed: 4)), 12);
        run.Turns(M(Extra(unnamed: 5)), 12);
        Assert.Equal(2, run.Presses.Count);
        run.Turns(M(Extra(unnamed: 4)), 40);
        Assert.Equal(2, run.Presses.Count);
    }
}
