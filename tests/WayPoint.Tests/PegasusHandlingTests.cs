using WayPoint.Tests.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Looks;

namespace WayPoint.Tests;

public sealed class PegasusHandlingTests
{
    private const string Id = "flight";

    private static readonly PegasusNames Proven = PegasusNames.Shipped with
    {
        Controls =
        [
            new(PegasusControl.Refresh, "Refresh", true), new(PegasusControl.Start, "Start", true),
            new(PegasusControl.CompleteFlight, "Complete Flight", true), new(PegasusControl.Submit, "Submit", true),
            new(PegasusControl.Continue, "Continue", true), new(PegasusControl.Next, "Next", true),
        ],
    };

    private static readonly PegasusNames Unknown = PegasusNames.Shipped with
    {
        Controls =
        [
            new(PegasusControl.Refresh, null, false, PegasusFind.OnlyButtonIn), new(PegasusControl.Start, null, false),
            new(PegasusControl.CompleteFlight, "Complete Flight", true), new(PegasusControl.Submit, "Submit", true),
            new(PegasusControl.Continue, null, false), new(PegasusControl.Next, null, false),
        ],
    };

    /// <summary>One flight's sequence driven by hand, a second a turn.</summary>
    private sealed class Run
    {
        private readonly HashSet<TrackerStep> _pressed = [];
        public readonly TrackerHandling Handling;
        public TrackerFacts Facts;
        public double Now;
        /// <summary>False leaves a press out, unanswered.</summary>
        public bool Answers = true;
        public TrackerFacts Seen => Facts with { LogAtLook = Facts.Log };
        public readonly List<TrackerStep> Presses = [];
        /// <summary>The steps the hidden window was asked back for.</summary>
        public readonly List<TrackerStep> Shown = [];

        public Run(TrackerFacts facts, PegasusNames? names = null)
        {
            Facts = facts;
            Handling = new(Id, "Pegasus", (names ?? Proven).Steps(), _pressed.Contains);
        }

        public TrackerStep? Turn(PegasusLook? look, double seconds = 1)
        {
            Now += seconds;
            var at = TimeSpan.FromSeconds(Now);
            var given = Handling.Step(Facts with { Look = look?.Told(), LogAtLook = Facts.Log }, at);
            Why = Handling.Why ?? Why;
            if (Handling.Shows is { } shows) Shown.Add(shows);
            if (given is not { } press) return null;
            Presses.Add(press.Step);
            _pressed.Add(press.Step);
            if (Answers) Handling.Answered(press.Step, new(PressResult.Pressed), at);
            return press.Step;
        }

        public void Turns(PegasusLook? look, int count)
        {
            for (var i = 0; i < count; i++) Turn(look);
        }

        /// <summary>What the first open ask says instead of its own words.</summary>
        public string? Line => (Handling.Words.Complete ?? Handling.Words.Refresh ?? Handling.Words.Start)?.Line;
        /// <summary>The last reason given for the log.</summary>
        public string? Why { get; private set; }

        /// <summary>Looks until <paramref name="step"/> is pressed, at most <paramref name="max"/> turns.</summary>
        public bool Until(TrackerStep step, PegasusLook look, int max = 15)
        {
            for (var i = 0; i < max && !Presses.Contains(step); i++) Turn(look);
            return Presses.Contains(step);
        }

        /// <summary>Refresh and Next pressed, the booking page next.</summary>
        public void ToTheBookingPage()
        {
            Assert.True(Until(TrackerStep.Refresh, Empty));
            Assert.True(Until(TrackerStep.Next, Pilot()));
        }
    }

    private static readonly TrackerLogFacts Log = new(true, false, 0, 0, 0);

    private static TrackerFacts Prepare => new(
        Submits: false, Booked: true, Running: true, SimRunning: true, SimGone: false, Unmoved: true, OnStand: false,
        AtOrigin: true, AtDestination: false, OnGround: true, StoodStill: true, EnginesOff: true, BrakeSet: true,
        Log, ScreenSeen: true, Look: null, LogAtLook: null)
    { RefreshAsk = true, StartAsk = true, CompleteAsk = false };

    private static TrackerFacts Stand => Prepare with
    {
        Unmoved = false, OnStand = true, AtOrigin = false, AtDestination = true, Log = Log with { Completed = true },
        RefreshAsk = false, StartAsk = false, CompleteAsk = true, EndedAsPlanned = true,
    };

    // The reasons for the log.
    private const string NotAsKnown = "page not known";
    private const string Asks = "question or second window";
    private const string NotTold = "wayPoint doesn't know if the booking is this flight's";
    private const string Brake = "parking brake not seen set";
    private const string Sim = "wayPoint doesn't know the sim's state, or it doesn't allow a press";
    private const string NotCompleted = "the log doesn't say completed";
    private const string EndedElsewhere = "the flight did not end at its planned airport";
    private const string EndUnknown = "wayPoint doesn't know where the flight ended";

    // What the pilot reads.
    private const string PressContinue = "wayPoint needs you: press Continue in Pegasus.";
    private const string PressRefresh = "wayPoint needs you: press refresh in Pegasus.";
    private const string PressNext = "wayPoint needs you: press Next, then Start Flight in Pegasus.";
    private const string PressStart = "wayPoint needs you: press Start Flight in Pegasus.";
    private const string Click = "wayPoint needs you: open this flight's booking in Pegasus.";
    private const string PressComplete = "wayPoint needs you: press Complete Flight, then Submit in Pegasus.";
    private const string PressSubmit = "wayPoint needs you: press Submit in Pegasus.";
    private const string LandedElsewhere = "This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.";
    private const string EndNotTold = "Not known if you landed at your planned airport, so wayPoint sends no report. Finish it in Pegasus yourself.";
    private const string NoTracking = "wayPoint pressed Start Flight but sees no tracking. Look in Pegasus first.";
    private const string MayBeStarted = "The flight may already be started. Look in Pegasus first.";
    private const string MayBeCompleted = "The flight may already be completed in Pegasus. Look there before you press anything.";
    private const string CompletePressed = "wayPoint pressed Complete Flight in Pegasus. Look there before you press anything.";
    private const string MayBeSent = "Your report may already be sent. Look in Pegasus before you press anything.";
    private const string UnknownBooking = "wayPoint doesn't know this page of Pegasus. Press Start Flight there.";
    private const string Hidden = "Pegasus is running, but its window is hidden. Once it is open, wayPoint goes on by itself.";
    private const string RefreshOut = "wayPoint pressed refresh. Waiting for your booking to show.";

    [Fact]
    public void Unproven_names_are_never_pressed()
    {
        var run = new Run(Prepare with { StartAsk = false }, Unknown);
        run.Turns(Empty, 3);
        Assert.Empty(run.Presses);
        Assert.Equal(PressRefresh, run.Handling.Words.Refresh!.Line);
        // The window is still read while the ask is open: the pilot's own refresh shows the booking.
        Assert.True(run.Handling.Wants(run.Facts, TimeSpan.FromSeconds(100)));
        run.Facts = run.Facts with { RefreshAsk = false, StartAsk = true };
        run.Turns(Booking, 3);
        Assert.Empty(run.Presses);
        Assert.Equal(PressStart, run.Handling.Words.Start!.Line);

        // Continue and Next are told when the step before them is not in the way.
        PegasusNames Without(PegasusControl control, string name) =>
            Proven with { Controls = [.. Proven.Controls.Where(c => c.Control != control), new(control, name, false)] };
        var cont = new Run(Prepare with { StartAsk = false }, Without(PegasusControl.Continue, "Continue"));
        cont.Turns(Notice, 3);
        Assert.Empty(cont.Presses);
        Assert.Equal(PressContinue, cont.Line);
        var next = new Run(Prepare with { RefreshAsk = false }, Without(PegasusControl.Next, "Next"));
        next.Turns(Pilot(), 15);
        Assert.Empty(next.Presses);
        Assert.Equal(PressNext, next.Line);
    }

    [Fact]
    public void ControlOf_maps_every_step_and_never_falls_back_to_Submit()
    {
        // Forward has no control of its own: it takes the one forward button of the page seen.
        var controls = Enum.GetValues<TrackerStep>().Where(s => s != TrackerStep.Forward).Select(s => PegasusShapes.ControlOf(s, Completed)).ToList();
        Assert.Equal(controls.Count, controls.Distinct().Count());
        Assert.Equal(PegasusControl.Continue, PegasusShapes.ControlOf(TrackerStep.Continue, Completed));
        Assert.Equal(PegasusControl.Next, PegasusShapes.ControlOf(TrackerStep.Next, Completed));
        Assert.Null(PegasusShapes.ControlOf(TrackerStep.Forward, Completed));
        Assert.Null(PegasusShapes.ControlOf((TrackerStep)99, Completed));
    }

    [Fact]
    public void A_null_name_marked_proven_is_still_not_proven() =>
        Assert.False(new PegasusNames([new(PegasusControl.Refresh, null, true)], "Cancel", "a", "b").Proven(PegasusControl.Refresh));

