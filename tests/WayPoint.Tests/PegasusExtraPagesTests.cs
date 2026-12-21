using WayPoint.Core.Pegasus;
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
    internal static PegasusLook End(BookingMatch line = BookingMatch.Same) =>
        (Look(complete: ControlState.Enabled, cancels: 1, unnamed: 9, steps: 4, line: line, view: PegasusView.Other) with { MayEnd = true, Buttons = 6 }).Marked();

    private static PegasusLook M(PegasusLook look) => look.Marked();

    private static readonly PegasusLogFacts Log = new(true, false, 0, 0, 0);

    private static PegasusFacts Prepare => new(
        Submits: true, Booked: true, Running: true, SimRunning: true, SimGone: false, Unmoved: true, OnStand: false,
        AtOrigin: true, AtDestination: false, OnGround: true, StoodStill: true, EnginesOff: true, BrakeSet: true,
        Log, ScreenSeen: true, Look: null, LogAtLook: null)
    { RefreshAsk = true, StartAsk = true, CompleteAsk = false };

    private static PegasusFacts Stand => Prepare with
    {
        Unmoved = false, OnStand = true, AtOrigin = false, AtDestination = true, Log = Log with { Completed = true },
        RefreshAsk = false, StartAsk = false, CompleteAsk = true,
    };

    private sealed class Run(PegasusFacts facts)
    {
        public PegasusFacts Facts { get; set; } = facts;
        private readonly HashSet<PegasusStep> _pressed = [];
        public PegasusHandling Handling { get; } = new(Id, PegasusNames.Shipped, _ => false);
        public List<(PegasusStep Step, PegasusControl Control)> Presses { get; } = [];
        private double _now;

        public void Turns(PegasusLook look, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var at = TimeSpan.FromSeconds(++_now);
                if (Handling.Step(Facts with { Look = look, LogAtLook = Facts.Log }, at) is not { } press) continue;
                Presses.Add((press.Step, PegasusHandling.ControlOf(press.Step, press.Seen)));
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
            Extra() with { UserLine = BookingMatch.Differs }, Extra() with { BookingFields = BookingMatch.Differs },
            Extra() with { Listed = BookingMatch.Differs }, Extra() with { Buttons = 2 }, Extra() with { Buttons = 2, Cancels = 1 },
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
        Assert.Equal([(PegasusStep.Forward, PegasusControl.Ok)], run.Presses);
        run.Turns(Empty, 12);
        Assert.Equal([PegasusStep.Forward, PegasusStep.Refresh], run.Presses.Select(p => p.Step));
    }

    [Fact]
    public void Its_twins_are_never_pressed()
    {
        foreach (var twin in new[] { Extra() with { UserLine = BookingMatch.Differs }, Extra() with { Buttons = 2, Cancels = 1 }, Extra() with { Buttons = 2, OtherButtons = 1 } })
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
        Assert.Equal(PegasusHandling.MaxForwards, run.Presses.Count);
        Assert.All(run.Presses, p => Assert.Equal(PegasusStep.Forward, p.Step));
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
        Assert.Equal(PegasusControl.Next, PegasusHandling.ControlOf(PegasusStep.Forward, M(Extra(PegasusControl.Next))));
        Assert.Throws<ArgumentException>(() => PegasusHandling.ControlOf(PegasusStep.Forward));
        Assert.Throws<ArgumentException>(() => PegasusHandling.ControlOf(PegasusStep.Forward, Completed));
    }

    [Fact]
    public void The_end_of_a_flight_is_its_flight_view_with_this_flights_line_cancel_and_complete_flight()
    {
        Assert.True(PegasusShapes.EndPage(End()));
        // More icons than the page recorded first: only the end's own line and this flight's let it count.
        Assert.False(PegasusShapes.CompletePage(End()));
        foreach (var twin in new[]
        {
            End(BookingMatch.Differs), End(BookingMatch.Unknown), M(End() with { MayEnd = false }), M(End() with { OtherButtons = 1 }),
            M(End() with { Cancels = 0 }), M(End() with { Cancels = 2 }), M(End() with { Question = true }), M(End() with { UnnamedButtons = 13 }),
            M(End() with { NoFlight = true }), M(End() with { TextFields = 1 }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.Submit] = ControlState.Enabled } }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.Ok] = ControlState.Enabled } }),
            M(End() with { Controls = new Dictionary<PegasusControl, ControlState>(End().Controls) { [PegasusControl.CompleteFlight] = ControlState.Several } }),
        }) Assert.False(PegasusShapes.EndPage(twin), twin.ToString());
    }

    [Fact]
    public void At_the_end_Complete_Flight_then_Submit_are_pressed_and_Cancel_never()
    {
        var run = new Run(Stand);
        run.Turns(End(), 11);
        Assert.Equal([(PegasusStep.Complete, PegasusControl.CompleteFlight)], run.Presses);
        run.Turns(Summary, 12);
        Assert.Equal([PegasusControl.CompleteFlight, PegasusControl.Submit], run.Presses.Select(p => p.Control));
        Assert.DoesNotContain(run.Presses, p => p.Control is not (PegasusControl.CompleteFlight or PegasusControl.Submit));
    }

    [Fact]
    public void Another_flights_line_at_the_end_presses_nothing_and_says_so()
    {
        foreach (var look in new[] { End(BookingMatch.Differs), M(Completed with { UserLine = BookingMatch.Differs }) })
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
        run.Turns(M(Summary with { UserLine = BookingMatch.Differs }), 40);
        Assert.Equal([PegasusStep.Complete], run.Presses.Select(p => p.Step));
    }

    [Fact]
    public void After_a_start_was_made_no_extra_page_is_pressed()
    {
        var run = new Run(Prepare);
        run.Turns(Empty, 15);
        run.Turns(Pilot(), 15);
        run.Turns(Start(), 15);
        Assert.Contains(run.Presses, p => p.Step == PegasusStep.Start);
        var before = run.Presses.Count;
        // Past the start's own wait for tracking, after which it stops: still nothing.
        run.Turns(M(Extra()), 100);
        Assert.Equal(before, run.Presses.Count);
        Assert.DoesNotContain(run.Presses, p => p.Step == PegasusStep.Forward);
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
