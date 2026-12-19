using WayPoint.Core.Pegasus;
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
        private readonly HashSet<PegasusStep> _pressed = [];
        public readonly PegasusHandling Handling;
        public PegasusFacts Facts;
        public double Now;
        /// <summary>False leaves a press out, unanswered.</summary>
        public bool Answers = true;
        public PegasusFacts Seen => Facts with { LogAtLook = Facts.Log };
        public readonly List<PegasusStep> Presses = [];

        public Run(PegasusFacts facts, PegasusNames? names = null)
        {
            Facts = facts;
            Handling = new(Id, names ?? Proven, _pressed.Contains);
        }

        public PegasusStep? Turn(PegasusLook? look, double seconds = 1)
        {
            Now += seconds;
            var at = TimeSpan.FromSeconds(Now);
            var given = Handling.Step(Facts with { Look = look, LogAtLook = Facts.Log }, at);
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

        public string? Note => Handling.Words.Note;

        /// <summary>Looks until <paramref name="step"/> is pressed, at most <paramref name="max"/> turns.</summary>
        public bool Until(PegasusStep step, PegasusLook look, int max = 15)
        {
            for (var i = 0; i < max && !Presses.Contains(step); i++) Turn(look);
            return Presses.Contains(step);
        }

        /// <summary>Refresh and Next pressed, the booking page next.</summary>
        public void ToTheBookingPage()
        {
            Assert.True(Until(PegasusStep.Refresh, Empty));
            Assert.True(Until(PegasusStep.Next, Pilot()));
        }
    }

    private static readonly PegasusLogFacts Log = new(true, false, 0, 0, 0);

    private static PegasusFacts Prepare => new(
        Submits: false, Booked: true, Running: true, SimRunning: true, SimGone: false, Unmoved: true, OnStand: false,
        AtOrigin: true, AtDestination: false, OnGround: true, StoodStill: true, EnginesOff: true, BrakeSet: true,
        Log, ScreenSeen: true, Look: null, LogAtLook: null)
    { RefreshAsk = true, StartAsk = true, CompleteAsk = false, Destination = "XEXB" };

    private static PegasusFacts Stand => Prepare with
    {
        Unmoved = false, OnStand = true, AtOrigin = false, AtDestination = true, Log = Log with { Completed = true },
        RefreshAsk = false, StartAsk = false, CompleteAsk = true,
    };

    private const string NotAsKnown = "Pegasus's window isn't as wayPoint knows it, so it pressed nothing.";
    private const string Brake = "wayPoint can't tell that the parking brake is set, so it pressed nothing.";
    private const string Sim = "wayPoint can't tell the sim's state, so it pressed nothing.";

    [Fact]
    public void Unproven_names_are_never_pressed()
    {
        var run = new Run(Prepare with { StartAsk = false }, Unknown);
        run.Turns(Empty, 3);
        Assert.Empty(run.Presses);
        Assert.Equal((AskId.RefreshPegasus, "wayPoint doesn't know Pegasus's refresh button yet, so it pressed nothing."),
            (run.Handling.Words.Ask, run.Note));
        // The window is still read while the ask is open: the pilot's own refresh shows the booking.
        Assert.True(run.Handling.Wants(run.Facts, TimeSpan.FromSeconds(100)));
        run.Facts = run.Facts with { RefreshAsk = false, StartAsk = true };
        run.Turns(Booking, 3);
        Assert.Empty(run.Presses);
        Assert.Equal((AskId.StartPegasus, "wayPoint doesn't know Pegasus's start button yet, so it pressed nothing."),
            (run.Handling.Words.Ask, run.Note));

        // Continue and Next are told when the step before them is not in the way.
        PegasusNames Without(PegasusControl control, string name) =>
            Proven with { Controls = [.. Proven.Controls.Where(c => c.Control != control), new(control, name, false)] };
        var cont = new Run(Prepare with { StartAsk = false }, Without(PegasusControl.Continue, "Continue"));
        cont.Turns(Notice, 3);
        Assert.Empty(cont.Presses);
        Assert.Equal("wayPoint doesn't know Pegasus's Continue button yet, so it pressed nothing.", cont.Note);
        var next = new Run(Prepare with { RefreshAsk = false }, Without(PegasusControl.Next, "Next"));
        next.Turns(Pilot(), 15);
        Assert.Empty(next.Presses);
        Assert.Equal("wayPoint doesn't know Pegasus's Next button yet, so it pressed nothing.", next.Note);
    }

    [Fact]
    public void ControlOf_maps_every_step_and_never_falls_back_to_Submit()
    {
        var controls = Enum.GetValues<PegasusStep>().Select(PegasusHandling.ControlOf).ToList();
        Assert.Equal(controls.Count, controls.Distinct().Count());
        Assert.Equal(PegasusControl.Continue, PegasusHandling.ControlOf(PegasusStep.Continue));
        Assert.Equal(PegasusControl.Next, PegasusHandling.ControlOf(PegasusStep.Next));
        Assert.Throws<ArgumentOutOfRangeException>(() => PegasusHandling.ControlOf((PegasusStep)99));
    }

    [Fact]
    public void A_null_name_marked_proven_is_still_not_proven() =>
        Assert.False(new PegasusNames([new(PegasusControl.Refresh, null, true)], "Cancel", "a", "b").Proven(PegasusControl.Refresh));

    [Fact]
    public void With_shipped_names_continue_refresh_next_and_start_are_each_counted_down_and_pressed_once()
    {
        var run = new Run(Prepare);
        var round = 0;
        foreach (var (step, look) in new[]
        {
            (PegasusStep.Continue, Notice), (PegasusStep.Refresh, Empty), (PegasusStep.Next, Pilot()), (PegasusStep.Start, Booking),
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
        }
        Assert.Equal([PegasusStep.Continue, PegasusStep.Refresh, PegasusStep.Next, PegasusStep.Start], run.Presses);
        Assert.True(run.Handling.BookingShows);
        Assert.Equal("wayPoint pressed start and waits for tracking.", run.Note);
        run.Facts = run.Facts with { Log = Log with { Tracked = 1 } };
        run.Turns(Booking, 3);
        Assert.Equal(4, run.Presses.Count);
        Assert.Null(run.Note);
    }

    [Fact]
    public void Without_the_notice_continue_is_never_pressed()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        Assert.True(run.Until(PegasusStep.Start, Booking));
        Assert.DoesNotContain(PegasusStep.Continue, run.Presses);
    }

    [Fact]
    public void A_notice_after_continue_was_used_stops_with_notice_again()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(PegasusStep.Continue, Notice));
        run.Turns(Empty, 2);
        run.Turns(Notice, 2);
        Assert.Equal("Pegasus shows its notice again, and wayPoint presses Continue only once.", run.Note);
        Assert.Equal([PegasusStep.Continue], run.Presses);
        run.Turns(Notice, 30);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void A_notice_that_stays_after_continue_stops_continue()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(PegasusStep.Continue, Notice));
        run.Turns(Notice, 35);
        Assert.Equal("Pegasus shows its notice again, and wayPoint presses Continue only once.", run.Note);
    }

    [Fact]
    public void No_FlightView_within_20_s_after_refresh_stops_refresh()
    {
        var run = new Run(Prepare with { StartAsk = false });
        Assert.True(run.Until(PegasusStep.Refresh, Empty));
        run.Turns(Empty, 18);
        Assert.Equal("wayPoint pressed refresh and waits for your booking to show.", run.Note);
        run.Turns(Empty, 3);
        Assert.Equal("wayPoint pressed refresh, but Pegasus opened no booking.", run.Note);
        Assert.Single(run.Presses);
    }

    [Fact]
    public void A_booking_listed_already_gets_one_refresh_and_the_chain_goes_on()
    {
        var run = new Run(Prepare);
        run.Turn(Card());
        Assert.Equal(("refresh", 10), (run.Handling.View!.Step, run.Handling.View.SecondsLeft));
        Assert.True(run.Until(PegasusStep.Refresh, Card()));
        Assert.True(run.Until(PegasusStep.Next, Pilot()));
        Assert.True(run.Until(PegasusStep.Start, Booking));
        Assert.Equal([PegasusStep.Refresh, PegasusStep.Next, PegasusStep.Start], run.Presses);
    }

    [Fact]
    public void A_listed_booking_that_stays_shut_is_the_pilots_to_click_and_the_chain_goes_on()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(PegasusStep.Refresh, Card()));
        run.Turns(Card(), 25);
        Assert.Equal((AskId.RefreshPegasus, "Your booking is listed in Pegasus but did not open. Click it there and wayPoint goes on."),
            (run.Handling.Words.Ask, run.Note));
        run.Turns(Card(), 30);
        Assert.Single(run.Presses);
        Assert.True(run.Until(PegasusStep.Next, Pilot()));
        Assert.True(run.Until(PegasusStep.Start, Booking));
        Assert.Equal([PegasusStep.Refresh, PegasusStep.Next, PegasusStep.Start], run.Presses);
    }

    [Theory]
    [InlineData(BookingMatch.Unknown)]
    [InlineData(BookingMatch.Differs)]
    public void A_listed_booking_that_is_not_known_as_this_flights_is_left_alone(BookingMatch listed)
    {
        var run = new Run(Prepare);
        run.Turns(Card(listed), 20);
        Assert.Empty(run.Presses);
        Assert.Equal("wayPoint can't tell that your booking shows in Pegasus, so it pressed nothing.", run.Note);
    }

    [Fact]
    public void A_flight_view_without_this_flights_line_stops_refresh_with_cant_tell_at_20_s()
    {
        var run = new Run(Prepare with { StartAsk = false });
        Assert.True(run.Until(PegasusStep.Refresh, Empty));
        var unknown = Pilot(BookingMatch.Unknown);
        run.Turns(unknown, 18);
        Assert.Equal("wayPoint pressed refresh and waits for your booking to show.", run.Note);
        run.Turns(unknown, 3);
        Assert.Equal("wayPoint can't tell that Pegasus loaded this flight's booking, so it pressed nothing more.", run.Note);
    }

    [Fact]
    public void A_flight_view_seen_before_its_user_line_does_not_stop_next_while_refresh_waits()
    {
        var run = new Run(Prepare);
        Assert.True(run.Until(PegasusStep.Refresh, Empty));
        run.Turns(Pilot(BookingMatch.Unknown), 3);
        Assert.DoesNotContain(PegasusStep.Next, run.Presses);
        Assert.Equal("wayPoint pressed refresh and waits for your booking to show.", run.Note);
        Assert.True(run.Until(PegasusStep.Next, Pilot()));
    }

    private const string Differs = "The booking Pegasus loaded isn't this flight's callsign and route, so wayPoint pressed nothing more.";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_user_line_that_differs_stops_every_prepare_step_and_presses_nothing_more(bool afterTheRefresh)
    {
        var run = new Run(Prepare);
        if (afterTheRefresh) Assert.True(run.Until(PegasusStep.Refresh, Empty));
        run.Turns(Pilot(BookingMatch.Differs), 15);
        Assert.Equal(afterTheRefresh ? [PegasusStep.Refresh] : [], run.Presses);
        Assert.Equal(Differs, run.Note);
        run.Facts = run.Facts with { RefreshAsk = false };
        run.Turns(Pilot(BookingMatch.Differs), 3);
        Assert.Equal((AskId.StartPegasus, Differs), (run.Handling.Words.Ask, run.Note));
        run.Turns(Pilot(), 20);
        Assert.Equal(afterTheRefresh ? [PegasusStep.Refresh] : [], run.Presses);
    }

    [Fact]
    public void A_select_page_with_the_refresh_ask_closed_is_waited_on_and_never_stopped()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Empty, 40);
        Assert.Empty(run.Presses);
        Assert.Null(run.Note);
        // The pilot's own refresh shows the booking.
        Assert.True(run.Until(PegasusStep.Next, Pilot()));
    }

    [Theory]
    [InlineData(BookingMatch.Differs, Differs)]
    [InlineData(BookingMatch.Unknown, "wayPoint can't tell that Pegasus loaded this flight's booking, so it pressed nothing more.")]
    public void Booking_fields_that_differ_or_cant_be_told_stop_start(BookingMatch fields, string note)
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Start(fields: fields), 15);
        Assert.DoesNotContain(PegasusStep.Start, run.Presses);
        Assert.Equal(note, run.Note);
    }

    [Fact]
    public void A_user_line_that_cant_be_told_stops_next()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Pilot(BookingMatch.Unknown), 15);
        Assert.Empty(run.Presses);
        Assert.Equal("wayPoint can't tell that Pegasus loaded this flight's booking, so it pressed nothing more.", run.Note);
    }

    [Fact]
    public void Start_flight_disabled_past_the_tracking_wait_stops_with_no_sim()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Turns(Start(start: ControlState.Disabled), 55);
        Assert.DoesNotContain(PegasusStep.Start, run.Presses);
        Assert.Null(run.Note);
        run.Turns(Start(start: ControlState.Disabled), 10);
        Assert.Equal("Pegasus hasn't found the sim, so wayPoint didn't press Start Flight.", run.Note);
    }

    [Fact]
    public void Start_waits_for_ReadyToStart_and_a_countdown_is_stopped_when_it_fails()
    {
        var run = new Run(Prepare);
        run.ToTheBookingPage();
        run.Facts = Prepare with { StoodStill = false };
        run.Turns(Booking, 30);
        Assert.Null(run.Handling.View);
        Assert.DoesNotContain(PegasusStep.Start, run.Presses);
        run.Facts = Prepare;
        run.Turns(Booking, 4);
        Assert.NotNull(run.Handling.View);
        run.Facts = Prepare with { StoodStill = false };
        run.Turn(Booking);
        Assert.Null(run.Handling.View);
        Assert.Equal("wayPoint can't tell the sim's state, so it pressed nothing.", run.Note);
    }

    [Fact]
    public void An_unknown_page_stops_the_current_step_but_a_transition_after_a_press_is_waited_on()
    {
        var other = Look(view: PegasusView.Other, cancels: 1);
        var stopped = new Run(Prepare with { StartAsk = false });
        stopped.Turns(other, 2);
        Assert.Empty(stopped.Presses);
        Assert.Equal(NotAsKnown, stopped.Note);

        var waits = new Run(Prepare with { StartAsk = false });
        Assert.True(waits.Until(PegasusStep.Refresh, Empty));
        waits.Turns(other, 10);
        Assert.Equal("wayPoint pressed refresh and waits for your booking to show.", waits.Note);
        waits.Turns(Pilot(), 2);
        Assert.Null(waits.Note);
        Assert.True(waits.Handling.BookingShows);
    }

    [Fact]
    public void A_matching_booking_already_loaded_closes_refresh_without_a_press()
    {
        var run = new Run(Prepare with { RefreshAsk = false });
        run.Turns(Pilot(), 3);
        Assert.True(run.Handling.BookingShows);
        Assert.DoesNotContain(PegasusStep.Refresh, run.Presses);
        var never = new Run(Prepare);
        never.Turns(Pilot(), 3);
        Assert.True(never.Handling.BookingShows);
        Assert.Empty(never.Presses);
        Assert.Null(never.Note);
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
    [InlineData(PegasusStep.Continue, 0)]
    [InlineData(PegasusStep.Refresh, 1)]
    [InlineData(PegasusStep.Next, 2)]
    [InlineData(PegasusStep.Start, 3)]
    public void Leave_it_to_me_works_for_every_step(PegasusStep step, int index)
    {
        var run = new Run(Prepare);
        var pages = new[] { Notice, Empty, Pilot(), Booking };
        for (var i = 0; i < index; i++) Assert.True(run.Until(new[] { PegasusStep.Continue, PegasusStep.Refresh, PegasusStep.Next }[i], pages[i]));
        run.Turns(pages[index], 3);
        var view = run.Handling.View!;
        Assert.Equal(step.ToString().ToLowerInvariant(), view.Step);
        Assert.True(run.Handling.Leave(view.Round));
        run.Turns(pages[index], 20);
        Assert.DoesNotContain(step, run.Presses);
        Assert.Equal("You took this over. wayPoint presses nothing more.", run.Note);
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
        Assert.True(failed.Until(PegasusStep.Start, Booking));
        failed.Turns(Booking, 2);
        failed.Facts = failed.Facts with { Log = Log with { StartsFailed = 1 } };
        failed.Turns(Booking, 2);
        Assert.Equal("Pegasus says the flight could not be started.", failed.Note);

        var silent = new Run(Prepare);
        silent.ToTheBookingPage();
        Assert.True(silent.Until(PegasusStep.Start, Booking));
        silent.Turns(Booking, 70);
        Assert.Equal("wayPoint pressed start, but saw no tracking.", silent.Note);
        Assert.Equal([PegasusStep.Refresh, PegasusStep.Next, PegasusStep.Start], silent.Presses);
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
        Assert.Equal([PegasusStep.Complete], run.Presses);
        Assert.Null(run.Handling.View);
        run.Turns(Completed, 9);
        Assert.Single(run.Presses);
        run.Turns(Completed, 3);
        Assert.Equal("wayPoint pressed Complete Flight, but saw no summary.", run.Note);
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
        Assert.Equal("wayPoint waits for an open, unlocked screen before it presses.", run.Note);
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
        "elsewhere", "whereUnknown", "brake", "logUnreadable", "notCompleted", "disabled", "missing", "two", "question",
        "unknownButton", "tray", "cantRead", "elevated", "otherPlace");

    private static (PegasusFacts, PegasusLook, string) Fault(string name) => name switch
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
        "elsewhere" => (Stand with { AtDestination = false }, Completed, "You are not at XEXB, so wayPoint pressed nothing."),
        "whereUnknown" => (Stand with { AtDestination = null }, Completed, Sim),
        "brake" => (Stand with { BrakeSet = null }, Completed, Brake),
        "logUnreadable" => (Stand with { Log = Stand.Log with { Readable = false } }, Completed, "Pegasus's log doesn't say the flight is completed, so wayPoint pressed nothing."),
        "notCompleted" => (Stand with { Log = Stand.Log with { Completed = false } }, Completed, "Pegasus's log doesn't say the flight is completed, so wayPoint pressed nothing."),
        "disabled" => (Stand, Look(complete: ControlState.Disabled, cancels: 1), NotAsKnown),
        "missing" => (Stand, Look(cancels: 1), NotAsKnown),
        "two" => (Stand, Look(complete: ControlState.Several, cancels: 1), NotAsKnown),
        "question" => (Stand, Look(complete: ControlState.Enabled, cancels: 1, question: true), NotAsKnown),
        "unknownButton" => (Stand, Look(complete: ControlState.Enabled, cancels: 1, other: 1), NotAsKnown),
        "tray" => (Stand, new(WindowReach.TrayOnly), "Pegasus has no open window, so wayPoint pressed nothing."),
        "cantRead" => (Stand, new(WindowReach.CantRead), "wayPoint can't read Pegasus's window, so it pressed nothing."),
        "elevated" => (Stand, new(WindowReach.Elevated), "Pegasus runs as administrator, so wayPoint pressed nothing."),
        _ => (Stand, new(WindowReach.OtherPlace), "Pegasus runs from another folder, so wayPoint pressed nothing."),
    };

    [Theory]
    [MemberData(nameof(Guards))]
    public void A_guard_that_fails_before_the_countdown_presses_nothing(string name)
    {
        var (facts, look, note) = Fault(name);
        var run = new Run(facts);
        run.Turns(look, 75);
        Assert.Empty(run.Presses);
        Assert.Equal(note, run.Note);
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
        Assert.Equal(note, run.Note);
        run.Facts = Stand;
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
    }

    [Theory]
    [InlineData("brake")]
    [InlineData("notCompleted")]
    [InlineData("disabled")]
    [InlineData("simPaused")]
    public void What_is_only_not_yet_met_is_waited_for_from_the_stand(string name)
    {
        var (facts, look, _) = Fault(name);
        var run = new Run(facts);
        run.Turns(look, 30);
        Assert.Null(run.Note);
        run.Facts = Stand;
        run.Turns(Completed, 11);
        Assert.Equal([PegasusStep.Complete], run.Presses);
    }

    [Fact]
    public void A_changed_window_stops_the_countdown()
    {
        var run = new Run(Stand);
        run.Turns(Completed, 5);
        run.Turn(Look(complete: ControlState.Enabled, cancels: 1, window: "w2"));
        run.Turns(Completed, 20);
        Assert.Empty(run.Presses);
        Assert.Equal(NotAsKnown, run.Note);
    }

    /// <summary>Complete pressed and its summary seen.</summary>
    private static Run Summarised(bool submits = true, int sentBefore = 0)
    {
        var run = new Run(Stand with { Submits = submits, Log = Stand.Log with { Sent = sentBefore } });
        run.Turns(Completed, 11);
        run.Turn(Summary);
        return run;
    }

    [Fact]
    public void Without_the_second_switch_the_report_is_left_to_the_pilot()
    {
        var run = Summarised(submits: false);
        run.Turns(Summary, 20);
        Assert.Equal([PegasusStep.Complete], run.Presses);
        Assert.Equal((AskId.CompletePegasus, "Send your report in Pegasus"), (run.Handling.Words.Ask, run.Handling.Words.Title));
        Assert.False(run.Handling.Words.HoldsReport);
    }

    private static Run Submitted(int sentBefore = 0)
    {
        var run = Summarised(sentBefore: sentBefore);
        run.Turns(Summary, 11);
        Assert.Equal([PegasusStep.Complete, PegasusStep.Submit], run.Presses);
        Assert.True(run.Handling.Words.HoldsReport);
        return run;
    }

    private const string Unproven = "Can't tell if the report went through. Look in Pegasus.";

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
                run.Handling.Step(sent with { Look = Empty, LogAtLook = run.Facts.Log }, TimeSpan.FromSeconds(run.Now));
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
        Assert.Equal(Unproven, run.Note);
        Assert.True(run.Handling.Words.HoldsReport);
        // Nothing tells the pilot to submit a second time.
        Assert.Equal((null, LookFirst), (run.Handling.Words.Title, run.Handling.Words.Line));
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
        Assert.Equal([PegasusStep.Complete], run.Presses);
        if (what is "comment" or "unreadableField") Assert.Equal("There is a comment in Pegasus, so wayPoint left Submit to you.", run.Note);
        // The send title only while the summary was last seen open.
        Assert.Equal("Send your report in Pegasus", run.Handling.Words.Title);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    private const string LookFirst = "Look in Pegasus before you press anything there.";
    private const string TakenBack = "wayPoint took the press back, so it pressed nothing.";

    public static TheoryData<string> SubmitGuards => new(
        "simPaused", "simUnknown", "simGone", "moving", "airborne", "engine", "elsewhere", "disabled", "missing", "two", "tray");

    private static (PegasusFacts, PegasusLook, string) SubmitFault(string name)
    {
        PegasusLook Submit(ControlState state) => Look(submit: state, cancels: 1, fields: 1, empty: true);
        var (facts, look, note) = name switch
        {
            "disabled" => (Stand, Submit(ControlState.Disabled), NotAsKnown),
            "missing" => (Stand, Submit(ControlState.Missing), NotAsKnown),
            "two" => (Stand, Submit(ControlState.Several), NotAsKnown),
            "tray" => Fault(name),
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
            // "Press Submit there" only if the look that stopped it showed the summary.
            Assert.Equal(name != "tray" && name != "missing", run.Handling.Words.Title is not null);
            run.Facts = Stand with { Submits = true };
            run.Turns(Summary, 20);
            Assert.Equal([PegasusStep.Complete], run.Presses);
            Assert.Equal(note, run.Note);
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
        Assert.Equal([PegasusStep.Refresh, PegasusStep.Next], run.Presses);
        run.Facts = Prepare;
        Assert.True(run.Until(PegasusStep.Start, Booking));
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
        Assert.DoesNotContain(PegasusStep.Start, run.Presses);
        Assert.Equal(again, run.Until(PegasusStep.Start, Booking));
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
        Assert.DoesNotContain(PegasusStep.Start, run.Presses);
    }

    [Theory]
    [InlineData("disabled", 70)]
    [InlineData("missing", 1)]
    [InlineData("two", 1)]
    [InlineData("question", 1)]
    [InlineData("tray", 35)]
    public void A_start_guard_that_fails_presses_nothing(string name, int turns)
    {
        var run = new Run(Prepare with { Running = false });
        run.Turns(new(WindowReach.NotRunning), 2);
        run.Facts = Prepare with { RefreshAsk = false };
        var look = name switch
        {
            "disabled" => Start(start: ControlState.Disabled),
            "missing" => Look(refresh: ControlState.Enabled, view: PegasusView.Booking, cancels: 1, steps: 4, line: BookingMatch.Same),
            "two" => Start(start: ControlState.Several),
            "question" => Start() with { Question = true },
            _ => new(WindowReach.TrayOnly),
        };
        run.Turns(look, turns);
        run.Turns(Booking, 5);
        Assert.Empty(run.Presses);
        Assert.Equal(name == "tray" ? "Pegasus has no open window, so wayPoint pressed nothing."
            : name == "disabled" ? "Pegasus hasn't found the sim, so wayPoint didn't press Start Flight." : NotAsKnown, run.Note);
    }

    [Theory]
    [InlineData("disabled", 35)]
    [InlineData("missing", 1)]
    [InlineData("two", 1)]
    [InlineData("question", 1)]
    [InlineData("booking", 1)]
    [InlineData("cantRead", 1)]
    [InlineData("elevated", 1)]
    [InlineData("otherPlace", 1)]
    public void A_refresh_guard_that_fails_presses_nothing(string name, int turns)
    {
        var run = new Run(Prepare with { StartAsk = false });
        var look = name switch
        {
            "disabled" => Look(refresh: ControlState.Disabled, noFlight: true, noBookings: true),
            "missing" => Look(noFlight: true, noBookings: true),
            "two" => Look(refresh: ControlState.Several, noFlight: true, noBookings: true),
            "question" => Look(refresh: ControlState.Enabled, noFlight: true, noBookings: true, question: true),
            "booking" => Start(BookingMatch.Unknown, BookingMatch.Unknown),
            "cantRead" => new(WindowReach.CantRead),
            "elevated" => new(WindowReach.Elevated),
            _ => new(WindowReach.OtherPlace),
        };
        run.Turns(look, turns);
        run.Turns(Empty, 5);
        Assert.Empty(run.Presses);
        Assert.NotNull(run.Note);
    }

    [Fact]
    public void Refresh_waits_for_a_sim_that_is_not_there()
    {
        var run = new Run(Prepare with { StartAsk = false, SimGone = true });
        run.Turns(Empty, 50);
        Assert.Empty(run.Presses);
        run.Facts = run.Facts with { SimGone = false };
        Assert.True(run.Until(PegasusStep.Refresh, Empty));
    }

    /// <summary>A run whose press of <paramref name="step"/> is out.</summary>
    private static Run Out(PegasusStep step)
    {
        var run = step switch
        {
            PegasusStep.Continue => new Run(Prepare with { StartAsk = false }),
            PegasusStep.Refresh => new Run(Prepare with { StartAsk = false }),
            PegasusStep.Next => new Run(Prepare with { RefreshAsk = false }),
            PegasusStep.Start => new Run(Prepare),
            PegasusStep.Complete => new Run(Stand),
            _ => Summarised(),
        };
        if (step == PegasusStep.Start) run.ToTheBookingPage();
        run.Answers = false;
        for (var i = 0; i < 15 && !run.Handling.Awaiting(step); i++)
            run.Turn(step switch
            {
                PegasusStep.Continue => Notice,
                PegasusStep.Refresh => Empty,
                PegasusStep.Next => Pilot(),
                PegasusStep.Start => Booking,
                PegasusStep.Complete => Completed,
                _ => Summary,
            });
        Assert.True(run.Handling.Awaiting(step));
        return run;
    }

    private static void Answer(Run run, PegasusStep step, PressResult result, string? why = null) =>
        run.Handling.Answered(step, new(result, why), TimeSpan.FromSeconds(run.Now));

    [Theory]
    [InlineData(PegasusStep.Complete, "brake", Brake)]
    [InlineData(PegasusStep.Complete, "simGone", Sim)]
    [InlineData(PegasusStep.Complete, "engine", Sim)]
    [InlineData(PegasusStep.Complete, "moving", Sim)]
    [InlineData(PegasusStep.Complete, "notCompleted", "Pegasus's log doesn't say the flight is completed, so wayPoint pressed nothing.")]
    [InlineData(PegasusStep.Submit, "brake", Brake)]
    [InlineData(PegasusStep.Submit, "simPaused", Sim)]
    [InlineData(PegasusStep.Submit, "engine", Sim)]
    [InlineData(PegasusStep.Submit, "notCompleted", "Pegasus's log doesn't say the flight is completed, so wayPoint pressed nothing.")]
    [InlineData(PegasusStep.Submit, "switchedOff", null)]
    [InlineData(PegasusStep.Complete, "askClosed", null)]
    [InlineData(PegasusStep.Submit, "askClosed", null)]
    [InlineData(PegasusStep.Complete, "offStand", null)]
    [InlineData(PegasusStep.Start, "simGone", Sim)]
    [InlineData(PegasusStep.Start, "moving", Sim)]
    [InlineData(PegasusStep.Start, "tracking", null)]
    [InlineData(PegasusStep.Continue, "simGone", Sim)]
    [InlineData(PegasusStep.Continue, "tracking", null)]
    [InlineData(PegasusStep.Next, "tracking", null)]
    [InlineData(PegasusStep.Next, "askClosed", null)]
    [InlineData(PegasusStep.Refresh, "simGone", Sim)]
    [InlineData(PegasusStep.Refresh, "tracking", null)]
    public void A_press_that_is_out_is_judged_again(PegasusStep step, string fault, string? note)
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
            "askClosed" => step == PegasusStep.Next ? now with { StartAsk = false } : now with { CompleteAsk = false },
            "offStand" => now with { OnStand = false },
            _ => now with { Log = now.Log with { Tracked = 1 } },
        };
        Assert.False(run.Handling.StillFits(step, now));
        Assert.False(run.Handling.Awaiting(step));
        Answer(run, step, PressResult.NotPressed, "given up");
        Assert.Equal(note, run.Note);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData(PegasusStep.Complete, PressResult.Pressed, "wayPoint had already pressed Complete Flight. It presses nothing more.")]
    [InlineData(PegasusStep.Complete, PressResult.CantTell, "wayPoint may already have pressed Complete Flight. It presses nothing more.")]
    [InlineData(PegasusStep.Submit, PressResult.Pressed, Unproven)]
    [InlineData(PegasusStep.Submit, PressResult.CantTell, Unproven)]
    public void Leave_it_to_me_after_the_press_was_made_says_so(PegasusStep step, PressResult result, string note)
    {
        var run = Out(step);
        Assert.True(run.Handling.Leave(step == PegasusStep.Complete ? 1 : 2));
        Answer(run, step, result);
        Assert.Equal((note, (string?)null, LookFirst), (run.Note, run.Handling.Words.Title, run.Handling.Words.Line));
        Assert.Equal(step == PegasusStep.Submit, run.Handling.Words.HoldsReport);
        run.Turns(step == PegasusStep.Complete ? Summary : Empty, 20);
        Assert.Equal(step == PegasusStep.Complete ? 1 : 2, run.Presses.Count);
        Assert.False(run.Handling.ReportProven);
    }

    [Theory]
    [InlineData(PegasusStep.Complete, 1)]
    [InlineData(PegasusStep.Submit, 2)]
    public void Leave_it_to_me_before_the_press_was_made_stays(PegasusStep step, int round)
    {
        var run = Out(step);
        Assert.True(run.Handling.Leave(round));
        Answer(run, step, PressResult.NotPressed, "given up");
        Assert.Equal("You took this over. wayPoint presses nothing more.", run.Note);
        Assert.False(run.Handling.Words.HoldsReport);
    }

    [Theory]
    [InlineData("may", TakenBack)]
    [InlineData("given up", TakenBack)]
    [InlineData("changed", NotAsKnown)]
    public void A_press_not_made_has_its_own_note(string why, string note)
    {
        var run = Out(PegasusStep.Complete);
        Answer(run, PegasusStep.Complete, PressResult.NotPressed, why);
        Assert.Equal(note, run.Note);
    }

    [Fact]
    public void A_countdown_ended_around_a_press_that_was_made_goes_on_to_its_result()
    {
        var run = Out(PegasusStep.Submit);
        run.Handling.StopCountdown();
        Assert.False(run.Handling.Awaiting(PegasusStep.Submit));
        Answer(run, PegasusStep.Submit, PressResult.Pressed);
        run.Facts = run.Facts with { Log = run.Facts.Log with { Sent = 1 } };
        run.Turn(Empty);
        Assert.True(run.Handling.ReportProven);
    }

    [Fact]
    public void A_press_that_cant_be_told_is_followed_like_a_press()
    {
        var run = Out(PegasusStep.Submit);
        Answer(run, PegasusStep.Submit, PressResult.CantTell);
        run.Turns(Summary, 40);
        Assert.Equal((Unproven, true), (run.Note, run.Handling.Words.HoldsReport));
    }

    [Theory]
    [InlineData(PegasusStep.Complete)]
    [InlineData(PegasusStep.Submit)]
    public void A_recorded_press_on_stand_is_not_repeated(PegasusStep recorded)
    {
        var handling = new PegasusHandling(Id, Proven, step => step == recorded);
        var at = 0;
        List<PegasusStep> presses = [];
        void Turns(PegasusLook look, int count)
        {
            for (var i = 0; i < count; i++)
                if (handling.Step(Stand with { Submits = true, Look = look, LogAtLook = Stand.Log }, TimeSpan.FromSeconds(++at)) is { } p)
                {
                    presses.Add(p.Step);
                    handling.Answered(p.Step, new(PressResult.Pressed), TimeSpan.FromSeconds(at));
                }
        }
        Turns(Completed, 15);
        Turns(Summary, 20);
        Assert.Equal(recorded == PegasusStep.Complete ? [] : [PegasusStep.Complete], presses);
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
        Assert.Equal("You took this over. wayPoint presses nothing more.", run.Note);
    }

    [Fact]
    public void Done_on_the_refresh_ask_leaves_complete_working()
    {
        var run = new Run(Prepare with { StartAsk = false }, PegasusNames.Shipped);
        run.Turn(Empty);
        run.Handling.Stop(PegasusStep.Refresh);
        Assert.Null(run.Note);
        run.Facts = Stand;
        run.Turns(Completed, 12);
        Assert.Equal([PegasusStep.Complete], run.Presses);
    }

    [Fact]
    public void A_recorded_press_that_this_run_did_not_make_is_said_and_not_repeated()
    {
        var handling = new PegasusHandling(Id, Proven, step => step == PegasusStep.Refresh);
        Assert.Null(handling.Step(Prepare with { StartAsk = false, Look = Empty, LogAtLook = Log }, TimeSpan.FromSeconds(1)));
        Assert.Equal("wayPoint was closed after it pressed here, and it never presses twice.", handling.Words.Note);
    }

    [Fact]
    public void Refresh_waits_for_the_window_after_Pegasus_started()
    {
        var run = new Run(Prepare with { Running = false, StartAsk = false });
        run.Turns(new(WindowReach.NotRunning), 100);
        Assert.Null(run.Note);
        run.Facts = run.Facts with { Running = true };
        run.Turns(new(WindowReach.TrayOnly), 20);
        Assert.Null(run.Note);
        run.Turns(new(WindowReach.TrayOnly), 15);
        Assert.Equal("Pegasus has no open window, so wayPoint pressed nothing.", run.Note);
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
    [InlineData(PegasusStep.Complete, 0)]
    [InlineData(PegasusStep.Complete, 5)]
    [InlineData(PegasusStep.Submit, 0)]
    [InlineData(PegasusStep.Submit, 5)]
    public void A_closed_complete_ask_presses_nothing(PegasusStep step, int counted)
    {
        var run = step == PegasusStep.Complete ? new Run(Stand) : Summarised();
        var (facts, look) = (run.Facts, step == PegasusStep.Complete ? Completed : Summary);
        run.Turns(look, counted);
        run.Facts = facts with { CompleteAsk = false };
        run.Turns(look, 20);
        Assert.Null(run.Handling.View);
        Assert.Equal(step == PegasusStep.Complete ? 0 : 1, run.Presses.Count);
    }

    [Fact]
    public void A_summary_in_another_window_is_not_the_presss()
    {
        var run = new Run(Stand with { Submits = true });
        run.Turns(Completed, 11);
        run.Turns(Look(submit: ControlState.Enabled, cancels: 1, fields: 1, empty: true, window: "w2"), 12);
        Assert.Equal("wayPoint pressed Complete Flight, but saw no summary.", run.Note);
        run.Turns(Summary, 20);
        Assert.Equal([PegasusStep.Complete], run.Presses);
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
        Assert.Equal(control == PegasusControl.Submit ? [PegasusStep.Complete] : [], run.Presses);
        Assert.Equal(NotAsKnown, run.Note);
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

    private const string Moved = "An engine ran or the aircraft moved, so wayPoint presses nothing more in Pegasus.";

    [Fact]
    public void Once_the_aircraft_moved_the_open_ask_says_why_nothing_is_pressed_until_tracking_is_seen()
    {
        var run = new Run(Prepare);
        run.Turns(Empty, 3);
        void Asks(PegasusFacts facts) => Assert.False(run.Handling.Wants(facts, TimeSpan.FromSeconds(run.Now += 10)));
        var moved = Prepare with { Unmoved = false };
        run.Turns(Empty, 1);
        run.Facts = moved;
        run.Turns(Empty, 1);
        Assert.Equal((AskId.StartPegasus, Moved + " Start the flight there yourself."), (run.Handling.Words.Ask, run.Note));
        // No look is due any more, and the words follow the facts all the same.
        Asks(moved with { StartAsk = false });
        Assert.Equal((AskId.RefreshPegasus, Moved + " Press refresh there yourself."), (run.Handling.Words.Ask, run.Note));
        Asks(moved with { RefreshAsk = false, StartAsk = false });
        Assert.Null(run.Note);
        Asks(moved with { Log = Log with { Tracked = 1 } });
        Assert.Null(run.Note);
        Assert.Empty(run.Presses);

        // Nothing was looked at before it moved.
        var late = new Run(moved);
        Assert.False(late.Handling.Wants(moved, TimeSpan.FromSeconds(1)));
        Assert.Equal((AskId.StartPegasus, Moved + " Start the flight there yourself."), (late.Handling.Words.Ask, late.Note));
    }

    [Theory]
    [InlineData(PegasusStep.Complete, 1)]
    [InlineData(PegasusStep.Submit, 2)]
    public void Leave_it_to_me_after_the_press_was_answered_is_refused(PegasusStep step, int round)
    {
        var run = Out(step);
        Answer(run, step, PressResult.Pressed);
        Assert.False(run.Handling.Leave(round));
        Assert.NotEqual("You took this over. wayPoint presses nothing more.", run.Note);
    }

    [Fact]
    public void Nothing_left_to_do_wants_no_look()
    {
        var handling = new Run(Stand with { Unmoved = false, OnStand = false }).Handling;
        Assert.False(handling.Wants(Stand with { OnStand = false }, TimeSpan.FromSeconds(1)));
        Assert.True(handling.Wants(Stand, TimeSpan.FromSeconds(2)));
        handling.Stop(PegasusStep.Complete);
        handling.Stop(PegasusStep.Submit);
        Assert.False(handling.Wants(Stand, TimeSpan.FromSeconds(10)));
    }
}

/// <summary>The facts a session reads from the sim, on the example flight brought to its stand, with no host.</summary>
public sealed class PegasusHandlingFactsTests : IDisposable
{
    private const string Cant = "wayPoint can't tell the sim's state, so it pressed nothing.";

    private readonly TempFolder _folder = new();
    private readonly FlightStore _store;
    private readonly FlightSession _session;
    private readonly SetupSettings _setup = Plans.Setup with
    {
        Tools = Tools.Programs.ToDictionary(Tools.Id, _ => true), Airline = AirlineSite.Parse("airline.example"), HandlePegasus = true,
    };

    public PegasusHandlingFactsTests()
    {
        _store = FlightStore.Open(_folder.Db);
        _session = new(new FlightRecorder(_store), new StageRules(), new SessionRules(), SimSourceKind.Real, () => _setup);
    }

    public void Dispose()
    {
        _store.Dispose();
        _folder.Dispose();
    }

    private DateTimeOffset _now;
    private int _turns;

    /// <summary>Booked and flown to the stand, with Pegasus's "Completed" read. Gives the last sample.</summary>
    private SimSampled Stand(double destinationMovedDeg)
    {
        var example = Support.Example();
        var signals = example.Signals().TakeWhile(s => s.At <= example.StartUtc.AddSeconds(2880)).ToList();
        var started = false;
        SimSampled? last = null;
        foreach (var signal in signals)
        {
            if (!started && signal.At >= example.StartUtc.AddSeconds(20))
            {
                started = true;
                var found = Tools.Programs.ToDictionary(t => t, _ => true);
                _session.ToolsFound(found);
                _session.ToolsSeen(found.ToDictionary(t => t.Key, _ => (bool?)false));
                Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), signal.At));
                _session.BeginStarts(signal.At, TimeSpan.Zero);
                var id = _session.FlightId!;
                var ticket = _session.PlanRead(id, ReadReason.MadeThePlan).Ticket!;
                var got = Plans.Read("vamsys.json", SimBriefAddress.StaticId(id));
                var destination = got.Plan.Destination;
                _session.PlanArrived(ticket, got with
                {
                    Plan = got.Plan with { Destination = destination with { Lon = destination.Lon + destinationMovedDeg } },
                }, signal.At);
            }
            _session.Handle(signal);
            _session.Tick(signal.At);
            (_now, last) = (signal.At, signal as SimSampled ?? last);
        }
        _session.PegasusArrived(_session.PegasusWatch()!, new(true, [PegasusSign.TrackingStarted, PegasusSign.Completed]), _now);
        return last!;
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
            pressed |= _session.PegasusTurn(
                _now, TimeSpan.FromSeconds(++_turns), true, true, Looks.Completed, _session.PegasusLogNow()) is not null;
        return pressed;
    }

    private string? Note() => _session.Snapshot(_now).Flight!.Asks.Single(a => a.Id == "completePegasus").Note;

    [Theory]
    [InlineData("good", null)]
    [InlineData("farAway", "You are not at XEXB, so wayPoint pressed nothing.")]
    [InlineData("oneEngineUnread", Cant)]
    [InlineData("rolling", Cant)]
    [InlineData("paused", null)]
    [InlineData("done", null)]
    public void Complete_needs_every_fact_of_the_sim(string what, string? note)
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
        if (what == "done") Assert.Equal(CommandResult.Ok, _session.Done(_session.FlightId!, _now));
        Assert.Equal(what == "good", Turns(15));
        if (what != "good") Assert.Null(_session.Snapshot(_now).Pegasus);
        if (note is not null) Assert.Equal(note, Note());
    }

    [Fact]
    public void Leave_it_to_me_for_another_flight_is_refused()
    {
        var last = Stand(0);
        Feed(last, s => s);
        Assert.False(Turns(3));
        Assert.Equal(CommandResult.PegasusOver, _session.LeavePegasus("another", 1));
        Assert.NotNull(_session.Snapshot(_now).Pegasus);
        Assert.Equal(CommandResult.Ok, _session.LeavePegasus(_session.FlightId!, 1));
    }
}