    [Fact]
    public void With_shipped_names_continue_refresh_next_and_start_are_each_counted_down_and_pressed_once()
    {
        var run = new Run(Prepare);
        var round = 0;
        foreach (var (step, look, said) in new[]
        {
            (TrackerStep.Continue, Notice, "wayPoint pressed Continue. Waiting for Pegasus's main page."), (TrackerStep.Refresh, Empty, RefreshOut),
            (TrackerStep.Next, Pilot(), "wayPoint pressed Next. Waiting for the booking page."),
            (TrackerStep.Start, Booking, "wayPoint pressed Start Flight. Waiting for Pegasus to start tracking."),
        })
        {
            run.Turn(look);
            Assert.Equal((step.ToString().ToLowerInvariant(), ++round, 10),
                (run.Handling.View!.Step, run.Handling.View.Round, run.Handling.View.SecondsLeft));
            run.Turns(look, 9);
            Assert.DoesNotContain(step, run.Presses);
            run.Turn(look);
            Assert.Equal(step, run.Presses[^1]);
            Assert.Null(run.Handling.View);
            Assert.Equal((said, true), (run.Line, (run.Handling.Words.Refresh ?? run.Handling.Words.Start)!.Works));
        }
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Presses);
        Assert.True(run.Handling.BookingShows);
        run.Facts = run.Facts with { Log = Log with { Tracked = 1 } };
        run.Turns(Booking, 3);
        Assert.Equal(4, run.Presses.Count);
        Assert.Null(run.Line);
    }

    [Fact]
    public void Without_the_notice_continue_is_never_pressed()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        Assert.True(run.Until(TrackerStep.Start, Booking));
        Assert.DoesNotContain(TrackerStep.Continue, run.Presses);
    }

    [Fact]
    public void A_notice_after_continue_was_used_is_the_pilots_and_the_chain_goes_on()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(TrackerStep.Continue, Notice));
        run.Turns(Empty, 2);
        run.Turns(Notice, 2);
        Assert.Equal(PressContinue, run.Line);
        Assert.Equal([TrackerStep.Continue], run.Presses);
        run.Turns(Notice, 30);
        Assert.Single(run.Presses);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh], run.Presses);
    }

    [Fact]
    public void A_notice_that_stays_after_continue_is_the_pilots()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(TrackerStep.Continue, Notice));
        run.Turns(Notice, 35);
        Assert.Equal(PressContinue, run.Line);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void No_FlightView_within_20_s_after_refresh_stops_refresh()
    {
        var run = new Run(Prepare with { StartAsk = false });
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turns(Empty, 18);
        Assert.Equal(RefreshOut, run.Line);
        run.Turns(Empty, 3);
        Assert.Equal(PressRefresh, run.Line);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void A_booking_listed_already_gets_one_refresh_and_the_chain_goes_on()
    {
        var run = new Run(Prepare);
        run.Turn(Card());
        Assert.Equal(("refresh", 10), (run.Handling.View!.Step, run.Handling.View.SecondsLeft));
        Assert.True(run.Until(TrackerStep.Refresh, Card()));
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
        Assert.True(run.Until(TrackerStep.Start, Booking));
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Presses);
    }

    [Fact]
    public void A_listed_booking_that_stays_shut_is_the_pilots_to_click_and_the_chain_goes_on()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(TrackerStep.Refresh, Card()));
        run.Turns(Card(), 25);
        Assert.Equal(Click, run.Handling.Words.Refresh!.Line);
        run.Turns(Card(), 30);
        Assert.Single(run.Presses);
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
        Assert.True(run.Until(TrackerStep.Start, Booking));
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Presses);
    }

    [Theory]
    [InlineData(FlightMatch.Unknown)]
    [InlineData(FlightMatch.Differs)]
    public void A_listed_booking_that_is_not_known_as_this_flights_is_left_alone(FlightMatch listed)
    {
        var run = new Run(Prepare);
        run.Turns(Card(listed), 20);
        Assert.Empty(run.Presses);
        Assert.Equal(NotTold, run.Why);
        run.Turns(Card(listed), 20);
        Assert.Equal(Click, run.Line);
        // The pilot clicked it.
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
    }

    [Fact]
    public void A_flight_view_without_this_flights_line_ends_refresh_at_20_s()
    {
        var run = new Run(Prepare with { StartAsk = false });
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        var unknown = Pilot(FlightMatch.Unknown);
        run.Turns(unknown, 18);
        Assert.Equal(RefreshOut, run.Line);
        run.Turns(unknown, 3);
        Assert.Equal(PressNext, run.Line);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void A_flight_view_seen_before_its_user_line_does_not_stop_next_while_refresh_waits()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turns(Pilot(FlightMatch.Unknown), 3);
        Assert.DoesNotContain(TrackerStep.Next, run.Presses);
        Assert.Equal(RefreshOut, run.Line);
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
    }

    private const string Other = "Pegasus has another flight loaded, not this one. wayPoint presses nothing there.";
    private const string Load = Other + " Load this flight in Pegasus.";
    private const string Differs = Other + " Load this flight in Pegasus: wayPoint goes on by itself.";

    /// <summary>What the next step says is what happens: with "goes on by itself" wayPoint presses once this flight shows, without it the pilot does.</summary>
    [Theory]
    [InlineData("untouched", Differs)]
    [InlineData("refreshed", Differs)]
    [InlineData("next pressed", Load)]
    [InlineData("booking page seen", Load)]
    [InlineData("left to the pilot", Load)]
    [InlineData("buttons not known", Load)]
    [InlineData("start pressed", Other)]
    public void B5_R1_Goes_on_by_itself_is_said_only_where_it_does(string before, string line)
    {
        var run = new Run(Prepare, before == "buttons not known" ? Unknown : null);
        if (before is "refreshed" or "next pressed" or "start pressed") Assert.True(run.Until(TrackerStep.Refresh, Empty));
        if (before is "next pressed" or "start pressed") Assert.True(run.Until(TrackerStep.Next, Pilot()));
        if (before == "start pressed") Assert.True(run.Until(TrackerStep.Start, Booking));
        if (before == "left to the pilot")
        {
            run.Turns(Notice, 3);
            Assert.True(run.Handling.Leave(run.Handling.View!.Round));
        }
        run.Turns(before == "booking page seen" ? Start(line: FlightMatch.Differs) : Pilot(FlightMatch.Differs), 3);
        Assert.Equal(line, run.Line);
        var pressed = run.Presses.Count;
        run.Turns(Pilot(), 15);
        Assert.Equal(line == Differs ? [TrackerStep.Next] : [], run.Presses.Skip(pressed));
        if (line == Differs) Assert.True(run.Until(TrackerStep.Start, Booking));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_user_line_that_differs_stops_every_prepare_step_until_this_flight_shows(bool afterTheRefresh)
    {
        var run = new Run(Prepare);
        if (afterTheRefresh) Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turns(Pilot(FlightMatch.Differs), 15);
        Assert.Equal(afterTheRefresh ? [TrackerStep.Refresh] : [], run.Presses);
        Assert.Equal(Differs, run.Line);
        run.Facts = run.Facts with { RefreshAsk = false };
        run.Turns(Pilot(FlightMatch.Differs), 3);
        Assert.Equal(Differs, run.Handling.Words.Start!.Line);
        // Not final: this flight's line again, and what was stopped without a press goes on.
        run.Turns(Pilot(), 20);
        Assert.Equal(afterTheRefresh ? [TrackerStep.Refresh, TrackerStep.Next] : [TrackerStep.Next], run.Presses);
    }

    [Fact]
    public void A_select_page_with_the_refresh_ask_closed_is_waited_on_and_never_stopped()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Empty, 40);
        Assert.Empty(run.Presses);
        Assert.Equal(PressRefresh, run.Line);
        // The pilot's own refresh shows the booking.
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
    }

    [Theory]
    [InlineData(FlightMatch.Differs, Load)]
    [InlineData(FlightMatch.Unknown, PressStart)]
    public void Booking_fields_that_differ_end_start_and_ones_that_cant_be_told_are_waited_for(FlightMatch fields, string line)
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Start(fields: fields), 35);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        Assert.Equal(line, run.Line);
        // Neither is final: this flight's booking page, and Start is pressed after its whole countdown.
        Assert.True(run.Until(TrackerStep.Start, Booking));
    }

    [Fact]
    public void A_user_line_that_cant_be_told_is_waited_for()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Pilot(FlightMatch.Unknown), 40);
        Assert.Empty(run.Presses);
        Assert.Equal((PressNext, NotTold), (run.Line, run.Why));
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
    }

    [Fact]
    public void Start_flight_disabled_is_waited_for_however_long()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        var waits = new TrackerOwnWords("wayPoint starts the flight in Pegasus", "Waiting for Pegasus to find the sim. Then wayPoint starts the flight in Pegasus.", LeftTo.WayPoint);
        run.Turns(Start(start: ControlState.Disabled), 5);
        Assert.Equal(waits with { Works = true }, run.Handling.Words.Start);
        // After 30 s it is the pilot's to look at, and the words stay.
        run.Turns(Start(start: ControlState.Disabled), 100);
        Assert.Equal((waits, "Pegasus hasn't found the sim"), (run.Handling.Words.Start, run.Why));
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        Assert.True(run.Until(TrackerStep.Start, Booking));
    }

    [Fact]
    public void Start_waits_for_ReadyToStart_and_a_countdown_is_stopped_when_it_fails()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Facts = Prepare with { StoodStill = false };
        run.Turns(Booking, 30);
        Assert.Null(run.Handling.View);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        run.Facts = Prepare;
        run.Turns(Booking, 4);
        Assert.NotNull(run.Handling.View);
        run.Facts = Prepare with { StoodStill = false };
        run.Turn(Booking);
        Assert.Null(run.Handling.View);
        Assert.Equal((PressStart, Sim), (run.Line, run.Why));
    }

    [Fact]
    public void An_unknown_page_is_waited_out_and_so_is_a_transition_after_a_press()
    {
        var other = Look(view: PegasusView.Other, cancels: 1);
        var unknown = new Run(Prepare);
        unknown.Turns(other, 30);
        Assert.Equal((new TrackerOwnWords("wayPoint refreshes Pegasus", "", LeftTo.WayPoint) { Works = true }, NotAsKnown),
            (unknown.Handling.Words.Refresh, unknown.Why));
        unknown.Turns(other, 10);
        Assert.Equal(new TrackerOwnWords(null, "wayPoint needs you: refresh Pegasus so your booking shows.", LeftTo.Pilot), unknown.Handling.Words.Refresh);
        // The ask behind it doesn't repeat it, and promises nothing without the pilot.
        Assert.Equal(new TrackerOwnWords("wayPoint starts the flight in Pegasus", "wayPoint starts the flight in Pegasus once your booking shows there.", LeftTo.WayPoint),
            unknown.Handling.Words.Start);
        unknown.Turn(Empty);
        Assert.Equal(("refresh", ""), (unknown.Handling.View!.Step, unknown.Line));
        unknown.ToTheBookingPage();
        Assert.True(unknown.Until(TrackerStep.Start, Booking));
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], unknown.Presses);

        var waits = new Run(Prepare with { StartAsk = false });
        Assert.True(waits.Until(TrackerStep.Refresh, Empty));
        waits.Turns(other, 10);
        Assert.Equal(RefreshOut, waits.Line);
        waits.Turns(Pilot(), 2);
        Assert.Null(waits.Line);
        Assert.True(waits.Handling.BookingShows);
    }

    [Fact]
    public void A_matching_booking_already_loaded_closes_refresh_without_a_press()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Pilot(), 3);
        Assert.True(run.Handling.BookingShows);
        Assert.DoesNotContain(TrackerStep.Refresh, run.Presses);
        var never = new Run(Prepare);
        never.Turns(Pilot(), 3);
        Assert.True(never.Handling.BookingShows);
        Assert.Empty(never.Presses);
    }

    [Fact]
    public void The_pilot_pressing_next_during_its_countdown_finishes_next()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Pilot(), 4);
        Assert.Equal("next", run.Handling.View!.Step);
        run.Turns(Booking, 2);
        Assert.Equal("start", run.Handling.View!.Step);
        Assert.Empty(run.Presses);
    }

    [Theory]
    [InlineData(TrackerStep.Continue, 0)]
    [InlineData(TrackerStep.Refresh, 1)]
    [InlineData(TrackerStep.Next, 2)]
    [InlineData(TrackerStep.Start, 3)]
    public void Leave_it_to_me_works_for_every_step(TrackerStep step, int index)
    {
        var run = new Run(Prepare);
        var pages = new[] { Notice, Empty, Pilot(), Booking };
        for (var i = 0; i < index; i++) Assert.True(run.Until(new[] { TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next }[i], pages[i]));
        run.Turns(pages[index], 3);
        var view = run.Handling.View!;
        Assert.Equal(step.ToString().ToLowerInvariant(), view.Step);
        Assert.True(run.Handling.Leave(view.Round));
        run.Turns(pages[index], 20);
        Assert.DoesNotContain(step, run.Presses);
        Assert.Equal(new[] { PressContinue, PressRefresh, PressNext, PressStart }[index], run.Line);
        // It ends wayPoint's part for the flight: no later page is pressed either, and the words name its button.
        foreach (var (page, line) in new[] { (Notice, PressContinue), (Empty, PressRefresh), (Pilot(), PressNext), (Booking, PressStart) }.Skip(index))
        {
            run.Turns(page, 20);
            Assert.Equal((index, line), (run.Presses.Count, run.Line));
        }
        // Nothing left counts as a press that may be made.
        run.Facts = Prepare with { Unmoved = false };
        run.Turn(Booking);
        Assert.Null(run.Line);
    }

    [Fact]
    public void A_tray_only_pegasus_presses_nothing_for_the_notice_either()
    {
        var run = new Run(Prepare);
        run.Turns(new(WindowReach.TrayOnly), 60);
        Assert.Empty(run.Presses);
    }

    [Fact]
    public void A_refused_start_and_a_start_without_tracking_stop()
    {
        var failed = new Run(Prepare);
        failed.ToTheBookingPage();
        Assert.True(failed.Until(TrackerStep.Start, Booking));
        failed.Turns(Booking, 2);
        failed.Facts = failed.Facts with { Log = Log with { StartsFailed = 1 } };
        failed.Turns(Booking, 2);
        Assert.Equal(NoTracking, failed.Line);

        var silent = new Run(Prepare);
        silent.ToTheBookingPage();
        Assert.True(silent.Until(TrackerStep.Start, Booking));
        silent.Turns(Booking, 70);
        Assert.Equal(NoTracking, silent.Line);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], silent.Presses);
    }

    private static PegasusLook Loading => Look(view: PegasusView.Other);
    /// <summary>The notice as the beta shows it: a named button more, and the unnamed ones of its links.</summary>
    private static PegasusLook Beta => Look(cont: ControlState.Enabled, view: PegasusView.Notice, loggedOut: true, other: 1, unnamed: 9);

    [Fact]
    public void Loading_pages_between_the_known_ones_cost_nothing_and_each_button_is_pressed_once()
    {
        var run = new Run(Prepare);
        run.Turns(Loading, 12);
        Assert.True(run.Until(TrackerStep.Continue, Beta));
        run.Turns(Loading, 5);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turns(Loading, 5);
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
        Assert.True(run.Until(TrackerStep.Start, Booking));
        run.Turns(Booking, 20);
        Assert.Equal([TrackerStep.Continue, TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Presses);
    }

    [Theory]
    [InlineData("question")]
    [InlineData("loading")]
    [InlineData("otherWindow")]
    [InlineData("unread")]
    public void A_countdown_cut_by_another_page_starts_again_in_full(string what)
    {
        foreach (var (step, page) in new[] { (TrackerStep.Continue, Beta), (TrackerStep.Next, Pilot()) })
        {
            var run = new Run(Prepare);
            run.Turns(page, 8);
            run.Turn(what switch
            {
                "question" => (page with { Question = true }), "loading" => Loading, "otherWindow" => page with { Window = "w2" },
                _ => new(WindowReach.CantRead),
            });
            Assert.Null(run.Handling.View);
            run.Turn(page);
            Assert.Equal((step.ToString().ToLowerInvariant(), 10), (run.Handling.View!.Step, run.Handling.View.SecondsLeft));
            run.Turns(page, 9);
            Assert.Empty(run.Presses);
            Assert.True(run.Until(step, page, 2));
        }
    }

    [Fact]
    public void A_pilot_who_is_ahead_is_followed()
    {
        // The pilot presses Continue in Pegasus himself, in the middle of wayPoint's countdown to it.
        var ahead = new Run(Prepare);
        ahead.Turns(Beta, 5);
        Assert.Equal("continue", ahead.Handling.View!.Step);
        ahead.ToTheBookingPage();
        Assert.True(ahead.Until(TrackerStep.Start, Booking));
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], ahead.Presses);

        // The pilot's own refresh, in the middle of wayPoint's countdown to it.
        var own = new Run(Prepare);
        own.Turns(Empty, 4);
        Assert.True(own.Until(TrackerStep.Next, Pilot()));
        Assert.True(own.Until(TrackerStep.Start, Booking));
        Assert.Equal([TrackerStep.Next, TrackerStep.Start], own.Presses);
    }

    [Theory]
    [InlineData("pressed", NoTracking)]
    [InlineData("cantTell", MayBeStarted)]
    [InlineData("unanswered", MayBeStarted)]
    [InlineData("restart", MayBeStarted)]
    [InlineData("notPressed", null)]
    public void A_flight_that_moved_after_the_start_without_tracking_says_look_first(string how, string? line)
    {
        var moved = Prepare with { Unmoved = false, RefreshAsk = false, EnginesOff = false };
        TrackerOwnWords? Said()
        {
            if (how == "restart")
            {
                // Nothing was looked at before it moved, and no look is due now.
                var handling = new TrackerHandling(Id, "Pegasus", Proven.Steps(), step => step == TrackerStep.Start);
                Assert.False(handling.Wants(moved, TimeSpan.FromSeconds(1)));
                Assert.Null(handling.Words.Refresh);
                return handling.Words.Start;
            }
            var run = Out(TrackerStep.Start);
            if (how != "unanswered")
                Answer(run, TrackerStep.Start, how switch { "pressed" => PressResult.Pressed, "cantTell" => PressResult.CantTell, _ => PressResult.NotPressed });
            run.Facts = moved;
            run.Turns(Booking, 2);
            var early = run.Handling.Words.Start;
            run.Turns(Booking, 70);
            Assert.Equal(early, run.Handling.Words.Start);
            return early;
        }
        Assert.Equal(line is null ? null : new TrackerOwnWords(null, line, LeftTo.Pilot) { LookFirst = true }, Said());
    }

    [Theory]
    [InlineData("question")]
    [InlineData("fields")]
    [InlineData("otherPage")]
    public void A_disabled_start_is_waited_for_only_on_this_flights_booking_page(string what)
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        var disabled = Start(start: ControlState.Disabled);
        run.Turns(what switch
        {
            "question" => (disabled with { Question = true }), "fields" => Start(fields: FlightMatch.Unknown, start: ControlState.Disabled),
            _ => (disabled with { View = PegasusView.Other }),
        }, 65);
        Assert.Equal(what == "fields" ? PressStart : what == "question" ? UnknownBooking : "wayPoint needs you: start the flight in Pegasus.", run.Line);
        Assert.False(run.Handling.Words.Start!.Works);
    }

    [Fact]
    public void A_page_that_comes_and_goes_is_the_pilots_after_30_s()
    {
        var run = new Run(Prepare);
        for (var i = 0; i < 6; i++)
        {
            run.Turns(Loading, 1);
            run.Turns(Empty, 6);
            // While it counts there is nothing to press.
            Assert.True(run.Handling.Words.Refresh!.Works);
        }
        run.Turn(Loading);
        Assert.Empty(run.Presses);
        Assert.Equal("wayPoint needs you: refresh Pegasus so your booking shows.", run.Line);
        // A press that goes out begins the wait anew.
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
        run.Turns(Loading, 10);
        Assert.Equal("wayPoint pressed Next. Waiting for the booking page.", run.Line);
    }

    [Fact]
    public void Another_flight_during_a_countdown_presses_nothing_and_this_flight_counts_again_in_full()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Booking, 6);
        Assert.Equal("start", run.Handling.View?.Step);
        run.Turn(Start(line: FlightMatch.Differs));
        Assert.Null(run.Handling.View);
        Assert.Equal(Load, run.Line);
        // Not a second sooner than a whole countdown.
        run.Turns(Booking, 10);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        run.Turn(Start(line: FlightMatch.Differs));
        run.Turns(Booking, 10);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        Assert.True(run.Until(TrackerStep.Start, Booking));
        Assert.Single(run.Presses, TrackerStep.Start);
    }

    [Fact]
    public void A_start_made_before_another_flight_showed_never_comes_again()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        Assert.True(run.Until(TrackerStep.Start, Booking));
        run.Turns(Start(line: FlightMatch.Differs), 3);
        run.Turns(Booking, 120);
        Assert.Single(run.Presses, TrackerStep.Start);
        Assert.Equal(new TrackerOwnWords(null, NoTracking, LeftTo.Pilot) { LookFirst = true }, run.Handling.Words.Start);
    }

    [Fact]
    public void A_start_out_when_another_flight_shows_never_comes_again()
    {
        var run = new Run(Prepare) { Answers = false };
        run.ToTheBookingPage();
        Assert.True(run.Until(TrackerStep.Start, Booking));
        run.Turn(Start(line: FlightMatch.Differs));
        run.Handling.Answered(TrackerStep.Start, new(PressResult.CantTell), TimeSpan.FromSeconds(run.Now));
        run.Answers = true;
        run.Turns(Booking, 120);
        Assert.Single(run.Presses, TrackerStep.Start);
    }

    [Fact]
    public void Bookings_that_cant_be_told_ask_for_this_flights_and_no_card_is_clicked()
    {
        var run = new Run(Prepare);
        run.Turns(Card(FlightMatch.Unknown), 40);
        Assert.Empty(run.Presses);
        Assert.Equal((Click, NotTold), (run.Line, run.Why));
    }

    [Theory]
    [InlineData(PegasusView.Pilot, "wayPoint doesn't know this page of Pegasus. Press Next, then Start Flight there.")]
    [InlineData(PegasusView.Booking, "wayPoint doesn't know this page of Pegasus. Press Start Flight there.")]
    public void A_flight_view_not_known_says_so_and_never_asks_for_a_refresh(PegasusView view, string line)
    {
        var run = new Run(Prepare);
        var unknown = (view == PegasusView.Pilot ? Pilot() : Start()) with { OtherButtons = 1 };
        List<string?> said = [];
        for (var i = 0; i < 40; i++)
        {
            run.Turn(unknown);
            said.Add(run.Handling.Words.Refresh?.Line);
            said.Add(run.Handling.Words.Start?.Line);
        }
        Assert.Empty(run.Presses);
        Assert.Equal(line, run.Line);
        Assert.DoesNotContain(said, l => l?.Contains("so your booking shows", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void After_a_made_start_the_look_first_words_win_over_an_unknown_page()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        Assert.True(run.Until(TrackerStep.Start, Booking));
        run.Turns((Pilot() with { OtherButtons = 1 }), 90);
        Assert.Single(run.Presses, TrackerStep.Start);
        Assert.Equal(new TrackerOwnWords(null, NoTracking, LeftTo.Pilot) { LookFirst = true }, run.Handling.Words.Start);
    }

    [Fact]
    public void Another_flights_booking_is_said_also_once_every_step_is_over()
    {
        foreach (var other in new[] { Pilot(FlightMatch.Differs), Start(fields: FlightMatch.Differs) })
        {
            var run = new Run(Prepare);
            run.Turns(Notice, 3);
            Assert.True(run.Handling.Leave(run.Handling.View!.Round));
            run.Turn(other);
            var said = new TrackerOwnWords(null, Load, LeftTo.Pilot) { LookFirst = true };
            Assert.Equal((other.UserLine == FlightMatch.Same ? null : said, said), (run.Handling.Words.Refresh, run.Handling.Words.Start));
            run.Turn(Empty);
            Assert.Equal(PressRefresh, run.Line);
        }
    }

    [Fact]
    public void An_ask_that_comes_later_has_the_whole_wait()
    {
        var run = new Run(Prepare with { StartAsk = false });
        run.Turns(Loading, 25);
        // The refresh ask is answered: nothing is left until the start ask comes.
        Assert.False(run.Handling.Wants(Prepare with { RefreshAsk = false, StartAsk = false }, TimeSpan.FromSeconds(run.Now += 20)));
        run.Facts = Prepare with { RefreshAsk = false };
        run.Turns(Loading, 25);
        Assert.StartsWith("wayPoint starts the flight in Pegasus", run.Line);
        run.Turns(Loading, 10);
        Assert.Equal("wayPoint needs you: start the flight in Pegasus.", run.Line);
        // Also where the turns go on, with the step of the ask ended.
        var ended = new Run(Prepare with { StartAsk = false });
        ended.Turns(Loading, 25);
        ended.Handling.Stop(TrackerStep.Continue);
        ended.Handling.Stop(TrackerStep.Refresh);
        ended.Turns(Loading, 20);
        ended.Facts = Prepare with { RefreshAsk = false };
        ended.Turns(Loading, 25);
        Assert.StartsWith("wayPoint starts the flight in Pegasus", ended.Line);
    }

    [Theory]
    [InlineData("left")]
    [InlineData("waiting")]
    public void A_summary_the_pilot_opened_asks_for_submit(string how)
    {
        var run = new Run(Stand);
        if (how == "left")
        {
            run.Turns(Completed, 3);
            Assert.True(run.Handling.Leave(1));
            Assert.Equal(PressComplete, run.Line);
            // It is looked at still, though not every second.
            Assert.False(run.Handling.Wants(Stand, TimeSpan.FromSeconds(run.Now)) && run.Handling.Wants(Stand, TimeSpan.FromSeconds(run.Now + 1)));
            Assert.True(run.Handling.Wants(Stand, TimeSpan.FromSeconds(run.Now += 6)));
        }
        run.Turns(Summary, 3);
        Assert.Equal((PressSubmit, 0), (run.Line, run.Presses.Count));
    }

    [Fact]
    public void Held_on_the_page_that_shows_is_said_while_start_is_over()
    {
        var run = new Run(Prepare with { RefreshAsk = false, ScreenSeen = false });
        run.Handling.Stop(TrackerStep.Start);
        run.Turns(Pilot(), 3);
        Assert.Equal(new TrackerOwnWords(null, "wayPoint needs you: open wayPoint, or press Next in Pegasus yourself.", LeftTo.Pilot), run.Handling.Words.Start);
    }

    [Fact]
    public void A_sign_in_is_asked_for_only_once_it_stays()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        var signIn = Look(view: PegasusView.Other, loggedOut: true);
        run.Turns(signIn, 30);
        Assert.Equal("wayPoint starts the flight in Pegasus once your booking shows there.", run.Line);
        run.Turns(signIn, 5);
        Assert.Equal("wayPoint needs you: sign in to Pegasus (this signs out your other PCs).", run.Line);
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
    }

    [Fact]
    public void Complete_is_pressed_after_ten_seconds_on_screen()
    {
        var run = new Run(Stand);
        run.Turn(Completed);
        Assert.Equal(("complete", 1, 10), (run.Handling.View!.Step, run.Handling.View.Round, run.Handling.View.SecondsLeft));
        run.Turns(Completed, 9);
        Assert.Empty(run.Presses);
        run.Turn(Completed);
        Assert.Equal([TrackerStep.Complete], run.Presses);
        Assert.Null(run.Handling.View);
        run.Turns(Completed, 9);
        Assert.Single(run.Presses);
        run.Turns(Completed, 3);
        Assert.Equal((CompletePressed, "no summary after Complete Flight"), (run.Line, run.Why));
    }

    [Fact]
    public void A_long_sleep_does_not_skip_the_countdown()
    {
        var run = new Run(Stand);
        run.Turn(Completed);
        run.Turn(Completed, 3600);
        Assert.Empty(run.Presses);
        Assert.Equal(8, run.Handling.View!.SecondsLeft);
    }

    [Fact]
    public void An_unwatched_screen_holds_the_countdown_which_then_starts_again()
    {
        var run = new Run(Stand with { ScreenSeen = false });
        run.Turns(Completed, 15);
        Assert.Null(run.Handling.View);
        Assert.Equal("wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself.", run.Line);
        run.Facts = Stand;
        run.Turns(Completed, 5);
        run.Facts = Stand with { ScreenSeen = false };
        run.Turn(Completed);
        Assert.Null(run.Handling.View);
        run.Facts = Stand;
        run.Turn(Completed);
        Assert.Equal((10, 2), (run.Handling.View!.SecondsLeft, run.Handling.View.Round));
        Assert.Empty(run.Presses);
    }

    public static TheoryData<string> Guards => new(
        "simPaused", "simUnknown", "simGone", "moving", "movingUnknown", "airborne", "groundUnknown", "engine", "engineUnknown",
        "elsewhere", "whereUnknown", "endedElsewhere", "endUnknown", "brake", "logUnreadable", "notCompleted", "disabled", "missing", "two", "question",
        "unknownButton", "cantRead", "elevated", "otherPlace");

    private static (TrackerFacts, PegasusLook, string) Fault(string name) => name switch
    {
        "simPaused" => (Stand with { SimRunning = false }, Completed, Sim),
        "simUnknown" => (Stand with { SimRunning = null }, Completed, Sim),
        "simGone" => (Stand with { SimGone = true }, Completed, Sim),
        "moving" => (Stand with { StoodStill = false }, Completed, Sim),
        "movingUnknown" => (Stand with { StoodStill = null }, Completed, Sim),
        "airborne" => (Stand with { OnGround = false }, Completed, Sim),
        "groundUnknown" => (Stand with { OnGround = null }, Completed, Sim),
        "engine" => (Stand with { EnginesOff = false }, Completed, Sim),
        "engineUnknown" => (Stand with { EnginesOff = null }, Completed, Sim),
        "elsewhere" => (Stand with { AtDestination = false }, Completed, "not at the destination"),
        "whereUnknown" => (Stand with { AtDestination = null }, Completed, Sim),
        // The aircraft may stand at the destination all the same: loaded there since.
        "endedElsewhere" => (Stand with { EndedAsPlanned = false }, Completed, EndedElsewhere),
        "endUnknown" => (Stand with { EndedAsPlanned = null }, Completed, EndUnknown),
        "brake" => (Stand with { BrakeSet = null }, Completed, Brake),
        "logUnreadable" => (Stand with { Log = Stand.Log with { Readable = false } }, Completed, NotCompleted),
        "notCompleted" => (Stand with { Log = Stand.Log with { Completed = false } }, Completed, NotCompleted),
        "disabled" => (Stand, Look(complete: ControlState.Disabled, cancels: 1), "button disabled"),
        "missing" => (Stand, Look(cancels: 1), NotAsKnown),
        "two" => (Stand, Look(complete: ControlState.Several, cancels: 1), NotAsKnown),
        "question" => (Stand, Look(complete: ControlState.Enabled, cancels: 1, question: true), NotAsKnown),
        "unknownButton" => (Stand, Look(complete: ControlState.Enabled, cancels: 1, other: 1), NotAsKnown),
        "cantRead" => (Stand, new(WindowReach.CantRead), "the window was not read"),
        "elevated" => (Stand, new(WindowReach.Elevated), "Pegasus runs as administrator"),
        _ => (Stand, new(WindowReach.OtherPlace), "Pegasus runs from another folder"),
    };

    private static string Held(string name, string @else) => name switch { "endedElsewhere" => LandedElsewhere, "endUnknown" => EndNotTold, _ => @else };

    [Theory]
    [MemberData(nameof(Guards))]
    public void A_guard_that_fails_before_the_countdown_presses_nothing(string name)
    {
        var (facts, look, note) = Fault(name);
        var run = new Run(facts);
        run.Turns(look, 75);
        Assert.Empty(run.Presses);
        Assert.Equal((Held(name, PressComplete), note), (run.Line, run.Why));
        // Final: all being well later does not start it again.
        run.Facts = Stand;
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
    }

    [Theory]
    [MemberData(nameof(Guards))]
    public void A_guard_lost_in_mid_countdown_stops_for_good(string name)
    {
        var (facts, look, note) = Fault(name);
        var run = new Run(Stand);
        run.Turns(Completed, 5);
        (run.Facts, _) = (facts, 0);
        run.Turn(look);
        Assert.Equal((Held(name, PressComplete), note), (run.Line, run.Why));
        run.Facts = Stand;
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
    }

    [Theory]
    [InlineData("brake")]
    [InlineData("notCompleted")]
    [InlineData("disabled")]
    [InlineData("simPaused")]
    [InlineData("missing")]
    [InlineData("question")]
    public void What_is_only_not_yet_met_is_waited_for_from_the_stand(string name)
    {
        var (facts, look, _) = Fault(name);
        var run = new Run(facts);
        run.Turns(look, 30);
        Assert.Null(run.Line);
        run.Facts = Stand;
        run.Turns(Completed, 11);
        Assert.Equal([TrackerStep.Complete], run.Presses);
    }

    [Fact]
    public void A_changed_window_stops_the_countdown()
    {
        var run = new Run(Stand);
        run.Turns(Completed, 5);
        run.Turn(Look(complete: ControlState.Enabled, cancels: 1, window: "w2"));
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
        Assert.Equal((PressComplete, NotAsKnown), (run.Line, run.Why));
    }

    /// <summary>Complete pressed and its summary seen.</summary>
    private static Run Summarised(bool submits = true, int sentBefore = 0)
    {
        var run = new Run(Stand with { Submits = submits, Log = Stand.Log with { Sent = sentBefore } });
        run.Turns(Completed, 11);
        run.Turn(Summary);
        return run;
    }

    private static readonly PegasusLook Tray = new(WindowReach.TrayOnly);
    private static TrackerOwnWords Opens(string then) => new(null, $"Waiting for Pegasus's window to open. Then wayPoint {then}.", LeftTo.WayPoint) { Works = true };
    private static readonly TrackerOwnWords OpenIt = new("Report not sent yet", Hidden, LeftTo.Pilot) { Hidden = true };

    [Fact]
    public void On_stand_a_hidden_window_is_asked_back_once_for_each_press_and_each_is_counted_in_full_on_a_new_look()
    {
        var run = new Run(Stand with { MayShow = true, Submits = true });
        Assert.True(run.Handling.Wants(run.Facts, TimeSpan.FromSeconds(1)));
        run.Turn(Tray);
        Assert.Equal(Opens("completes the flight in Pegasus"), run.Handling.Words.Complete);
        // Due at once, not when the next look would have been.
        Assert.True(run.Handling.Wants(run.Facts, TimeSpan.FromSeconds(run.Now)));
        run.Turns(Completed, 10);
        Assert.Empty(run.Presses);
        run.Turn(Completed);
        run.Turns(Summary, 5);
        run.Turn(Tray);
        Assert.Equal([TrackerStep.Complete, TrackerStep.Submit], run.Shown);
        Assert.Equal(Opens("sends your report"), run.Handling.Words.Complete);
        run.Turns(Summary, 10);
        Assert.Equal([TrackerStep.Complete], run.Presses);
        run.Turn(Summary);
        Assert.Equal([TrackerStep.Complete, TrackerStep.Submit], run.Presses);
    }

    [Fact]
    public void Before_the_flight_it_is_asked_back_once_for_each_press_and_for_the_start_only_when_the_sim_is_ready()
    {
        var run = new Run(Prepare with { MayShow = true });
        run.Turn(Tray);
        Assert.Equal(Opens("refreshes Pegasus"), run.Handling.Words.Refresh);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turn(Pilot());
        run.Turn(Tray);
        Assert.True(run.Until(TrackerStep.Next, Pilot()));
        run.Turn(Booking);
        run.Facts = run.Facts with { SimRunning = false };
        run.Turns(Tray, 40);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next], run.Shown);
        Assert.Equal("Waiting for the sim to be unpaused. Then wayPoint starts the flight in Pegasus.", run.Line);
        run.Facts = run.Facts with { SimRunning = true };
        run.Turn(Tray);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next, TrackerStep.Start], run.Shown);
        Assert.True(run.Until(TrackerStep.Start, Booking));
        // It may be started: nothing brings the window up for it again.
        run.Turns(Tray, 90);
        Assert.Equal(3, run.Shown.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void A_window_that_stays_hidden_or_is_minimised_again_is_the_pilots_to_open_and_wayPoint_goes_on_then(int counted)
    {
        foreach (var (facts, step, page) in new[] { (Stand, TrackerStep.Complete, Completed), (Prepare, TrackerStep.Refresh, Empty) })
        {
            var run = new Run(facts with { MayShow = true });
            run.Turn(Tray);
            run.Turns(page, counted);
            run.Turns(Tray, 200);
            Assert.Equal([step], run.Shown);
            Assert.Empty(run.Presses);
            Assert.Equal(facts.OnStand ? OpenIt : OpenIt with { Title = null }, run.Handling.Words.Complete ?? run.Handling.Words.Refresh);
            run.Turns(page, 10);
            Assert.Empty(run.Presses);
            run.Turn(page);
            Assert.Equal([step], run.Presses);
        }
    }

    [Fact]
    public void A_window_brought_back_for_a_press_the_pilot_made_is_brought_back_for_the_next_ones_too()
    {
        var run = new Run(Prepare with { MayShow = true });
        run.Turn(Tray);
        run.Turn(Pilot());
        run.Turn(Booking);
        run.Facts = run.Facts with { SimRunning = false };
        run.Turn(Tray);
        Assert.Equal("Waiting for the sim to be unpaused. Then wayPoint starts the flight in Pegasus.", run.Line);
        run.Facts = run.Facts with { SimRunning = true };
        run.Turn(Tray);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Start], run.Shown);
        run.Facts = Stand with { MayShow = true, ScreenSeen = false };
        run.Turn(Tray);
        Assert.Equal("wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself.", run.Line);
        run.Facts = run.Facts with { ScreenSeen = true };
        run.Turns(Tray, 3);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Start, TrackerStep.Complete], run.Shown);
        Assert.Empty(run.Presses);
        Assert.True(run.Until(TrackerStep.Complete, Completed));
    }

    [Fact]
    public void A_refresh_that_ended_with_the_pilot_brings_no_window_back_for_Next()
    {
        var run = new Run(Prepare with { MayShow = true });
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
        run.Turns(Empty, 60);
        run.Turns(Tray, 3);
        Assert.Empty(run.Shown);
        Assert.Equal("Pegasus is running, but its window is hidden.", run.Line);
    }

    [Theory]
    [InlineData(59, true)]
    [InlineData(60, false)]
    public void After_a_hidden_window_the_summary_is_waited_for_and_nothing_is_pressed_on_another_page(int seconds, bool sends)
    {
        var run = Summarised();
        run.Facts = run.Facts with { MayShow = true };
        run.Turns(Tray, 200);
        Assert.Equal([TrackerStep.Submit], run.Shown);
        Assert.Equal(OpenIt, run.Handling.Words.Complete);
        run.Turn(new(WindowReach.CantRead));
        Assert.Equal(new TrackerOwnWords(null, "Waiting for Pegasus's report page. Then wayPoint sends your report.", LeftTo.WayPoint) { Works = true }, run.Handling.Words.Complete);
        run.Turns(Completed, seconds - 1);
        Assert.Equal([TrackerStep.Complete], run.Presses);
        if (!sends) Assert.Equal(("Report not confirmed", CompletePressed), (run.Handling.Words.Complete!.Title, run.Line));
        Assert.Equal(sends, run.Until(TrackerStep.Submit, Summary, 20));
    }

    [Fact]
    public void A_doubt_in_the_countdown_after_a_hidden_window_ends_it_at_once()
    {
        var run = Summarised();
        run.Facts = run.Facts with { MayShow = true };
        run.Turn(Tray);
        run.Turns(Summary, 3);
        run.Turn(Completed);
        Assert.Equal(CompletePressed, run.Line);
        Assert.False(run.Until(TrackerStep.Submit, Summary, 20));
    }

    [Fact]
    public void A_window_opened_late_on_stand_has_the_whole_wait_for_its_page()
    {
        var run = new Run(Stand with { MayShow = true });
        run.Turns(Tray, 100);
        run.Turns(new(WindowReach.CantRead), 30);
        Assert.True(run.Until(TrackerStep.Complete, Completed));
    }

    [Theory]
    [InlineData("landed elsewhere", LandedElsewhere)]
    [InlineData("end not known", EndNotTold)]
    [InlineData("stopped", PressComplete)]
    [InlineData("went on without it", PressComplete)]
    [InlineData("button not known", PressComplete)]
    [InlineData("no brake", null)]
    [InlineData("not completed", null)]
    [InlineData("the report is the pilot's", CompletePressed)]
    [InlineData("nobody looks", "wayPoint needs you: open wayPoint, or press Complete Flight in Pegasus yourself.")]
    [InlineData("on the runway", Hidden)]
    public void A_hidden_window_stays_where_the_press_is_not_wayPoints_or_may_not_be_made_now(string what, string? line)
    {
        var may = Stand with { MayShow = true };
        var run = what == "the report is the pilot's" ? Summarised(submits: false) : new Run(what switch
        {
            "landed elsewhere" => may with { EndedAsPlanned = false }, "end not known" => may with { EndedAsPlanned = null },
            "went on without it" => may with { LeftOut = true }, "no brake" => may with { BrakeSet = false },
            "not completed" => may with { Log = Log }, "nobody looks" => may with { ScreenSeen = false }, "on the runway" => may with { MayShow = false }, _ => may,
        }, what == "button not known" ? Proven with { Controls = [.. Proven.Controls.Where(c => c.Control != PegasusControl.CompleteFlight)] } : null);
        if (what == "the report is the pilot's") run.Facts = run.Facts with { MayShow = true };
        if (what == "stopped")
        {
            run.Turns(Completed, 3);
            Assert.True(run.Handling.Leave(run.Handling.View!.Round));
        }
        run.Turns(Tray, 3);
        Assert.Empty(run.Shown);
        Assert.Equal(line, run.Line);
    }

    [Fact]
    public void After_a_restart_the_report_is_the_pilots_and_a_hidden_window_stays()
    {
        var handling = new TrackerHandling(Id, "Pegasus", Proven.Steps(), _ => false, afterRestart: true);
        handling.Step(Stand with { MayShow = true, Look = Tray.Told(), LogAtLook = Stand.Log }, TimeSpan.FromSeconds(1));
        Assert.Equal((null, MayBeSent), (handling.Shows, handling.Words.Complete!.Line));
    }

    [Fact]
    public void A_flight_cancelled_in_the_tracker_and_flown_on_has_its_report_to_come()
    {
        var run = new Run(Stand with { OnStand = false, ParkedElsewhere = true, CompleteAsk = false });
        run.Turns(Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same), 3);
        run.Turns(Card(), 40);
        Assert.True(run.Handling.LeftUnsent);
        run.Handling.Wants(run.Facts with { ParkedElsewhere = false }, TimeSpan.FromSeconds(run.Now + 1));
        Assert.False(run.Handling.LeftUnsent);
    }

    [Fact]
    public void Without_the_second_switch_the_report_is_left_to_the_pilot()
    {
        var run = Summarised(submits: false);
        run.Turns(Summary, 20);
        Assert.Equal([TrackerStep.Complete], run.Presses);
        Assert.Equal(new TrackerOwnWords(null, PressSubmit, LeftTo.Pilot), run.Handling.Words.Complete);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void Send_it_is_offered_before_any_press_only_when_the_flight_ended_as_planned(bool? ended)
    {
        var run = new Run(Stand with { Submits = true });
        run.Turn(Completed);
        Assert.Equal(ended == true, run.Handling.MaySend(run.Seen with { EndedAsPlanned = ended }));
    }

    [Theory]
    [InlineData(false, LandedElsewhere)]
    [InlineData(null, EndNotTold)]
    public void Risk_4_the_pilots_own_Complete_brings_no_Submit_of_wayPoints(bool? ended, string said)
    {
        var run = new Run(Stand with { Submits = true, EndedAsPlanned = ended, Log = Log });
        run.Turns(Completed, 5);
        run.Facts = run.Facts with { Log = Stand.Log };
        run.Turns(Completed, 40);
        run.Turns(Summary, 40);
        Assert.Empty(run.Presses);
        Assert.Equal(said, run.Line);
        Assert.False(run.Handling.MaySend(run.Seen));
        Assert.False(run.Handling.Send(run.Seen));
        Assert.Equal(said, run.Handling.ReportHeld(run.Seen, false));
    }

    private static Run Submitted(int sentBefore = 0)
    {
        var run = Summarised(sentBefore: sentBefore);
        run.Turns(Summary, 11);
        Assert.Equal([TrackerStep.Complete, TrackerStep.Submit], run.Presses);
        Assert.True(run.Handling.Words.HoldsReport);
        return run;
    }

    [Fact]
    public void Submit_counts_down_and_is_proven_by_the_line_then_No_Flight()
    {
        var run = Submitted();
        run.Facts = run.Facts with { Log = run.Facts.Log with { Sent = 1 } };
        Assert.False(run.Handling.ReportProven);
        run.Turn(Empty);
        Assert.True(run.Handling.ReportProven);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData("lineOnly")]
    [InlineData("noFlightOnly")]
    [InlineData("lookBeforeLine")]
    [InlineData("oldLine")]
    [InlineData("otherWindow")]
    public void Anything_short_of_the_proof_is_told_and_never_pressed_again(string what)
    {
        var run = Submitted(sentBefore: what == "oldLine" ? 1 : 0);
        var sent = run.Facts with { Log = run.Facts.Log with { Sent = 1 } };
        switch (what)
        {
            case "lineOnly": run.Facts = sent; run.Turns(Summary, 40); break;
            case "noFlightOnly": run.Turns(Empty, 40); break;
            case "lookBeforeLine":
                // The line arrives while a look that began before it is under way.
                run.Now += 1;
                run.Handling.Step(sent with { Look = Empty.Told(), LogAtLook = run.Facts.Log }, TimeSpan.FromSeconds(run.Now));
                run.Facts = sent;
                run.Turns(Summary, 40);
                break;
            case "oldLine": run.Turns(Empty, 40); break;
            default:
                run.Facts = sent;
                run.Turns(Look(refresh: ControlState.Enabled, noFlight: true, noBookings: true, window: "w2"), 40);
                break;
        }
        Assert.False(run.Handling.ReportProven);
        // Nothing tells the pilot to submit a second time.
        Assert.Equal(MayBeSent, run.Line);
        Assert.True(run.Handling.Words.HoldsReport);
        Assert.Equal(2, run.Presses.Count);
    }

    [Theory]
    [InlineData("comment")]
    [InlineData("unreadableField")]
    [InlineData("brake")]
    [InlineData("question")]
    [InlineData("otherWindow")]
    [InlineData("notCompleted")]
    public void One_failed_guard_stops_the_submit(string what)
    {
        var run = Summarised();
        run.Turns(Summary, 3);
        var look = what switch
        {
            "comment" => Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: false),
            "unreadableField" => Look(submit: ControlState.Enabled, cancels: 1, fields: 1),
            "question" => Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, question: true),
            "otherWindow" => Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, window: "w2"),
            _ => Summary,
        };
        if (what == "brake") run.Facts = run.Facts with { BrakeSet = null };
        if (what == "notCompleted") run.Facts = run.Facts with { Log = Log };
        run.Turn(look);
        run.Facts = Stand with { Submits = true };
        run.Turns(Summary, 20);
        Assert.Equal([TrackerStep.Complete], run.Presses);
        Assert.Equal(what is "comment" or "unreadableField" ? "wayPoint needs you: finish your comment, then press Submit in Pegasus." : PressSubmit, run.Line);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    private const string TakenBack = "press taken back";

    public static TheoryData<string> SubmitGuards => new(
        "simPaused", "simUnknown", "simGone", "moving", "airborne", "engine", "elsewhere", "endedElsewhere", "endUnknown", "disabled", "missing", "two");

    private static (TrackerFacts, PegasusLook, string) SubmitFault(string name)
    {
        PegasusLook Submit(ControlState state) => Look(submit: state, cancels: 1, fields: 1, empty: true);
        var (facts, look, note) = name switch
        {
            "disabled" => (Stand, Submit(ControlState.Disabled), NotAsKnown),
            "missing" => (Stand, Submit(ControlState.Missing), NotAsKnown),
            "two" => (Stand, Submit(ControlState.Several), NotAsKnown),
            _ => (Fault(name).Item1, Summary, Fault(name).Item3),
        };
        return (facts with { Submits = true }, look, note);
    }

    [Theory]
    [MemberData(nameof(SubmitGuards))]
    public void A_submit_guard_that_fails_presses_nothing(string name)
    {
        var (facts, look, note) = SubmitFault(name);
        foreach (var counted in new[] { 0, 5 })
        {
            var run = Summarised();
            run.Turns(Summary, counted);
            run.Facts = facts;
            run.Turns(look, 40);
            // "Press Submit" only if the look that stopped it showed the summary.
            Assert.Equal(Held(name, name is "missing" ? CompletePressed : PressSubmit), run.Line);
            run.Facts = Stand with { Submits = true };
            run.Turns(Summary, 20);
            Assert.Equal([TrackerStep.Complete], run.Presses);
            Assert.Equal(note, run.Why);
        }
    }

    [Theory]
    [InlineData("simPaused")]
    [InlineData("simUnknown")]
    [InlineData("simGone")]
    [InlineData("moving")]
    [InlineData("airborne")]
    [InlineData("elsewhere")]
    public void Start_waits_for_the_sim(string name)
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Facts = name switch
        {
            "simPaused" => Prepare with { SimRunning = false },
            "simUnknown" => Prepare with { SimRunning = null },
            "simGone" => Prepare with { SimGone = true },
            "moving" => Prepare with { StoodStill = false },
            "airborne" => Prepare with { OnGround = false },
            _ => Prepare with { AtOrigin = false },
        };
        run.Turns(Booking, 20);
        Assert.Equal([TrackerStep.Refresh, TrackerStep.Next], run.Presses);
        run.Facts = Prepare;
        Assert.True(run.Until(TrackerStep.Start, Booking));
    }

    [Theory]
    [InlineData("groundUnknown", true)]
    [InlineData("simPaused", true)]
    [InlineData("simUnknown", true)]
    [InlineData("originUnknown", true)]
    [InlineData("disabled", true)]
    [InlineData("moving", false)]
    [InlineData("airborne", false)]
    [InlineData("elsewhere", false)]
    [InlineData("moved", false)]
    public void A_start_countdown_cut_by_what_cant_be_told_counts_again_in_full_and_by_movement_it_is_over(string what, bool again)
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Booking, 8);
        Assert.Equal("start", run.Handling.View?.Step);
        run.Facts = what switch
        {
            "groundUnknown" => Prepare with { OnGround = null },
            "simPaused" => Prepare with { SimRunning = false },
            "simUnknown" => Prepare with { SimRunning = null },
            "originUnknown" => Prepare with { AtOrigin = null },
            "disabled" => Prepare,
            "moving" => Prepare with { StoodStill = false },
            "airborne" => Prepare with { OnGround = false },
            "elsewhere" => Prepare with { AtOrigin = false },
            _ => Prepare with { Unmoved = false },
        };
        run.Turn(what == "disabled" ? Start(start: ControlState.Disabled) : Booking);
        Assert.Null(run.Handling.View);
        run.Facts = Prepare;
        run.Turns(Booking, 9);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
        Assert.Equal(again, run.Until(TrackerStep.Start, Booking));
    }

    [Fact]
    public void A_Stop_pressed_as_the_countdown_is_cut_still_counts()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Booking, 8);
        var round = run.Handling.View!.Round;
        run.Handling.StopCountdown(unflown: true);
        Assert.Null(run.Handling.View);
        Assert.True(run.Handling.Leave(round));
        run.Turns(Booking, 30);
        Assert.DoesNotContain(TrackerStep.Start, run.Presses);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("missing")]
    [InlineData("two")]
    [InlineData("question")]
    [InlineData("tray")]
    public void A_start_guard_that_fails_presses_nothing_until_it_holds(string name)
    {
        var run = new Run(Prepare with { Running = false });
        run.Turns(new(WindowReach.NotRunning), 2);
        run.Facts = Prepare with { RefreshAsk = false };
        var look = name switch
        {
            "disabled" => Start(start: ControlState.Disabled),
            "missing" => Look(refresh: ControlState.Enabled, view: PegasusView.Booking, cancels: 1, steps: 4, line: FlightMatch.Same),
            "two" => Start(start: ControlState.Several),
            "question" => Start() with { Question = true },
            _ => new(WindowReach.TrayOnly),
        };
        run.Turns(look, 70);
        Assert.Empty(run.Presses);
        Assert.Equal(name switch
        {
            "tray" => (Hidden, "no open window"),
            "disabled" => ("Waiting for Pegasus to find the sim. Then wayPoint starts the flight in Pegasus.", "Pegasus hasn't found the sim"),
            // Each of these shows the booking page, which is not the known one: no refresh is asked for.
            _ => (UnknownBooking, name == "question" ? Asks : NotAsKnown),
        }, (run.Line!, run.Why!));
        // "disabled" showed this flight's line, so its page may be pressed at once; the others need the pilot page for that.
        Assert.True(run.Until(TrackerStep.Start, Booking));
        Assert.Single(run.Presses);
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("missing")]
    [InlineData("two")]
    [InlineData("question")]
    [InlineData("booking")]
    [InlineData("cantRead")]
    [InlineData("elevated")]
    [InlineData("otherPlace")]
    public void A_refresh_guard_that_fails_presses_nothing_until_it_holds(string name)
    {
        var run = new Run(Prepare with { StartAsk = false });
        var look = name switch
        {
            "disabled" => Look(refresh: ControlState.Disabled, noFlight: true, noBookings: true),
            "missing" => Look(noFlight: true, noBookings: true),
            "two" => Look(refresh: ControlState.Several, noFlight: true, noBookings: true),
            "question" => Look(refresh: ControlState.Enabled, noFlight: true, noBookings: true, question: true),
            "booking" => Start(FlightMatch.Unknown, FlightMatch.Unknown),
            "cantRead" => new(WindowReach.CantRead),
            "elevated" => new(WindowReach.Elevated),
            _ => new(WindowReach.OtherPlace),
        };
        run.Turns(look, 70);
        Assert.Empty(run.Presses);
        Assert.Equal(name == "booking" ? PressStart : "wayPoint needs you: refresh Pegasus so your booking shows.", run.Line);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
    }

    [Fact]
    public void Refresh_waits_for_a_sim_that_is_not_there()
    {
        var run = new Run(Prepare with { StartAsk = false, SimGone = true });
        run.Turns(Empty, 50);
        Assert.Empty(run.Presses);
        run.Facts = run.Facts with { SimGone = false };
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
    }

    /// <summary>A run whose press of <paramref name="step"/> is out.</summary>
    private static Run Out(TrackerStep step)
    {
        var run = step switch
        {
            TrackerStep.Continue => new Run(Prepare with { StartAsk = false }),
            TrackerStep.Refresh => new Run(Prepare with { StartAsk = false }),
            TrackerStep.Next => new Run(Prepare with { RefreshAsk = false }),
            TrackerStep.Start => new Run(Prepare),
            TrackerStep.Complete => new Run(Stand),
            _ => Summarised(),
        };
        if (step == TrackerStep.Start) run.ToTheBookingPage();
        run.Answers = false;
        for (var i = 0; i < 15 && !run.Handling.Awaiting(step); i++)
            run.Turn(step switch
            {
                TrackerStep.Continue => Notice,
                TrackerStep.Refresh => Empty,
                TrackerStep.Next => Pilot(),
                TrackerStep.Start => Booking,
                TrackerStep.Complete => Completed,
                _ => Summary,
            });
        Assert.True(run.Handling.Awaiting(step));
        return run;
    }

    private static void Answer(Run run, TrackerStep step, PressResult result, string? why = null) =>
        run.Handling.Answered(step, new(result, why), TimeSpan.FromSeconds(run.Now));

    [Theory]
    [InlineData(TrackerStep.Complete, "brake", Brake)]
    [InlineData(TrackerStep.Complete, "simGone", Sim)]
    [InlineData(TrackerStep.Complete, "engine", Sim)]
    [InlineData(TrackerStep.Complete, "moving", Sim)]
    [InlineData(TrackerStep.Complete, "notCompleted", NotCompleted)]
    [InlineData(TrackerStep.Submit, "brake", Brake)]
    [InlineData(TrackerStep.Submit, "simPaused", Sim)]
    [InlineData(TrackerStep.Submit, "engine", Sim)]
    [InlineData(TrackerStep.Submit, "notCompleted", NotCompleted)]
    [InlineData(TrackerStep.Submit, "switchedOff", null)]
    [InlineData(TrackerStep.Complete, "askClosed", null)]
    [InlineData(TrackerStep.Submit, "askClosed", null)]
    [InlineData(TrackerStep.Complete, "offStand", null)]
    [InlineData(TrackerStep.Start, "simGone", Sim)]
    [InlineData(TrackerStep.Start, "moving", Sim)]
    [InlineData(TrackerStep.Start, "tracking", null)]
    [InlineData(TrackerStep.Continue, "simGone", Sim)]
    [InlineData(TrackerStep.Continue, "tracking", null)]
    [InlineData(TrackerStep.Next, "tracking", null)]
    [InlineData(TrackerStep.Next, "askClosed", null)]
    [InlineData(TrackerStep.Refresh, "simGone", Sim)]
    [InlineData(TrackerStep.Refresh, "tracking", null)]
    public void A_press_that_is_out_is_judged_again(TrackerStep step, string fault, string? note)
    {
        var run = Out(step);
        Assert.True(run.Handling.StillFits(step, run.Seen));
        var now = run.Seen;
        now = fault switch
        {
            "brake" => now with { BrakeSet = false },
            "simGone" => now with { SimGone = true },
            "simPaused" => now with { SimRunning = false },
            "engine" => now with { EnginesOff = false },
            "moving" => now with { StoodStill = false },
            "notCompleted" => now with { Log = now.Log with { Completed = false } },
            "switchedOff" => now with { Submits = false },
            "askClosed" => step == TrackerStep.Next ? now with { StartAsk = false } : now with { CompleteAsk = false },
            "offStand" => now with { OnStand = false },
            _ => now with { Log = now.Log with { Tracked = 1 } },
        };
        Assert.False(run.Handling.StillFits(step, now));
        Assert.False(run.Handling.Awaiting(step));
        Answer(run, step, PressResult.NotPressed, "given up");
        Assert.Equal(note, run.Handling.Why);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData(TrackerStep.Complete, PressResult.Pressed, CompletePressed)]
    [InlineData(TrackerStep.Complete, PressResult.CantTell, MayBeCompleted)]
    [InlineData(TrackerStep.Submit, PressResult.Pressed, MayBeSent)]
    [InlineData(TrackerStep.Submit, PressResult.CantTell, MayBeSent)]
    public void Leave_it_to_me_after_the_press_was_made_says_so(TrackerStep step, PressResult result, string line)
    {
        var run = Out(step);
        Assert.True(run.Handling.Leave(step == TrackerStep.Complete ? 1 : 2));
        Answer(run, step, result);
        Assert.Equal(line, run.Line);
        Assert.Equal(step == TrackerStep.Submit ? "Report not confirmed" : "Flight end not confirmed", run.Handling.Words.Complete!.Title);
        Assert.Equal(step == TrackerStep.Submit, run.Handling.Words.HoldsReport);
        run.Turns(step == TrackerStep.Complete ? Summary : Empty, 20);
        Assert.Equal(step == TrackerStep.Complete ? 1 : 2, run.Presses.Count);
        Assert.False(run.Handling.ReportProven);
    }

    [Theory]
    [InlineData(TrackerStep.Complete, 1)]
    [InlineData(TrackerStep.Submit, 2)]
    public void Leave_it_to_me_before_the_press_was_made_stays(TrackerStep step, int round)
    {
        var run = Out(step);
        Assert.True(run.Handling.Leave(round));
        Answer(run, step, PressResult.NotPressed, "given up");
        Assert.Equal(step == TrackerStep.Complete ? PressComplete : PressSubmit, run.Line);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData("may", TakenBack)]
    [InlineData("given up", TakenBack)]
    [InlineData("changed", "the window changed")]
    public void A_press_not_made_has_its_own_note(string why, string note)
    {
        var run = Out(TrackerStep.Complete);
        Answer(run, TrackerStep.Complete, PressResult.NotPressed, why);
        Assert.Equal((PressComplete, note), (run.Line, run.Handling.Why));
    }

    [Fact]
    public void A_countdown_ended_around_a_press_that_was_made_goes_on_to_its_result()
    {
        var run = Out(TrackerStep.Submit);
        run.Handling.StopCountdown();
        Assert.False(run.Handling.Awaiting(TrackerStep.Submit));
        Answer(run, TrackerStep.Submit, PressResult.Pressed);
        run.Facts = run.Facts with { Log = run.Facts.Log with { Sent = 1 } };
        run.Turn(Empty);
        Assert.True(run.Handling.ReportProven);
    }

    [Fact]
    public void A_press_that_cant_be_told_is_followed_like_a_press()
    {
        var run = Out(TrackerStep.Submit);
        Answer(run, TrackerStep.Submit, PressResult.CantTell);
        run.Turns(Summary, 40);
        Assert.Equal((MayBeSent, true), (run.Line, run.Handling.Words.HoldsReport));
    }

    [Theory]
    [InlineData(TrackerStep.Complete)]
    [InlineData(TrackerStep.Submit)]
    public void A_recorded_press_on_stand_is_not_repeated(TrackerStep recorded)
    {
        var handling = new TrackerHandling(Id, "Pegasus", Proven.Steps(), step => step == recorded);
        var at = 0;
        List<TrackerStep> presses = [];
        void Turns(PegasusLook look, int count)
        {
            for (var i = 0; i < count; i++)
                if (handling.Step(Stand with { Submits = true, Look = look?.Told(), LogAtLook = Stand.Log }, TimeSpan.FromSeconds(++at)) is { } p)
                {
                    presses.Add(p.Step);
                    handling.Answered(p.Step, new(PressResult.Pressed), TimeSpan.FromSeconds(at));
                }
        }
        Turns(Completed, 15);
        Turns(Summary, 20);
        Assert.Equal(recorded == TrackerStep.Complete ? [] : [TrackerStep.Complete], presses);
    }

    /// <summary>The look after a restart leaves the end as it was: what was pressed before is not pressed again, and nothing is pressed in flight.</summary>
    [Theory]
    [InlineData(TrackerStep.Complete)]
    [InlineData(TrackerStep.Submit)]
    public void A_flight_looked_at_again_makes_no_press_of_its_end_twice(TrackerStep recorded)
    {
        var handling = new TrackerHandling(Id, "Pegasus", Proven.Steps(), step => step == TrackerStep.Start || step == recorded);
        var presses = new List<TrackerStep>();
        void Turns(TrackerFacts facts, PegasusLook look, int from)
        {
            for (var i = 0; i < 20; i++)
                if (handling.Step(facts with { Look = look.Told(), LogAtLook = facts.Log }, TimeSpan.FromSeconds(from + i)) is { } press)
                {
                    presses.Add(press.Step);
                    handling.Answered(press.Step, new(PressResult.Pressed), TimeSpan.FromSeconds(from + i));
                }
        }
        var flying = Prepare with { Unmoved = false, OnGround = false, LooksAgain = true };
        foreach (var page in new[] { Empty, Completed, Summary }) Turns(flying, page, 0);
        Assert.Empty(presses);
        Turns(Stand with { Submits = true }, Completed, 100);
        Turns(Stand with { Submits = true }, Summary, 200);
        Assert.Equal(recorded == TrackerStep.Complete ? [] : [TrackerStep.Complete], presses);
    }

    [Fact]
    public void The_second_switch_off_in_mid_countdown_ends_it()
    {
        var run = Summarised();
        run.Turns(Summary, 3);
        run.Facts = Stand;
        run.Turn(Summary);
        Assert.Null(run.Handling.View);
        run.Facts = Stand with { Submits = true };
        run.Turns(Summary, 20);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void Leave_it_to_me_stops_and_a_stale_round_does_nothing()
    {
        var run = new Run(Stand);
        run.Turns(Completed, 3);
        Assert.False(run.Handling.Leave(2));
        Assert.True(run.Handling.Leave(1));
        Assert.False(run.Handling.Leave(1));
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
        Assert.Equal(PressComplete, run.Line);
    }

    [Fact]
    public void Done_on_the_refresh_ask_leaves_complete_working()
    {
        var run = new Run(Prepare with { StartAsk = false }, PegasusNames.Shipped);
        run.Turn(Empty);
        run.Handling.Stop(TrackerStep.Refresh);
        run.Facts = Stand;
        run.Turns(Completed, 12);
        Assert.Equal([TrackerStep.Complete], run.Presses);
    }

    [Fact]
    public void A_recorded_press_that_this_run_did_not_make_is_said_and_not_repeated()
    {
        var handling = new TrackerHandling(Id, "Pegasus", Proven.Steps(), step => step == TrackerStep.Refresh);
        Assert.Null(handling.Step(Prepare with { StartAsk = false, Look = Empty.Told(), LogAtLook = Log }, TimeSpan.FromSeconds(1)));
        Assert.Equal("pressed before wayPoint was closed", handling.Why);
        Assert.Equal(PressRefresh, handling.Words.Refresh!.Line);

        var start = new TrackerHandling(Id, "Pegasus", Proven.Steps(), step => step == TrackerStep.Start);
        for (var i = 1; i < 20; i++)
            Assert.Null(start.Step(Prepare with { RefreshAsk = false, Look = Booking.Told(), LogAtLook = Log }, TimeSpan.FromSeconds(i)));
        // It may run already, so nothing asks for a second press.
        Assert.Equal(new TrackerOwnWords(null, MayBeStarted, LeftTo.Pilot) { LookFirst = true }, start.Words.Start);
    }

    [Fact]
    public void Refresh_waits_for_the_window_after_Pegasus_started()
    {
        var run = new Run(Prepare with { Running = false, StartAsk = false });
        run.Turns(new(WindowReach.NotRunning), 60);
        Assert.Equal("Waiting for Pegasus to run. Then wayPoint refreshes Pegasus.", run.Line);
        // The wait ends in a question, and goes on by itself once it runs.
        run.Turn(new(WindowReach.NotRunning));
        Assert.Equal(new TrackerOwnWords(null, "Pegasus is not running.", LeftTo.Pilot) { NotRunning = true }, run.Handling.Words.Refresh);
        Assert.True(run.Handling.Words.RefreshStands!.NotRunning);
        run.Facts = run.Facts with { Running = true };
        // Said at once, and only the pilot opens it.
        run.Turn(new(WindowReach.TrayOnly));
        Assert.Equal(new TrackerOwnWords(null, Hidden, LeftTo.Pilot) { Hidden = true }, run.Handling.Words.Refresh);
        run.Turns(new(WindowReach.TrayOnly), 35);
        Assert.Equal(Hidden, run.Line);
        Assert.Empty(run.Presses);
        Assert.True(run.Until(TrackerStep.Refresh, Empty));
    }

    [Fact]
    public void Started_by_the_pilots_press_the_wait_begins_anew_and_a_second_press_starts_nothing()
    {
        var run = new Run(Prepare with { Running = false });
        void Away(int seconds) => run.Turns(new(WindowReach.NotRunning), seconds);
        bool Asks() => run.Handling.Words.Refresh!.NotRunning;
        Away(61);
        Assert.True(Asks());
        Assert.True(run.Handling.MayStartProgram());
        Assert.False(run.Handling.MayStartProgram());
        Assert.False(Asks());
        Away(30);
        // A look that could not tell lets no second start through.
        run.Facts = run.Facts with { Running = null };
        run.Turn(null);
        run.Facts = run.Facts with { Running = false };
        Away(28);
        Assert.False(run.Handling.MayStartProgram());
        Assert.False(Asks());
        Away(1);
        Assert.True(Asks());
        Assert.True(run.Handling.MayStartProgram());
        // A start that failed may be tried again at once.
        run.Handling.ProgramNotStarted();
        Assert.True(Asks());
        Assert.True(run.Handling.MayStartProgram());
        // It ran and was closed: that is a wait of its own.
        run.Facts = run.Facts with { Running = true };
        run.Turn(new(WindowReach.CantRead));
        run.Facts = run.Facts with { Running = false };
        Away(1);
        Assert.False(Asks());
        Assert.True(run.Handling.MayStartProgram());
    }

    [Fact]
    public void While_the_programs_are_still_being_started_the_wait_has_no_limit_of_its_own()
    {
        var run = new Run(Prepare with { Running = false, ComesWithApps = true });
        run.Turns(new(WindowReach.NotRunning), 200);
        Assert.False(run.Handling.Words.Refresh!.NotRunning);
        run.Facts = run.Facts with { ComesWithApps = false };
        run.Turns(new(WindowReach.NotRunning), 60);
        Assert.False(run.Handling.Words.Refresh!.NotRunning);
        run.Turn(new(WindowReach.NotRunning));
        Assert.True(run.Handling.Words.Refresh!.NotRunning);
    }

    [Fact]
    public void Start_the_flight_myself_leaves_every_press_before_the_flight_to_the_pilot()
    {
        var run = new Run(Prepare with { Running = false });
        Assert.False(run.Handling.PilotStarts());
        run.Turns(new(WindowReach.NotRunning), 61);
        Assert.True(run.Handling.PilotStarts());
        Assert.True(run.Handling.Words.Refresh is { LeftTo: LeftTo.Pilot, NotRunning: false, Works: false });
        run.Facts = run.Facts with { Running = true };
        run.Turns(Empty, 40);
        run.Turns(Booking, 40);
        Assert.Empty(run.Presses);
        Assert.False(run.Handling.PilotStarts());
    }

    [Theory]
    [InlineData("noSummary")]
    [InlineData("left")]
    public void Submit_follows_only_a_Complete_of_wayPoints_own(string how)
    {
        var run = new Run(Stand with { Submits = true });
        if (how == "left")
        {
            run.Turns(Completed, 3);
            Assert.True(run.Handling.Leave(1));
        }
        else run.Turns(Completed, 25);
        var before = run.Presses.Count;
        // The pilot opens the summary.
        run.Turns(Summary, 30);
        Assert.Null(run.Handling.View);
        Assert.Equal(how == "left" ? 0 : 1, before);
        Assert.Equal(before, run.Presses.Count);
    }

    [Theory]
    [InlineData(TrackerStep.Complete, 0)]
    [InlineData(TrackerStep.Complete, 5)]
    [InlineData(TrackerStep.Submit, 0)]
    [InlineData(TrackerStep.Submit, 5)]
    public void A_closed_complete_ask_presses_nothing(TrackerStep step, int counted)
    {
        var run = step == TrackerStep.Complete ? new Run(Stand) : Summarised();
        var (facts, look) = (run.Facts, step == TrackerStep.Complete ? Completed : Summary);
        run.Turns(look, counted);
        run.Facts = facts with { CompleteAsk = false };
        run.Turns(look, 20);
        Assert.Null(run.Handling.View);
        Assert.Equal(step == TrackerStep.Complete ? 0 : 1, run.Presses.Count);
    }

    [Fact]
    public void A_summary_in_another_window_is_not_the_presss()
    {
        var run = new Run(Stand with { Submits = true });
        run.Turns(Completed, 11);
        run.Turns(Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, window: "w2"), 12);
        Assert.Equal((CompletePressed, "no summary after Complete Flight"), (run.Line, run.Why));
        run.Turns(Summary, 20);
        Assert.Equal([TrackerStep.Complete], run.Presses);
    }

    [Theory]
    [InlineData(PegasusControl.CompleteFlight)]
    [InlineData(PegasusControl.Submit)]
    public void An_unproven_name_on_stand_is_never_pressed(PegasusControl control)
    {
        var names = Proven with { Controls = [.. Proven.Controls.Select(c => c.Control == control ? c with { Proven = false } : c)] };
        var run = new Run(Stand with { Submits = true }, names);
        run.Turns(Completed, 12);
        run.Turns(Summary, 20);
        Assert.Equal(control == PegasusControl.Submit ? [TrackerStep.Complete] : [], run.Presses);
        Assert.Equal(control == PegasusControl.Submit ? (PressSubmit, "button not known: submit") : (PressSubmit, "button not known: complete"), (run.Line!, run.Why!));
    }

    [Theory]
    [InlineData("notBooked")]
    [InlineData("moved")]
    public void In_Prepare_only_a_booked_flight_that_has_not_moved_is_pressed(string what)
    {
        var run = new Run(what == "moved" ? Prepare with { Unmoved = false } : Prepare with { Booked = false });
        run.Turns(Empty, 5);
        run.Turns(Booking, 5);
        Assert.Empty(run.Presses);
    }

    [Fact]
    public void Once_the_aircraft_moved_every_step_is_over_and_the_asks_say_their_own_words()
    {
        var run = new Run(Prepare);
        run.Turns(Empty, 3);
        void Asks(TrackerFacts facts) => Assert.False(run.Handling.Wants(facts, TimeSpan.FromSeconds(run.Now += 10)));
        var moved = Prepare with { Unmoved = false };
        run.Turns(Empty, 1);
        run.Facts = moved;
        run.Turns(Empty, 1);
        Assert.Equal((null, null), (run.Handling.Words.Refresh, run.Handling.Words.Start));
        // No look is due any more.
        Asks(moved);
        // Standing still again brings none of them back.
        run.Facts = Prepare;
        foreach (var page in new[] { Notice, Empty, Pilot(), Booking }) run.Turns(page, 15);
        Assert.Empty(run.Presses);
    }

    [Theory]
    [InlineData(TrackerStep.Complete, 1)]
    [InlineData(TrackerStep.Submit, 2)]
    public void Leave_it_to_me_after_the_press_was_answered_is_refused(TrackerStep step, int round)
    {
        var run = Out(step);
        Answer(run, step, PressResult.Pressed);
        Assert.False(run.Handling.Leave(round));
        Assert.NotEqual("the pilot took over", run.Handling.Why);
    }

    [Fact]
    public void Nothing_left_to_do_wants_no_look()
    {
        var handling = new Run(Stand with { Unmoved = false, OnStand = false }).Handling;
        Assert.False(handling.Wants(Stand with { OnStand = false }, TimeSpan.FromSeconds(1)));
        Assert.True(handling.Wants(Stand, TimeSpan.FromSeconds(2)));
        handling.Stop(TrackerStep.Complete);
        handling.Stop(TrackerStep.Submit);
        Assert.False(handling.Wants(Stand, TimeSpan.FromSeconds(10)));
    }
}

/// <summary>The facts a session reads from the sim, on the example flight brought to its stand, with no host.</summary>
public sealed class PegasusHandlingFactsTests : IDisposable
{
    private const string Cant = "wayPoint doesn't know the sim's state, or it doesn't allow a press";

    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private FlightSession _session;
    private SetupSettings _setup = Plans.Setup with
    {
        Tools = Support.Programs.All.ToDictionary(t => t, _ => true), Airline = AirlineSite.Parse("airline.example"), HandleTracker = true,
    };

    public PegasusHandlingFactsTests()
    {
        _store = QuickStore.Open(_folder.Db);
        _session = Open();
    }

    private FlightSession Open(Core.Airports.AirportDirectory? directory = null, string? runwayOf = null, bool kept = false) =>
        new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, null,
            kept ? ReportKeeperFile.For(SimBriefPlugged.QuietWithTracker, _folder.Path, _ => { }) : null, plugins: SimBriefPlugged.QuietWithTracker)
            { Directory = directory, Runways = runwayOf is null ? Core.Airports.RunwayDirectory.Empty : RunwayDirectoryTests.Read(RunwayLandedOn(runwayOf)) };

    /// <summary>The example flight's runway, listed as this airport's.</summary>
    private static string RunwayLandedOn(string airport)
    {
        var track = Support.Example().Signals().OfType<SimSampled>().Select(s => s.Sample).ToList();
        var down = track.FindLastIndex(track.Count - 2, s => s.OnGround == false);
        var (lat, lon) = (track[down + 1].Latitude!.Value, track[down + 1].Longitude!.Value);
        return FormattableString.Invariant($"{airport}\t8000\t150\tASP\t09\t{lat}\t{lon - 0.005}\t90\t\t27\t{lat}\t{lon + 0.022}\t270\t");
    }

    /// <summary>As the file has it.</summary>
    private FlightEnd End()
    {
        _session.Tick(_now);
        var id = _session.FlightId!;
        _session.Shutdown(_now);
        return _store.Load(id)!.State.End!;
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private DateTimeOffset _now;
    private int _turns;

    /// <summary>Booked and flown to the stand, with Pegasus's "Completed" read. Gives the last sample.</summary>
    private SimSampled Stand(double destinationMovedDeg) => Stand(p => p with { Destination = p.Destination with { Lon = p.Destination.Lon + destinationMovedDeg } });

    private SimSampled Stand(Func<PlanSummary, PlanSummary> plan, Func<string, string>? raw = null, int seconds = 2880, bool logged = true, Action? atTheGate = null, Func<SimSample, SimSample?>? flown = null, bool planLate = false)
    {
        var example = Support.Example();
        var signals = example.Signals().TakeWhile(s => s.At <= example.StartUtc.AddSeconds(seconds)).ToList();
        var started = false;
        SimSampled? last = null;
        void ReadPlan(DateTimeOffset at)
        {
            var id = _session.FlightId!;
            var ticket = _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
            var got = Plans.Read("vamsys.json", SimBriefAddress.StaticId(id));
            _session.PlanArrived(ticket, got with { Plan = plan(got.Plan), Raw = raw?.Invoke(got.Raw) ?? got.Raw }, at);
        }
        foreach (var given in signals)
        {
            var signal = given switch { SimConnected there => there with { StartedAt = _simBegan }, SimSampled s when flown is not null => flown(s.Sample) is { } read ? s with { Sample = read } : null, _ => given };
            if (signal is null) continue;
            if (!started && signal.At >= example.StartUtc.AddSeconds(20))
            {
                started = true;
                var found = Support.Programs.All.ToDictionary(t => t, _ => true);
                _session.ToolsFound(found);
                _session.ToolsSeen(found.ToDictionary(t => t.Key, _ => (bool?)false));
                if (_foundTracking)
                {
                    _session.LookFirst(Plans.Start(Tools.VamsysOffline) with { Asks = true }, signal.At);
                    Assert.IsType<LookNext.ReadTracker>(_session.NextOfLook(signal.At));
                    _session.TrackerFound(new(true, FlightMatch.Same, true, signal.At));
                }
                Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), signal.At));
                _session.BeginStarts(signal.At, TimeSpan.Zero);
                if (!planLate) ReadPlan(signal.At);
                _session.SkipAsk(_session.FlightId!, AskId.LoadAtOrigin, signal.At);
                _now = signal.At;
                atTheGate?.Invoke();
            }
            _session.Handle(signal);
            _session.Tick(signal.At);
            (_now, last) = (signal.At, signal as SimSampled ?? last);
        }
        if (planLate) ReadPlan(_now);
        _session.TrackerArrived(_session.TrackerWatch()!, new(true, !logged ? [] : seconds < 2880 ? [TrackerSign.TrackingStarted] : [TrackerSign.TrackingStarted, TrackerSign.Completed]), _now);
        return last!;
    }

    /// <param name="until">2700 is on the taxi in, 2600 on the approach, 1400 in the cruise: from there the stand can't be reached in the time wayPoint was away, and Resume waits.</param>
    [Theory]
    [InlineData(2600, true, "the destination", true)]
    [InlineData(2700, true, "the destination", true)]
    [InlineData(1400, true, "the destination", false)]
    [InlineData(1400, false, "the destination", false)]
    [InlineData(2600, true, "another airport", false)]
    [InlineData(2600, true, "the departure", false)]
    [InlineData(2600, true, "the destination", false, "a silence")]
    [InlineData(2600, true, "the destination", false, "a reconnect")]
    public void After_a_landing_nobody_saw_the_report_is_sent_only_where_wayPoints_own_restart_hid_it(
        int until, bool restart, string at, bool sent, string? beforeTheLandingIsConcluded = null)
    {
        _setup = _setup with { SubmitReport = true };
        var example = Support.Example();
        var parked = example.Signals().OfType<SimSampled>().Last(s => s.At <= example.StartUtc.AddSeconds(2880));
        var gate = example.Signals().OfType<SimSampled>().First().Sample;
        var place = at switch
        {
            "the destination" => parked.Sample,
            "the departure" => parked.Sample with { Latitude = gate.Latitude, Longitude = gate.Longitude },
            _ => parked.Sample with { Longitude = parked.Sample.Longitude + 0.5 },
        };
        void Seconds(int count) => this.Seconds(parked with { Sample = place }, count);
        TrackerStep? Press(PegasusLook page) => PressOn(parked with { Sample = place }, page);
        var end = TheEnd;

        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        Stand(p => p, seconds: until);
        var id = _session.FlightId!;
        if (restart)
        {
            OpenAgain();
            Assert.Equal(CommandResult.Ok, _session.Resume(id, _now));
            SimThere();
            if (beforeTheLandingIsConcluded is not null)
            {
                Seconds(2);
                Assert.Equal(FlightStatus.Open, Flight().Status);
            }
            if (beforeTheLandingIsConcluded == "a silence") _now = _now.AddSeconds(15);
            if (beforeTheLandingIsConcluded == "a reconnect") SimThere();
        }
        else
        {
            Seconds(5);
            Assert.Equal(CommandResult.Ok, _session.Resume(id, _now));
        }
        Seconds(10);
        var elsewhere = until == 1400;
        Assert.Equal(elsewhere ? (FlightStatus.Interrupted, false) : at == "the departure" ? (FlightStatus.Open, false) : (FlightStatus.Completed, true), (Flight().Status, Flight().EndOpen));
        if (at == "the departure") Assert.Equal(EndKind.Returned, End().Kind);
        Log(TrackerSign.Completed);

        Assert.Equal(sent ? TrackerStep.Complete : null, Press(end));
        Assert.Equal(sent ? TrackerStep.Submit : null, Press(Summary));
        if (sent || elsewhere || at == "the departure") return;

        var yours = at == "another airport"
            ? "This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself."
            : "wayPoint didn't see the landing, so it sends no report. Send it in Pegasus yourself.";
        Assert.Equal((false, yours), (Flight().Report!.CanSend, Flight().Report!.Held));
        Assert.Equal(yours, Flight().Asks.Single(a => a.Id == "completePegasus" && a.ClosedAt is null).Line);
        if (at == "another airport") return;

        OpenAgain();
        SimThere();
        Seconds(1);
        Assert.Equal(id, _session.FlightId);
        Log(TrackerSign.Completed);
        Assert.All([end, Summary, end], page => Assert.Null(Press(page)));
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, _now));
        Assert.Null(Press(end));
        // The pilot's own press in the tracker is still seen.
        Log(TrackerSign.ReportSending);
        Assert.Null(Flight().Report);
    }

    private static readonly PegasusLook TheEnd = Look(complete: ControlState.Enabled, cancels: 1, steps: 4, line: FlightMatch.Same) with { MayEnd = true };
    private readonly ManualClock _clock = new();
    private DateTimeOffset? _simBegan = DateTimeOffset.UnixEpoch;
    private bool _foundTracking;

    private Core.Session.FlightView Flight() => _session.Snapshot(_now).Flight!;

    private void Log(params TrackerSign[] signs) => _session.TrackerArrived(_session.TrackerWatch()!, new(true, signs), _now);

    private void OpenAgain(Action? closed = null)
    {
        _session.Shutdown(_now);
        closed?.Invoke();
        _now = _now.AddSeconds(90);
        _clock.Advance(_now - _clock.GetUtcNow());
        var plugins = SimBriefPlugged.QuietWithTracker;
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup, null,
            ReportKeeperFile.For(plugins, _folder.Path, _ => { }), _clock, plugins);
        var found = Support.Programs.All.ToDictionary(t => t, _ => true);
        _session.ToolsFound(found);
        _session.ToolsSeen(found.ToDictionary(t => t.Key, _ => (bool?)false));
    }

    private void SimThere()
    {
        _session.Handle(new SimConnected(_now, "Example sim") { StartedAt = _simBegan });
        _session.Handle(new SimFlightLoaded(_now, false, true));
        _session.Handle(new SimRunning(_now, true));
    }

    private void Seconds(SimSampled stands, int count) { for (var i = 0; i < count; i++) Feed(stands, s => s); }

    private TrackerStep? PressOn(SimSampled stands, PegasusLook page, PressResult answer = PressResult.Pressed)
    {
        for (var i = 0; i < 40; i++)
        {
            Seconds(stands, 1);
            var turn = TimeSpan.FromSeconds(++_turns);
            if (_session.TrackerTurn(_now, turn, true, true, page.Told(), _session.TrackerLogNow()) is not { } press) continue;
            _session.TrackerAnswered(press.FlightId, press.Step, new(answer), turn);
            return press.Step;
        }
        return null;
    }

    private void StillYours(string yours)
    {
        Assert.Equal((false, yours), (Flight().Report!.CanSend, Flight().Report!.Held));
        Assert.Equal(yours, Flight().Asks.Single(a => a.Id == "completePegasus" && a.ClosedAt is null).Line);
    }

    /// <summary>All from the approach to the destination. Nothing but wayPoint's own restart, or a wheel seen on the ground, lets the report go by itself.</summary>
    [Theory]
    [InlineData("silent until parked", false)]
    [InlineData("silent until it taxis", false)]
    [InlineData("silent from the touchdown on", true)]
    [InlineData("connected anew", false)]
    [InlineData("loaded on the stand, its engines running", false)]
    [InlineData("restarted", true)]
    [InlineData("restarted, the sim's start can't be read now", false)]
    [InlineData("restarted, the sim's start could not be read before", false)]
    [InlineData("restarted, the sim's start is never read", false)]
    [InlineData("restarted, and so was the sim", false)]
    [InlineData("restarted, with more fuel", false)]
    [InlineData("restarted in a silence", false)]
    [InlineData("restarted, then a silence", false)]
    [InlineData("restarted, silent until Resume", false)]
    [InlineData("restarted, silent, restarted again", false)]
    [InlineData("restarted, nothing read, restarted again", false)]
    [InlineData("seen, the sim's start is never read", true)]
    [InlineData("seen, then a long silence", true)]
    public void A_landing_hidden_by_the_sim_leaves_the_report_to_the_pilot(string how, bool sent)
    {
        _setup = _setup with { SubmitReport = true };
        var example = Support.Example();
        var parked = example.Signals().OfType<SimSampled>().Last(s => s.At <= example.StartUtc.AddSeconds(2880));
        void Quiet(int seconds) => _session.Tick(_now = _now.AddSeconds(seconds));
        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        var began = _simBegan;
        if (how.EndsWith("never read", StringComparison.Ordinal) || how.EndsWith("read before", StringComparison.Ordinal)) _simBegan = null;
        var seen = how.StartsWith("seen", StringComparison.Ordinal);
        var last = Stand(p => p, seconds: seen ? 2700 : 2600);
        var id = _session.FlightId!;
        _simBegan = how switch { "restarted, and so was the sim" => _now.AddSeconds(30), "restarted, the sim's start can't be read now" => null, "restarted, the sim's start could not be read before" => began, _ => _simBegan };
        Assert.Equal((seen ? FlightStage.TaxiIn : FlightStage.Approach, seen), (_session.Snapshot(_now).Stage.Id, last.Sample.OnGround));
        if (how == "silent from the touchdown on") Feed(last, s => s with { OnGround = true });
        if (how == "restarted in a silence") Quiet(15);
        if (how.StartsWith("restarted", StringComparison.Ordinal))
        {
            OpenAgain();
            var again = how.EndsWith("restarted again", StringComparison.Ordinal);
            var waits = !again && how != "restarted, silent until Resume";
            if (waits) Assert.Equal(CommandResult.Ok, _session.Resume(id, _now));
            SimThere();
            if (how == "restarted, then a silence") Quiet(15);
            if (!waits)
            {
                if (how != "restarted, nothing read, restarted again") Feed(last, s => s);
                Quiet(30);
                if (again)
                {
                    OpenAgain();
                    SimThere();
                }
                Seconds(parked, 2);
                Assert.Equal(CommandResult.Ok, _session.Resume(id, _now));
            }
        }
        else if (!seen) Quiet(90);
        if (how == "seen, then a long silence") Quiet(40 * 60);
        if (how == "connected anew") SimThere();
        if (how.StartsWith("loaded", StringComparison.Ordinal))
        {
            _session.Handle(new SimFlightLoaded(_now, false, false));
            SimSample Runs(SimSample s) => s with { EnginesRunning = [true, true, null, null] };
            Feed(parked, Runs);
            Assert.Equal(CommandResult.Ok, _session.Resume(id, _now));
            for (var i = 0; i < 10; i++) Feed(parked, Runs);
            Assert.Equal(FlightStage.TaxiIn, _session.Snapshot(_now).Stage.Id);
        }
        if (how == "silent until it taxis") for (var i = 0; i < 10; i++) Feed(parked, s => s with { GroundSpeedKt = 12, EnginesRunning = [true, true, null, null] });
        if (how == "restarted, with more fuel") parked = parked with { Sample = parked.Sample with { FuelKg = last.Sample.FuelKg + 100 } };
        Seconds(parked, 15);
        Assert.Equal(FlightStatus.Completed, Flight().Status);
        Log(TrackerSign.Completed);

        Assert.Equal(sent ? TrackerStep.Complete : null, PressOn(parked, TheEnd));
        Assert.Equal(sent ? TrackerStep.Submit : null, PressOn(parked, Summary));
        if (sent) return;
        StillYours("wayPoint didn't see the landing, so it sends no report. Send it in Pegasus yourself.");
        // The press on the phone and on the PC is the same one.
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, _now));
        Assert.Null(PressOn(parked, TheEnd));
    }

    /// <summary>In the cruise, where <paramref name="how"/> happens, then on to the stand. Gives the last sample.</summary>
    private SimSampled Flown(string how)
    {
        _setup = _setup with { SubmitReport = true };
        var example = Support.Example();
        var all = example.Signals().OfType<SimSampled>().Where(s => s.At <= example.StartUtc.AddSeconds(2880)).ToList();
        var touchdown = all.FindIndex(s => s.At > example.StartUtc.AddSeconds(2600) && s.Sample.OnGround == true);
        var cruise = all.FindIndex(s => s.At > example.StartUtc.AddSeconds(1400));
        void Quiet(int seconds) => _session.Tick(_now = _now.AddSeconds(seconds));
        void Resume() => Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, _now));
        void LastPlaceAgain()
        {
            Assert.True(Flight().Interruption is { ResumeWaiting: true, Elsewhere: not null });
            _session.Handle(new SimFlightLoaded(_now, false, false));
        }

        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        // The log is read for the first time here: when its start was written is not known.
        var last = Stand(p => how.StartsWith("left from another airport", StringComparison.Ordinal) ? p with { Origin = p.Origin with { Lon = p.Origin.Lon - 0.2 } } : p, seconds: 1400,
            raw: r => how.StartsWith("left from another airport", StringComparison.Ordinal) ? r.Replace("\"-25.000000\"", "\"-25.200000\"") : r,
            planLate: how.EndsWith("plan read in the cruise", StringComparison.Ordinal), atTheGate: () => { if (how == "loaded again at the gate") _session.Handle(new SimFlightLoaded(_now, false, false)); });
        switch (how)
        {
            case "tracked anew in the cruise": Log(TrackerSign.TrackingStarted); break;
            case "Pegasus gone, then tracking again":
                Sees(true);
                Sees(false);
                Quiet(30);
                Sees(false);
                Sees(true);
                Log(TrackerSign.TrackingStarted);
                break;
            case "Pegasus gone for under 30 s, then for one look":
                Sees(true);
                Sees(false);
                Quiet(29);
                Sees(false);
                Sees(true);
                Quiet(9);
                Sees(false);
                Sees(null);
                Sees(true);
                break;
            case "a start read after the log was not": _session.TrackerArrived(_session.TrackerWatch()!, TrackerRead.Unreadable, _now); Log(TrackerSign.TrackingStarted); break;
            case "frozen for just under 2 min": Quiet(118); break;
            case "frozen for 2 min": _now = _now.AddSeconds(119); break;
            case "frozen for 40 s": Quiet(39); break;
            case "silent for 15 s, connected anew, far away": Quiet(15); SimThere(); cruise += 300; break;
            case "frozen for 40 s, then far away":
                Quiet(39);
                Feed(all[cruise += 300], s => s);
                Resume();
                break;
            case "frozen for 100 s at sim rate 4":
                Feed(last, s => s with { SimRate = 4 });
                Quiet(99);
                cruise += 400;
                break;
            case "silent, wayPoint restarted, back after 10 min" or "wayPoint closed for 10 min" or "silent for 15 s, wayPoint restarted, far away":
                if (how.StartsWith("silent", StringComparison.Ordinal)) Quiet(how.Contains("15 s") ? 15 : 60);
                OpenAgain();
                if (how.EndsWith("10 min", StringComparison.Ordinal)) _now = _now.AddSeconds(510);
                Resume();
                SimThere();
                if (!how.EndsWith("far away", StringComparison.Ordinal)) break;
                Feed(all[cruise + 700], s => s);
                LastPlaceAgain();
                break;
            case "frozen for longer, wayPoint restarted in it" or "wayPoint restarted, the old start read again" or "MSFS closed while wayPoint was":
                if (how.StartsWith("frozen", StringComparison.Ordinal)) Quiet(121);
                if (how.StartsWith("MSFS", StringComparison.Ordinal)) _simBegan = _now.AddSeconds(30);
                OpenAgain();
                Resume();
                SimThere();
                Feed(last, s => s);
                if (how.EndsWith("again", StringComparison.Ordinal)) Log(TrackerSign.TrackingStarted);
                break;
            case "paused for 10 min":
                _session.Handle(new SimPaused(_now, 1));
                Quiet(600);
                _session.Handle(new SimPaused(_now, 0));
                break;
            case "MSFS closed" or "MSFS closed after Resume":
                if (how.EndsWith("Resume", StringComparison.Ordinal))
                {
                    OpenAgain();
                    Resume();
                    SimThere();
                }
                _session.Handle(new SimClosed(_now));
                Quiet(30);
                SimThere();
                Feed(last, s => s);
                if (Flight().Status == FlightStatus.Interrupted) Resume();
                break;
            case "another flight loaded":
                _session.Handle(new SimFlightLoaded(_now, false, false));
                Feed(last, s => s);
                Resume();
                break;
        }
        for (var i = cruise; i < all.Count; i++)
        {
            var slews = how switch
            {
                "slewed in the cruise" => i < cruise + 60, "slewed on the approach" => i < touchdown - 5,
                "slewed down, on in the air" => i > touchdown - 60 && i < touchdown, "slewed down, on at the ground" => i == touchdown,
                "slewed onto the stand" => i > touchdown - 60 && i < all.Count - 20, _ => false,
            };
            Feed(last = all[i], s => s with { Slew = slews });
        }
        Assert.Equal(FlightStatus.Completed, Flight().Status);
        Log(TrackerSign.Completed);
        return last;
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("loaded again at the gate")]
    [InlineData("paused for 10 min")]
    [InlineData("frozen for just under 2 min")]
    [InlineData("frozen for 40 s")]
    [InlineData("frozen for 100 s at sim rate 4")]
    [InlineData("wayPoint closed for 10 min")]
    [InlineData("plan read in the cruise")]
    [InlineData("wayPoint restarted, the old start read again")]
    [InlineData("Pegasus gone for under 30 s, then for one look")]
    public void A_flight_that_went_as_planned_sends_its_own_report(string how)
    {
        var parked = Flown(how);
        Assert.Equal(TrackerStep.Complete, PressOn(parked, TheEnd));
        Assert.Equal(TrackerStep.Submit, PressOn(parked, Summary));
        Assert.Null(_store.Load(_session.FlightId!)!.State.ReportMarks);
        Assert.Equal((EndKind.Arrived, true), (End().Kind, End().Final));
    }

    [Theory]
    [InlineData("left from another airport", "This flight left from another airport than planned, so wayPoint sends no report.", "this flight left from another airport than planned.")]
    [InlineData("left from another airport, plan read in the cruise", "This flight left from another airport than planned, so wayPoint sends no report.", "this flight left from another airport than planned.")]
    [InlineData("a start read after the log was not", "Pegasus started tracking after off blocks, so wayPoint sends no report.", "Pegasus started tracking after off blocks.")]
    [InlineData("frozen for 40 s, then far away", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("silent for 15 s, connected anew, far away", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("silent for 15 s, wayPoint restarted, far away", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("silent, wayPoint restarted, back after 10 min", "Nothing came from MSFS for over 2 min, so wayPoint sends no report.", "nothing came from MSFS for over 2 min.")]
    [InlineData("tracked anew in the cruise", "Pegasus started tracking after off blocks, so wayPoint sends no report.", "Pegasus started tracking after off blocks.")]
    [InlineData("Pegasus gone, then tracking again", "Pegasus was not running for a while, so wayPoint sends no report.", "Pegasus was not running for a while.")]
    [InlineData("slewed in the cruise", "Slew was on after the take-off, so wayPoint sends no report.", "slew was on after the take-off.")]
    [InlineData("slewed on the approach", "Slew was on after the take-off, so wayPoint sends no report.", "slew was on after the take-off.")]
    [InlineData("slewed down, on in the air", "Slew was on after the take-off, so wayPoint sends no report.", "slew was on after the take-off.")]
    [InlineData("slewed down, on at the ground", "Slew was on after the take-off, so wayPoint sends no report.", "slew was on after the take-off.")]
    [InlineData("slewed onto the stand", "Slew was on after the take-off, so wayPoint sends no report.", "slew was on after the take-off.")]
    [InlineData("MSFS closed", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("MSFS closed after Resume", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("MSFS closed while wayPoint was", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("another flight loaded", "The flight was interrupted in MSFS, so wayPoint sends no report.", "the flight was interrupted in MSFS.")]
    [InlineData("frozen for 2 min", "Nothing came from MSFS for over 2 min, so wayPoint sends no report.", "nothing came from MSFS for over 2 min.")]
    [InlineData("frozen for longer, wayPoint restarted in it", "Nothing came from MSFS for over 2 min, so wayPoint sends no report.", "nothing came from MSFS for over 2 min.")]
    public void A_flight_that_did_not_go_as_planned_leaves_its_report_to_the_pilot_also_after_a_restart(string how, string line, string maybe)
    {
        var parked = Flown(how);
        var id = _session.FlightId!;
        Assert.All([TheEnd, Summary, TheEnd], page => Assert.Null(PressOn(parked, page)));
        Assert.Null(_session.Snapshot(_now).Tracker);
        StillYours($"{line} Send it in Pegasus yourself.");
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, _now));

        OpenAgain();
        SimThere();
        Seconds(parked, 1);
        Assert.Equal((id, false, $"wayPoint presses nothing, as {maybe}"), (_session.FlightId, Flight().Report!.CanSend, Flight().Report!.Held));
        Log(TrackerSign.Completed);
        Assert.All([TheEnd, Summary, TheEnd], page => Assert.Null(PressOn(parked, page)));
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, _now));
        Assert.Null(PressOn(parked, TheEnd));
        Assert.Equal((EndKind.Arrived, false), (End().Kind, End().Final));
    }

    /// <summary>One look at the programs: whether Pegasus runs, null where that could not be told.</summary>
    private void Sees(bool? runs) => _session.ToolsSeen(new Dictionary<string, bool?> { [ProgramId.Pegasus] = runs }, default, _now);

    [Fact]
    public void A_tracker_gone_in_flight_is_told_within_60_s_with_the_first_look_that_missed_it_and_goes_when_it_runs()
    {
        _now = Support.Example().StartUtc.AddSeconds(-90);
        OpenAgain();
        var cruise = Stand(p => p, seconds: 1400);
        void Looks(int count, bool? runs) { for (var i = 0; i < count; i++) { Seconds(cruise, 5); Sees(runs); } }
        Looks(1, true);
        foreach (var loss in new[] { 1, 2 })
        {
            // One that could not be made is no miss, however often.
            Looks(20, null);
            Assert.Null(Flight().TrackerGone);
            var ran = _now;
            Looks(1, false);
            var missed = _now;
            for (Assert.Null(Flight().TrackerGone); Flight().TrackerGone is null; Looks(1, false)) Assert.True(_now - ran < TimeSpan.FromSeconds(60), $"loss {loss} was not told");
            Assert.InRange(_now - ran, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60));
            Looks(3, null);
            Looks(3, false);
            Assert.Equal(missed, Flight().TrackerGone!.Since);
            Looks(1, true);
            // Its log says nothing new, so nothing more is said of it.
            Assert.Null(Flight().TrackerGone);
        }
        // Not looked at any more, it is not known to be gone.
        Looks(10, false);
        Assert.NotNull(Flight().TrackerGone);
        _session.ToolsSeen(new Dictionary<string, bool?>(), default, _now);
        Assert.Null(Flight().TrackerGone);
        Assert.True(_store.Load(_session.FlightId!)!.State.ReportMarks!.TrackerGone, "the reason is in the file before the landing");
    }

    [Theory]
    [InlineData("the pilot went on without it")]
    [InlineData("it never ran")]
    [InlineData("its start is still asked for")]
    [InlineData("before off blocks")]
    [InlineData("on the stand")]
    [InlineData("back at the gate, engines off")]
    [InlineData("a new log at 00:00")]
    public void Nothing_is_said_where_no_tracker_was_lost_in_flight(string how)
    {
        _now = Support.Example().StartUtc.AddSeconds(-90);
        OpenAgain();
        var last = Stand(p => p, seconds: how switch { "before off blocks" or "back at the gate, engines off" => 60, "on the stand" => 2880, _ => 1400 }, logged: how is not ("it never ran" or "its start is still asked for"),
            atTheGate: () => { if (how.StartsWith("the pilot", StringComparison.Ordinal)) Assert.Equal(CommandResult.Ok, _session.SkipAsk(_session.FlightId!, AskId.TrackerStart, _now)); });
        if (how != "it never ran") Sees(true);
        if (how.StartsWith("back at", StringComparison.Ordinal))
        {
            Seconds(last with { Sample = last.Sample with { GroundSpeedKt = 12, EnginesRunning = [true, true, null, null], ParkingBrakeSet = false } }, 40);
            Assert.NotNull(_session.OffBlocksAt);
            last = last with { Sample = last.Sample with { GroundSpeedKt = 0, EnginesRunning = [false, false, null, null] } };
            Seconds(last, 180);
            Assert.Equal(FlightStage.Prepare, _session.Snapshot(_now).Stage.Id);
        }
        for (var i = 0; i < 12; i++)
        {
            Seconds(last, 5);
            // The process was last seen running: only its log is looked at from here on.
            if (how.StartsWith("a new log", StringComparison.Ordinal)) _session.TrackerArrived(_session.TrackerWatch()!, i < 9 ? TrackerRead.Unreadable : TrackerRead.Nothing, _now);
            else Sees(false);
            Assert.Null(Flight().TrackerGone);
        }
        var marked = _store.Load(_session.FlightId!)!.State.ReportMarks?.TrackerGone == true;
        Assert.Equal(how == "its start is still asked for", marked);
    }

    /// <summary>Gone from there on, to the stand. What was told before a critical phase stays, what was not waits for its end.</summary>
    [Theory]
    [InlineData(1400)]
    [InlineData(2600)]
    public void A_critical_phase_holds_a_lost_tracker_back_but_takes_nothing_away(int from)
    {
        var example = Support.Example();
        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        Stand(p => p, seconds: from);
        Assert.Equal(from == 2600, Flight().Quiet);
        Sees(true);
        List<(bool Quiet, bool Told)> seen = [];
        foreach (var s in example.Signals().OfType<SimSampled>().Where(s => s.At > example.StartUtc.AddSeconds(from) && s.At <= example.StartUtc.AddSeconds(2880)))
        {
            Feed(s, x => x);
            Sees(false);
            if (Flight() is { Status: FlightStatus.Open } flight) seen.Add((flight.Quiet, flight.TrackerGone is not null));
        }
        Assert.Contains(seen, x => x.Told);
        Assert.Contains(seen, x => x.Quiet);
        Assert.All(seen.SkipWhile(x => !x.Told), x => Assert.True(x.Told));
        Assert.Equal(from == 1400, seen.Exists(x => x is { Quiet: true, Told: true }));
        if (from == 2600) Assert.True(seen.Skip(31).SkipWhile(x => x.Quiet).First().Told);
        Assert.Null(Flight().TrackerGone);
        Assert.StartsWith("Pegasus was not running for a while", Flight().Report!.Held);
    }

    /// <summary>A flight an older version ended is held for its report, and stays as that version wrote it.</summary>
    [Fact]
    public void An_older_flight_whose_report_is_open_is_given_no_end()
    {
        var parked = Flown("nothing");
        var id = _session.FlightId!;
        _session.Shutdown(_now);
        var flight = _store.Load(id)!;
        (flight.State.End, flight.State.Ended) = (null, null);
        _store.Save(new(flight, [], [], []));
        OpenAgain();
        SimThere();
        Log(TrackerSign.Completed);
        Seconds(parked, 10);
        Assert.Equal((id, null), (_session.FlightId, Flight().Report!.Held));
        Assert.Null(End());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_start_of_the_tracker_on_the_stand_ends_the_countdown_and_takes_back_the_press_under_way(bool pressed)
    {
        var parked = Flown("nothing");
        var id = _session.FlightId!;
        (string, TrackerStep Step, TrackerLook)? given = null;
        for (var i = 0; i < 40 && given is null && (pressed || _session.Snapshot(_now).Tracker is null); i++)
        {
            Seconds(parked, 1);
            given = _session.TrackerTurn(_now, TimeSpan.FromSeconds(++_turns), true, true, TheEnd.Told(), _session.TrackerLogNow());
        }
        Assert.Equal(pressed ? TrackerStep.Complete : null, given?.Step);
        Assert.Equal(pressed, _session.StillHandling(id, TrackerStep.Complete, _now));
        Log(TrackerSign.TrackingStarted, TrackerSign.Completed);
        Assert.False(_session.StillHandling(id, TrackerStep.Complete, _now));
        Assert.Null(PressOn(parked, TheEnd));
        Assert.Null(_session.Snapshot(_now).Tracker);
    }

    /// <summary>Once the report is out, a start in the tracker is the next flight's.</summary>
    [Fact]
    public void The_next_flights_start_says_nothing_of_a_report_that_is_out()
    {
        var parked = Flown("nothing");
        Assert.Equal(TrackerStep.Complete, PressOn(parked, TheEnd));
        Assert.Equal(TrackerStep.Submit, PressOn(parked, Summary));
        Log(TrackerSign.ReportSending, TrackerSign.TrackingStarted);
        Log(TrackerSign.TrackingStarted);
        Assert.Null(_store.Load(_session.FlightId!)!.State.ReportMarks);
    }

    /// <summary>A flight without a mark is written as before, and a mark a version doesn't know is passed over.</summary>
    [Fact]
    public void Report_marks_are_read_by_a_version_that_knows_them_and_passed_over_by_one_that_does_not()
    {
        var plain = System.Text.Json.JsonSerializer.Serialize(new SavedState());
        Assert.DoesNotContain("ReportMarks", plain);
        Assert.DoesNotContain("LeftFrom", plain);
        Assert.Null(System.Text.Json.JsonSerializer.Deserialize<SavedState>("""{"TrackedBefore":true}""")!.ReportMarks);
        var later = System.Text.Json.JsonSerializer.Deserialize<SavedState>("""{"TrackedBefore":true,"ReportMarks":{"Froze":true,"NotKnownYet":true},"NotKnownEither":{"A":1}}""")!;
        Assert.Equal((true, new ReportMarks(Froze: true)), (later.TrackedBefore, later.ReportMarks));
        Assert.DoesNotContain("Slewed\"", System.Text.Json.JsonSerializer.Serialize(new ReportMarks(Froze: true)));
    }

    /// <summary>The flight is resumed on the approach, so that what was seen at Dispatch has to come from the file.</summary>
    private SimSampled FlownWithTheTrackerOn(Action? atTheGate = null)
    {
        (_setup, _foundTracking) = (_setup with { SubmitReport = true }, true);
        var example = Support.Example();
        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        Stand(p => p, seconds: 2600, atTheGate: atTheGate);
        OpenAgain();
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, _now));
        SimThere();
        var parked = example.Signals().OfType<SimSampled>().Last(s => s.At <= example.StartUtc.AddSeconds(2880));
        Seconds(parked, 15);
        Assert.Equal(FlightStatus.Completed, Flight().Status);
        Log(TrackerSign.Completed);
        return parked;
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("the sim loads again")]
    [InlineData("the tracker is started anew")]
    public void A_flight_tracked_since_before_Dispatch_is_the_pilots_to_report_unless_it_is_started_anew(string atTheGate)
    {
        var anew = atTheGate == "the tracker is started anew";
        var parked = FlownWithTheTrackerOn(() =>
        {
            if (anew) Log(TrackerSign.TrackingStarted);
            if (atTheGate == "the sim loads again") _session.Handle(new SimFlightLoaded(_now, false, false));
        });
        Assert.Equal(anew ? TrackerStep.Complete : null, PressOn(parked, TheEnd));
        if (!anew) StillYours("Pegasus tracked before Dispatch, so wayPoint sends no report. Send it in Pegasus yourself.");
    }

    // Closing Pegasus waits for this proof: a report that is still in its window would be lost.
    [Theory]
    [InlineData("the same window, empty", true)]
    [InlineData("said to be done, then the same window, empty", true)]
    [InlineData("another window, empty", false)]
    [InlineData("the summary still", false)]
    [InlineData("the same window, signed out", false)]
    [InlineData("the same window, empty before too", false)]
    [InlineData("no line in the log", false)]
    public void A_report_the_pilot_sent_is_proven_by_the_logs_line_and_then_no_flight_left(string then, bool proven)
    {
        var parked = FlownWithTheTrackerOn();
        var shown = then != "the same window, empty before too";
        Assert.Null(PressOn(parked, shown ? TheEnd : Looks.Empty));
        if (then.StartsWith("said", StringComparison.Ordinal)) Assert.Equal(CommandResult.Ok, _session.DoneAsk(_session.FlightId!, AskId.TrackerComplete, _now));
        if (then != "no line in the log") Log(TrackerSign.ReportSending);
        Assert.Equal(then == "no line in the log", Flight().Report is not null);
        Assert.False(_session.TrackerReportProven);
        Assert.Equal(shown, _session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 60)));
        Assert.Null(PressOn(parked, then switch { "the summary still" => Summary, "the same window, signed out" => Looks.Empty with { NotLoggedIn = true }, "another window, empty" => Looks.Empty with { Window = "w2" }, _ => Looks.Empty }));
        Assert.Equal(proven, _session.TrackerReportProven);
        // It asks again only over a flight that stays in the window, and until that is gone.
        Assert.Equal(then is "no line in the log" or "the summary still", Flight().Report is not null);
        if (then != "the summary still") return;
        Assert.Null(PressOn(parked, Looks.Empty));
        Assert.Equal((true, true), (_session.TrackerReportProven, Flight().Report is null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_report_sent_again_late_is_proven_also_after_a_restart_behind_the_first_line(bool restarted)
    {
        var parked = FlownWithTheTrackerOn();
        Assert.Null(PressOn(parked, TheEnd));
        Log(TrackerSign.ReportSending);
        Assert.Null(PressOn(parked, Summary));
        Assert.True(Flight().Report!.MayBeSent);
        if (restarted)
        {
            File.WriteAllLines(Path.Combine(_folder.Path, "pegasus20260110.log"), [$"{_now:yyyy-MM-dd HH:mm:ss.fff zzz} [INF] Sending PIREP"]);
            OpenAgain();
            SimThere();
            var log = new Core.Plugins.DailyLogFiles("pegasus", "Pegasus", () => _folder.Path, _ => { });
            var tracking = new FlightTracking(log, PegasusOn.Registry(log).Filler<IFlightTracker>()!);
            _session.TrackerArrived(_session.FlightId!, await tracking.ReadAsync(_session.FlightId!, default, offBlocks: _session.OffBlocksAt), _now);
            Assert.True(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns)));
            Assert.Null(PressOn(parked, Summary));
            Assert.Null(PressOn(parked, TheEnd));
        }
        Assert.False(_session.TrackerReportProven);
        Assert.True(Flight().Report!.MayBeSent);
        Log(TrackerSign.ReportSending);
        Assert.Null(PressOn(parked, Looks.Empty));
        Assert.Equal((true, true), (_session.TrackerReportProven, Flight().Report is null));
    }

    /// <summary>A window that is empty from the first look on never showed this flight.</summary>
    [Fact]
    public void After_a_restart_behind_the_line_an_empty_window_proves_nothing_and_is_not_looked_at_for_ever()
    {
        var parked = FlownWithTheTrackerOn();
        Assert.Null(PressOn(parked, TheEnd));
        OpenAgain();
        SimThere();
        Log(TrackerSign.ReportSending);
        Assert.True(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns)));
        Assert.Null(PressOn(parked, Looks.Empty));
        Assert.False(_session.TrackerReportProven);
        Assert.False(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 60)));
    }

    [Theory]
    [InlineData(PressResult.NotPressed, false)]
    [InlineData(PressResult.Pressed, false)]
    [InlineData(PressResult.Pressed, true)]
    public void After_wayPoints_own_Submit_the_pilots_report_is_proven_too(PressResult answer, bool again)
    {
        var parked = FlownWithTheTrackerOn(() => Log(TrackerSign.TrackingStarted));
        Assert.Equal(TrackerStep.Complete, PressOn(parked, TheEnd));
        Assert.Equal(TrackerStep.Submit, PressOn(parked, Summary, answer));
        // Longer than wayPoint waits for the proof of its own press.
        Assert.Null(PressOn(parked, Summary));
        Assert.Equal(CommandResult.Ok, _session.DoneAsk(_session.FlightId!, AskId.TrackerComplete, _now));
        Log(TrackerSign.ReportSending);
        if (again)
        {
            // Over its time it is looked at less often, until the log has a new line.
            Assert.Null(PressOn(parked, Summary));
            Assert.True(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 10)));
            Assert.False(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 11)));
            Log(TrackerSign.ReportSending);
            Assert.True(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 11)));
            Assert.Null(PressOn(parked, Summary));
            Assert.True(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 10)));
            Assert.False(_session.TrackerWants(_now, TimeSpan.FromSeconds(_turns + 11)));
        }
        Assert.Null(PressOn(parked, Looks.Empty));
        Assert.True(_session.TrackerReportProven);
    }

    [Fact]
    public void A_flight_the_tracker_shows_under_way_is_neither_refreshed_nor_started_again()
    {
        Stand(p => p, seconds: 60, logged: false);
        string[] Asked() => [.. Flight().Asks.Where(a => a.ClosedAt is null && a.Id is "refreshPegasus" or "startPegasus").Select(a => a.Id)];
        Assert.Equal(["refreshPegasus", "startPegasus"], Asked());
        var under = Look(complete: ControlState.Disabled, cancels: 1, steps: 4, line: FlightMatch.Same);
        Assert.Null(_session.TrackerTurn(_now, TimeSpan.FromSeconds(1), true, true, under.Told(), _session.TrackerLogNow()));
        Assert.Empty(Asked());
    }

    [Fact]
    public void Nothing_is_pressed_for_a_plan_without_a_callsign()
    {
        Stand(p => p with { Callsign = null });
        Assert.Null(_session.TrackedFlight());
    }

    private void Feed(SimSampled last, Func<SimSample, SimSample> change)
    {
        _now = _now.AddSeconds(1);
        _session.Handle(last with { At = _now, Sample = change(last.Sample) });
        _session.Tick(_now);
    }

    /// <summary>Turns a second apart on the completed page; true when one gave a press.</summary>
    private bool Turns(int count)
    {
        var pressed = false;
        for (var i = 0; i < count; i++)
        {
            pressed |= _session.TrackerTurn(
                _now, TimeSpan.FromSeconds(++_turns), true, true, Looks.Completed.Told(), _session.TrackerLogNow()) is not null;
            _why = _session.TrackerWhy() ?? _why;
        }
        return pressed;
    }

    private string? _why;

    [Theory]
    [InlineData(false, TrackerStep.Complete)]
    [InlineData(true, null)]
    [InlineData(null, null)]
    public void The_trackers_window_comes_up_only_where_the_sim_says_that_it_is_on_no_runway(bool? onRunway, TrackerStep? shows)
    {
        Feed(Stand(0), s => s with { OnRunway = onRunway });
        Assert.Null(_session.TrackerTurn(_now, TimeSpan.FromSeconds(++_turns), true, true, new PegasusLook(WindowReach.TrayOnly).Told(), _session.TrackerLogNow()));
        Assert.Equal(shows, _session.TrackerShows());
    }

    [Theory]
    [InlineData("good", null)]
    [InlineData("farAway", "the flight did not end at its planned airport")]
    [InlineData("oneEngineUnread", Cant)]
    [InlineData("rolling", Cant)]
    [InlineData("paused", null)]
    [InlineData("done", null)]
    public void Complete_needs_every_fact_of_the_sim(string what, string? why)
    {
        var last = Stand(what == "farAway" ? 0.2 : 0);
        Feed(last, s => what switch
        {
            "oneEngineUnread" => s with { EnginesRunning = [false, null, null, null] },
            // Not yet "moves", which starts at 2 kt and begins the next flight.
            "rolling" => s with { GroundSpeedKt = 1.5 },
            _ => s,
        });
        if (what == "paused") _session.Handle(new SimPaused(_now, 1));
        if (what == "done") Assert.Equal(CommandResult.Ok, _session.Done(_session.FlightId!, _now, without: true));
        Assert.Equal(what == "good", Turns(15));
        if (what != "good") Assert.Null(_session.Snapshot(_now).Tracker);
        if (why is not null) Assert.Equal(why, _why);
    }

    [Theory]
    [InlineData("a far stand", null, EndKind.Arrived)]
    [InlineData("back at a departure airport beside the destination", Unknown, EndKind.Returned)]
    [InlineData("as near to both", Unknown, EndKind.NotKnown)]
    [InlineData("a departure airport nobody can place", Unknown, EndKind.Arrived)]
    [InlineData("a destination nobody can place", Unknown, EndKind.Arrived)]
    [InlineData("at a neighbour of the destination", Unknown, EndKind.NotKnown)]
    [InlineData("at a neighbour of the destination", Unknown, EndKind.Diverted, "XEXC")]
    [InlineData("at a neighbour of the destination", Unknown, EndKind.Arrived, "XEXB")]
    [InlineData("on the neighbour's runway", null, EndKind.Arrived, "XEXC")]
    [InlineData("on its own runway", null, EndKind.Arrived, "XEXB")]
    public void Risk_4_only_a_flight_known_to_have_ended_at_its_destination_is_completed(string ends, string? why, EndKind kind, string? runwayOf = null)
    {
        const double fourNm = 0.08;
        if (ends == "at a neighbour of the destination" || runwayOf is not null)
        {
            _session.Shutdown(Support.At(0));
            _session = Open(runwayOf: runwayOf, directory: AirportDirectoryTests.Read(AtTheStand), kept: true);
        }
        // It leaves from the planned departure, however near that lies: only the end is judged here.
        var ground = Support.Example().Signals().OfType<SimSampled>().Where(s => s.At <= Support.Example().StartUtc.AddSeconds(2880)).ToList();
        double gate = ground[0].Sample.Longitude!.Value, stand = ground[^1].Sample.Longitude!.Value;
        double? apart = ends switch { "back at a departure airport beside the destination" => 0.01, "as near to both" => fourNm, _ => null };
        var last = Stand(flown: apart is not { } d ? null : s => s with { Longitude = stand + (s.Longitude - stand) * d / (stand - gate) }, plan: p =>
        {
            var there = p.Destination.Lon;
            PlanSummary With(double? from, double? to) => p with { Origin = p.Origin with { Lon = from }, Destination = p.Destination with { Lon = to } };
            return ends switch
            {
                "a far stand" => With(p.Origin.Lon, there + 0.06),
                "on the neighbour's runway" or "on its own runway" => p,
                "back at a departure airport beside the destination" => With(there, there + fourNm),
                "as near to both" => With(there - fourNm, there + fourNm),
                "a departure airport nobody can place" => With(null, there),
                "a destination nobody can place" => With(p.Origin.Lon, null),
                _ => With(p.Origin.Lon, there + fourNm),
            };
        });
        Feed(last, s => s);
        Assert.Equal(why is null, Turns(15));
        // Known to be elsewhere it is not over, and nothing is told of its report yet.
        var stays = kind is EndKind.Returned or EndKind.Diverted;
        Assert.Equal((stays, stays), (Flight().Status == FlightStatus.Open, Flight().StaysOpen is not null));
        if (why is not null && !stays) Assert.Equal(why, _why);
        Assert.Equal(why is not null && !stays, Flight().Report?.Held is not null);
        var id = _session.FlightId!;
        if (stays)
        {
            var starts = _store.Load(id)!.State.Starts!.Tools;
            Assert.NotEmpty(starts);
            Assert.DoesNotContain(starts, t => t.State == "waiting");
            var callsign = Flight().Plan!.Callsign;
            Assert.Equal(CommandResult.Ok, _session.End(id, _now));
            void Named()
            {
                var told = _session.Snapshot(_now);
                Assert.Equal((id, callsign, true), (told.UnsentReportFlight, told.UnsentReport, told.UnsentReportElsewhere));
            }
            Named();
            if (kind == EndKind.Diverted)
            {
                OpenAgain();
                Named();
            }
        }
        var end = stays ? _store.Load(id)!.State.End! : End();
        Assert.Equal((kind, why is null || stays, runwayOf), (end.Kind, end.Final, end.LandedOn));
    }

    /// <summary>An airport where the example flight parks.</summary>
    private const string AtTheStand = "# example\n# countries\nXA\tExampleland\n# airports\nXEXC\t\tExample Field\tExampleton\tXA\t-35\t-20.965\tM\n";

    private const string Unknown = "wayPoint doesn't know where the flight ended";

    [Fact]
    public void Flown_on_to_the_destination_after_a_landing_elsewhere_the_report_is_the_pilots()
    {
        const double on = 0.2;
        _setup = _setup with { SubmitReport = true };
        _session.Shutdown(Support.At(0));
        _session = Open(directory: AirportDirectoryTests.Read(AtTheStand));
        var last = Stand(on);
        Assert.NotNull(Flight().StaysOpen);
        for (var i = 0; i < 10; i++) Feed(last, s => s with { GroundSpeedKt = 10, EnginesRunning = [true, true, null, null] });
        for (var i = 1; i <= 120; i++)
            Feed(last, s => s with { OnGround = false, AltitudeFt = 5000, PressureAltitudeFt = 5000, HeightAboveGroundFt = 4500, GroundSpeedKt = 290, EnginesRunning = [true, true, null, null], Longitude = s.Longitude + on * i / 120 });
        for (var i = 0; i < 10; i++) Feed(last, s => s with { GroundSpeedKt = 30, EnginesRunning = [true, true, null, null], Longitude = s.Longitude + on });
        for (var i = 0; i < 10; i++) Feed(last, s => s with { Longitude = s.Longitude + on });
        Assert.Equal(FlightStatus.Completed, Flight().Status);
        _session.TrackerArrived(_session.TrackerWatch()!, new(true, [TrackerSign.Completed]), _now);
        Assert.False(Turns(15));
        Assert.Equal("This flight landed elsewhere first, so wayPoint sends no report. Send it in Pegasus yourself.", Flight().Report!.Held);
    }

    [Theory]
    [InlineData("on the taxi in", false)]
    [InlineData("from the stand", false)]
    [InlineData("through the air", false)]
    [InlineData("over a restart", false)]
    [InlineData("over two restarts", false)]
    [InlineData("until between two restarts", false)]
    [InlineData("seen only after a restart", false)]
    [InlineData("unseen, while wayPoint was closed", false)]
    [InlineData("never", true)]
    [InlineData("before the take-off", true)]
    [InlineData("to another stand", true)]
    [InlineData("to another stand, over a restart", true)]
    public void Slewed_to_the_destination_after_a_landing_elsewhere_the_report_is_the_pilots(string slews, bool sends)
    {
        _setup = _setup with { SubmitReport = true };
        _now = Support.Example().StartUtc.AddSeconds(-90);
        OpenAgain();
        double on = sends ? 0 : 0.2, moves = slews switch { "never" or "before the take-off" => 0, "to another stand" or "to another stand, over a restart" => 0.01, _ => on };
        var read = 0;
        var last = Stand(p => p with { Destination = p.Destination with { Lon = p.Destination.Lon + on } },
            // A restart reads the plan from its text again.
            raw: r => on > 0 ? r.Replace("\"-20.965000\"", "\"-20.765000\"") : r, seconds: 2700, flown: s => slews == "before the take-off" ? s with { Slew = read++ < 60 } : s);
        Assert.Equal((FlightStage.TaxiIn, true), (_session.Snapshot(_now).Stage.Id, last.Sample.OnGround));
        SimSampled Parked(double by) => last with { Sample = last.Sample with { GroundSpeedKt = 0, ParkingBrakeSet = true, EnginesRunning = [false, false, null, null], Longitude = last.Sample.Longitude + by } };
        if (slews == "from the stand") Seconds(Parked(0), 15);
        void Restart()
        {
            OpenAgain();
            Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, _now));
            SimThere();
        }
        for (var i = 1; moves > 0 && i <= 300; i++)
        {
            if (i == 1 && slews is "seen only after a restart" or "unseen, while wayPoint was closed")
            {
                Restart();
                i = 300;
            }
            if (slews.StartsWith("unseen", StringComparison.Ordinal)) break;
            var held = slews != "until between two restarts" || i <= 150;
            Feed(slews == "from the stand" ? Parked(0) : last, s => s with { Slew = held, Longitude = s.Longitude + moves * i / 300, OnGround = slews != "through the air" || i is < 60 or > 240 });
            if ((i == 100 && slews.Contains("restart", StringComparison.Ordinal)) || (i == 200 && slews == "over two restarts")) Restart();
            if (slews != "until between two restarts" || i != 151) continue;
            Restart();
            break;
        }
        var parked = Parked(moves);
        Seconds(parked, 15);
        Log(TrackerSign.Completed);
        Seconds(parked, 15);
        Assert.Equal(sends ? TrackerStep.Complete : null, PressOn(parked, TheEnd));
        Assert.Equal(sends ? null : slews == "from the stand" ? "This flight did not end at its planned airport, so wayPoint sends no report. Finish it in Pegasus yourself." : "This flight landed elsewhere first, so wayPoint sends no report. Send it in Pegasus yourself.", Flight().Report?.Held);
        Assert.Equal(sends, End() is { Kind: EndKind.Arrived, Final: true });
    }

    [Theory]
    [InlineData("lifted, engines off", true)]
    [InlineData("lifted, engines running", true)]
    [InlineData("let go above the ground", true)]
    [InlineData("let go in the air, and flies on", false)]
    [InlineData("lifted, and away from the departure", false)]
    [InlineData("on the ground, a gap, one reading in the air", false)]
    [InlineData("on the ground, a gap, on the ground, in the air", false)]
    public void Slew_at_the_departures_stand_is_none_after_the_take_off(string how, bool sends)
    {
        _setup = _setup with { SubmitReport = true };
        _now = Support.Example().StartUtc.AddSeconds(-90);
        OpenAgain();
        var t = 4;
        SimSample? Read(SimSample s)
        {
            t++;
            var up = s with { OnGround = false, AltitudeFt = s.AltitudeFt + 300 - t };
            return how switch
            {
                "lifted, engines off" => t is >= 60 and < 75 ? up with { Slew = true } : s,
                "lifted, engines running" => t is >= 155 and < 170 ? up with { Slew = true } : s,
                // It falls for longer than a take-off takes to be confirmed, and bounces.
                "let go above the ground" => t is >= 150 and < 167 or 169 ? up with { Slew = t < 160 } : s,
                "let go in the air, and flies on" => t is >= 150 and < 170 ? up with { Slew = t < 160, GroundSpeedKt = t > 161 ? 60 : 0 } : s,
                "lifted, and away from the departure" => t is >= 20 and < 120 ? up with { Slew = true, Longitude = s.Longitude + 0.15 * Math.Sin((t - 20) * Math.PI / 100) } : s,
                _ => t is >= 60 and < 65 ? s with { Slew = true } : t is >= 65 and < 80 ? null : t is >= 80 and < 85 ? (how.EndsWith("one reading in the air", StringComparison.Ordinal) ? t == 80 : t > 81) ? up with { Slew = true } : s with { Slew = true } : s,
            };
        }
        var parked = Stand(p => p, flown: Read);
        Assert.Equal(sends ? TrackerStep.Complete : null, PressOn(parked, TheEnd));
        if (!sends) StillYours("Slew was on after the take-off, so wayPoint sends no report. Send it in Pegasus yourself.");
        else Assert.Equal((null, null), (_store.Load(_session.FlightId!)!.State.ReportMarks, _store.Load(_session.FlightId!)!.State.FirstLanding));
    }

    [Theory]
    [InlineData("down", "Slew was on after the take-off")]
    [InlineData("and flown on before the restart", "Slew was on after the take-off")]
    [InlineData("down, marked by an older version", "Slew was on at the touchdown")]
    [InlineData("not", null)]
    public void Slewed_over_a_restart_in_the_air_the_report_is_the_pilots(string how, string? held)
    {
        _setup = _setup with { SubmitReport = true };
        var example = Support.Example();
        var parked = example.Signals().OfType<SimSampled>().Last(s => s.At <= example.StartUtc.AddSeconds(2880));
        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        var last = Stand(p => p, seconds: 2600);
        for (var i = 0; i < 10; i++) Feed(last, s => s with { Slew = held is not null && (how == "down" || (how.StartsWith("and", StringComparison.Ordinal) && i < 5)), Latitude = s.Latitude + i * 1e-4 });
        Assert.Equal(how == "down" || how.StartsWith("and", StringComparison.Ordinal), _store.Load(_session.FlightId!)!.State.ReportMarks?.Slewed is { LandedElsewhere: false });
        OpenAgain(() =>
        {
            if (!how.EndsWith("version", StringComparison.Ordinal)) return;
            using var file = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_folder.Db};Pooling=False");
            file.Open();
            using var command = file.CreateCommand();
            command.CommandText = "UPDATE flights SET detector_state = json_set(detector_state, '$.ReportMarks', json('{\"SlewedDown\":true}'))";
            Assert.Equal(1, command.ExecuteNonQuery());
        });
        Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, _now));
        SimThere();
        Seconds(parked, 15);
        Log(TrackerSign.Completed);
        Assert.Equal(held is null ? TrackerStep.Complete : null, PressOn(parked, TheEnd));
        if (held is not null) StillYours($"{held}, so wayPoint sends no report. Send it in Pegasus yourself.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Found_at_the_destination_with_slew_on_the_report_is_the_pilots(bool restarted)
    {
        _setup = _setup with { SubmitReport = true };
        var example = Support.Example();
        var parked = example.Signals().OfType<SimSampled>().Last(s => s.At <= example.StartUtc.AddSeconds(2880));
        _now = example.StartUtc.AddSeconds(-90);
        OpenAgain();
        Stand(p => p, seconds: 30);
        if (restarted)
        {
            OpenAgain();
            _now = _now.AddSeconds(900);
            if (Flight().Status == FlightStatus.Interrupted) Assert.Equal(CommandResult.Ok, _session.Resume(_session.FlightId!, _now));
            SimThere();
        }
        else _now = _now.AddSeconds(900);
        for (var i = 0; i < 3; i++) Feed(parked, s => s with { Slew = true });
        Assert.NotNull(_store.Load(_session.FlightId!)!.State.ReportMarks?.Slewed);
        Seconds(parked, 30);
        Log(TrackerSign.Completed);
        Assert.Null(PressOn(parked, TheEnd));
        Assert.Null(PressOn(parked, Summary));
    }

    [Fact]
    public void An_airport_of_the_plans_read_after_the_first_look_still_holds_the_report_back()
    {
        var last = Stand(p => p with { Destination = p.Destination with { Lon = p.Destination.Lon + 0.08 } },
            raw => raw.Replace("\"icao_code\": \"XEXC\",", "\"icao_code\": \"XEXC\", \"pos_lat\": \"-35.000000\", \"pos_long\": \"-20.965000\","));
        Feed(last, s => s);
        Assert.False(Turns(3));
        Assert.NotNull(_session.Snapshot(_now).Tracker);
        Assert.False(Turns(15));
        Assert.Equal("wayPoint doesn't know where the flight ended", _why);
        Assert.Equal((EndKind.NotKnown, null, false), (End().Kind, End().Airport, End().Final));
    }

    /// <summary>K28.4: the pilot's own file says the brake is set, and the sim does not: Complete is not pressed, as without the file.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_brake_only_the_pilots_own_file_says_is_set_allows_no_press(bool withFile)
    {
        using var data = new TempFolder();
        var own = new WayPoint.Core.Plugins.OwnProfiles(data.Path, Plugins.TestPlugin.Started([]).Registry);
        Directory.CreateDirectory(own.Folder);
        File.WriteAllText(Path.Combine(own.Folder, "example.json"), Plugins.OwnProfilesTests.Example);
        own.Read();
        own.Use([new("example.json", own.Files[0].Sha256!)]);
        if (withFile) _session.AircraftProfiles = new(own.InUse);
        var last = Stand(0);
        SimSample Said(SimSample s) => s with { AtcModel = "XTWN", AircraftTitle = "Example Twin", ParkingBrakeSet = null, Declared = own.Variables.ToDictionary(v => v.Key, _ => 1d) };
        Feed(last, Said);
        // The page shows the file's, in the place of the "off" the flight ended with.
        Assert.Equal(withFile, _session.Snapshot(_now).Values["autopilot"].Value);
        Assert.False(Turns(15));
        // The sim's own 1 is what it waited for.
        Feed(last, s => Said(s) with { ParkingBrakeSet = true });
        Assert.True(Turns(15));
    }

    [Fact]
    public void Leave_it_to_me_for_another_flight_is_refused()
    {
        var last = Stand(0);
        Feed(last, s => s);
        Assert.False(Turns(3));
        Assert.Equal(CommandResult.TrackerOver, _session.LeaveTracker("another", 1));
        Assert.NotNull(_session.Snapshot(_now).Tracker);
        Assert.Equal(CommandResult.Ok, _session.LeaveTracker(_session.FlightId!, 1));
    }
}
