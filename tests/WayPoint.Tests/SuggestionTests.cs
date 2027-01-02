using WayPoint.Core.Airports;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Insights;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Which flight is filled in after the last one: the rule alone.</summary>
public sealed class SuggestionTests
{
    /// <summary>From XEXA to XEXB, for an airline.</summary>
    private static BookRow Last(string? from = "XEXA", string? to = "XEXB", TrackPlace? ended = null, string scenario = Tools.VamsysOffline)
    {
        var row = GoBook.Flight(1, from, to, ended: ended);
        return row with { Flight = row.Flight with { Scenario = scenario, On = Roles.Of(scenario), Callsign = "XMP123" } };
    }

    private static AirlineSeen Seen(OpenBooking? open = null, ListsAt at = ListsAt.Ready, int day = 2) =>
        new(at, false, false, Books.Day0.AddDays(day), open, null) { Whole = true };

    private static OpenBooking Booked(string? from, string? to) => new(from, to, null, null);

    private static SuggestionView Of(OwnFlights own, AirlineSeen? seen = null, (double Lat, double Lon)? sim = null, bool flown = false, bool plan = false, Moved? moved = null) =>
        Suggestion.Of(new(FlyNext.Of(own, GoBook.Known(), sim), own, seen, flown, plan, moved), GoBook.Known());

    private static SuggestionView Of(BookRow last, AirlineSeen? seen = null, (double Lat, double Lon)? sim = null) => Of(GoBook.Own(last), seen, sim);

    private static (SuggestedKind, string?, string?) Flight(SuggestionView view)
    {
        Assert.Equal(view.Kind == SuggestedKind.None, view.Why is not null);
        return (view.Kind, view.From, view.To);
    }

    private static void None(NoSuggestion why, string? from, SuggestionView view) => Assert.Equal((SuggestedKind.None, why, from, null), (view.Kind, view.Why, view.From, view.To));

    [Fact]
    public void The_order_is_the_booking_from_here_then_the_planned_airport_then_the_way_back()
    {
        var diverted = Last(ended: GoBook.At("XEXC"));
        Assert.Equal((SuggestedKind.Booking, "XEXC", "XEXD"), Flight(Of(diverted, Seen(Booked("XEXC", "XEXD")))));
        Assert.Equal((SuggestedKind.PlannedAirport, "XEXC", "XEXB"), Flight(Of(diverted, Seen())));
        Assert.Equal((SuggestedKind.WayBack, "XEXB", "XEXA"), Flight(Of(Last(), Seen())));

        var back = Of(Last());
        Assert.Equal((Tools.VamsysOffline, "XMP", "X-EXMP", "XTWN"), (back.Scenario, back.Airline, back.Registration, back.AircraftType));
        var alone = Of(Last(scenario: Tools.JustFly));
        Assert.Equal((Tools.JustFly, null, "X-EXMP"), (alone.Scenario, alone.Airline, alone.Registration));
        // The last flight says nothing of a booking.
        var booked = Of(Last(), Seen(Booked("XEXB", "XEXD")));
        Assert.Equal((null, null, null, null), (booked.Scenario, booked.Airline, booked.Registration, booked.AircraftType));
    }

    [Fact]
    public void Risk_2_a_booking_from_elsewhere_or_a_plan_made_already_leaves_nothing_to_fill_in()
    {
        None(NoSuggestion.BookingElsewhere, null, Of(Last(), Seen(Booked("XEXC", "XEXD"))));
        None(NoSuggestion.BookingUnread, null, Of(Last(), Seen(Booked(null, null))));
        None(NoSuggestion.OtherPlan, null, Of(GoBook.Own(Last()), Seen(), plan: true));
        // The booking of a flight already flown is neither the next flight nor in its way.
        foreach (var old in new[] { Booked("XEXA", "XEXB"), Booked("XEXB", "XEXD") })
        {
            var view = Of(GoBook.Own(Last()), Seen(old), flown: true);
            Assert.Equal((SuggestedKind.WayBack, "XEXB", "XEXA"), Flight(view));
            Assert.Equal(BookingsKnown.MoreMayBeOpen, view.Bookings);
        }
    }

    [Fact]
    public void What_is_known_of_the_bookings_is_said_and_only_a_whole_reading_since_the_flight_shows_that_none_is_open()
    {
        Assert.Equal(BookingsKnown.NotOpen, Of(Last(), Seen()).Bookings);
        Assert.Equal(BookingsKnown.One, Of(Last(), Seen(Booked("XEXB", "XEXD"))).Bookings);
        // Read on the flight, before it stood at its stand, it says nothing of now.
        foreach (var open0 in new[] { null, Booked("XEXB", "XEXD") })
            Assert.Equal(BookingsKnown.NotKnown, Of(Last(), Seen(open0) with { ReadAt = Last().Flight.Landed!.Value.AddMinutes(1) }).Bookings);
        // While it is read again the last reading counts.
        Assert.Equal(BookingsKnown.One, Of(Last(), Seen(Booked("XEXB", "XEXD"), ListsAt.Reading)).Bookings);
        var open = Booked("XEXB", "XEXD");
        foreach (var unread in new[]
        {
            null, Seen() with { Whole = false }, Seen() with { Old = true }, Seen(open) with { Old = true }, Seen(open, day: 1), Seen(open) with { ReadAt = null },
            Seen(open, ListsAt.SignedOut), Seen(open, ListsAt.Limited), Seen(open, ListsAt.NotInUse), Seen(at: ListsAt.NoAnswer),
        })
        {
            var view = Of(Last(), unread);
            Assert.Equal((BookingsKnown.NotKnown, SuggestedKind.WayBack), (view.Bookings, view.Kind));
        }
    }

    [Fact]
    public void Risk_3_from_is_where_the_aircraft_stands_or_nothing()
    {
        var own = GoBook.Own(Last());
        Assert.Equal((SuggestedKind.WayBack, "XEXB", "XEXA"), Flight(Of(own, sim: GoBook.Sim("XEXB"))));
        // The sim moved to another airport, or stands at none.
        None(NoSuggestion.NoWayBack, "XEXC", Of(own, sim: GoBook.Sim("XEXC")));
        None(NoSuggestion.PlaceUnknown, null, Of(own, sim: (10, 10)));
        // A flight since that can't be read, was cut off, or was brought in.
        foreach (var since in new[] { GoBook.Own(Last() with { UnreadableAfter = true }) with { Unreadable = 1 }, own with { Unfinished = [Books.Day0.AddDays(2)] } })
        {
            None(NoSuggestion.PlaceUnknown, null, Of(since));
            None(NoSuggestion.NoWayBack, "XEXB", Of(since, sim: GoBook.Sim("XEXB")));
        }
        None(NoSuggestion.NoWayBack, "XEXB", Of(own with { Sessions = [GoBook.Session(2, "XEXC", "XEXD")] }));
        // Still to be read: also its plan, which names its airports.
        None(NoSuggestion.Reading, null, Of(new OwnFlights([], 3, 0, [], [])));
        None(NoSuggestion.Reading, "XEXB", Of(new OwnFlights([], 3, 0, [], []), sim: GoBook.Sim("XEXB")));
        None(NoSuggestion.Reading, "XEXB", Of(Last() with { Flight = Last().Flight with { PlanUnread = true } }));
        // The first flight here.
        None(NoSuggestion.NoFlight, null, Of(GoBook.Own()));
        None(NoSuggestion.NoWayBack, "XEXC", Of(GoBook.Own(), sim: GoBook.Sim("XEXC")));
        // A booking counts from the place of the sim too.
        Assert.Equal((SuggestedKind.Booking, "XEXC", "XEXD"), Flight(Of(own, Seen(Booked("XEXC", "XEXD")), GoBook.Sim("XEXC"))));
        None(NoSuggestion.PlaceUnknown, null, Of(own, Seen(Booked("XEXB", "XEXD")), (10, 10)));
    }

    [Fact]
    public void Risk_3_after_a_jumpseat_the_old_place_gives_nothing()
    {
        Moved To(string? to, double day = 2) => new(to, Books.Day0.AddDays(day));
        var own = GoBook.Own(Last());
        foreach (var sim in new (double, double)?[] { null, GoBook.Sim("XEXB") })
        {
            None(NoSuggestion.NoWayBack, "XEXC", Of(own, sim: sim, moved: To("XEXC")));
            None(NoSuggestion.PlaceUnknown, null, Of(own, sim: sim, moved: To(null)));
        }
        None(NoSuggestion.NoWayBack, "XEXB", Of(GoBook.Own(Last(ended: GoBook.At("XEXC"))), moved: To("XEXB")));
        Assert.Equal((SuggestedKind.Booking, "XEXC", "XEXD"), Flight(Of(own, Seen(Booked("XEXC", "XEXD")), moved: To("XEXC"))));
        None(NoSuggestion.BookingElsewhere, null, Of(own, Seen(Booked("XEXB", "XEXD")), moved: To("XEXC")));
        // Back where the flight ended, or flown after it: the way back stands.
        foreach (var moved in new[] { To("XEXB"), To("XEXC", 1), To(null, 1) }) Assert.Equal((SuggestedKind.WayBack, "XEXB", "XEXA"), Flight(Of(own, moved: moved)));
        // Something that can't be read may have come after it.
        None(NoSuggestion.PlaceUnknown, null, Of(own with { Unfinished = [Books.Day0.AddDays(3)] }, moved: To("XEXC")));
        None(NoSuggestion.PlaceUnknown, null, Of(GoBook.Own(Last() with { UnreadableAfter = true }) with { Unreadable = 1 }, moved: To("XEXC")));
        None(NoSuggestion.PlaceUnknown, null, Of(new OwnFlights([], 0, 1, [], []), moved: To("XEXC")));
        None(NoSuggestion.Reading, null, Of(new OwnFlights([], 3, 0, [], []), moved: To("XEXC")));
    }

    [Fact]
    public void Risk_3_one_airport_under_two_codes_and_a_flight_that_came_back_give_no_flight_to_where_the_aircraft_stands()
    {
        // XEXG and XEXH are one airport.
        None(NoSuggestion.NoWayBack, "XEXH", Of(Last("XEXG", "XEXH")));
        None(NoSuggestion.NoWayBack, "XEXG", Of(Last("XEXG", "XEXB", ended: GoBook.At("XEXH"))));
        Assert.Equal((SuggestedKind.WayBack, "XEXG", "XEXA"), Flight(Of(Last("XEXA", "XEXH"), sim: GoBook.Sim("XEXG"))));
        Assert.Equal((SuggestedKind.Booking, "XEXG", "XEXB"), Flight(Of(Last("XEXA", "XEXH"), Seen(Booked("XEXG", "XEXB")))));
        // A planned airport nobody can place may be this one.
        var old = Last(to: "XOLD");
        old = old with { Flight = old.Flight with { Judged = new(EndKind.EndedAt, true, "XEXC", SaidBy.Pilot, SaidBy.Pilot, SaidBy.Pilot, null) } };
        Assert.Equal((SuggestedKind.WayBack, "XEXC", "XEXA"), Flight(Of(old)));
        // A round of touch-and-goes, and a return to the airport it left: also one that never left the ground.
        None(NoSuggestion.NoWayBack, "XEXA", Of(Last("XEXA", "XEXA")));
        None(NoSuggestion.NoWayBack, "XEXA", Of(Last(ended: GoBook.At("XEXA"))));
        var gate = Last();
        None(NoSuggestion.NoWayBack, "XEXB", Of(gate with { Flight = gate.Flight with { TakeOff = null, Landed = null } }));
    }
}

/// <summary>The same in the session: after a flight, over a restart, and with nothing done by it.</summary>
public sealed class SuggestionSessionTests : ReportKeptSetUp
{
    private const string Number = "900001";

    private static readonly AirportDirectory Around = AirportDirectoryTests.Read("# airports\n# countries\nXA\tExampleland\n# list\n"
        + "XEXA\t\tField\tTown\tXA\t-35\t-25\tM\nXEXB\t\tField\tTown\tXA\t-35\t-20.965\tM\nXEXC\t\tField\tTown\tXA\t-37\t-25\tM\n");

    protected override AirportDirectory? Listed => Around;

    private SuggestionView? Now => Snap().Suggestion;
    private static readonly (SuggestedKind, string?, string?) Back = (SuggestedKind.WayBack, "XEXB", "XEXA");
    private (SuggestedKind, string?, string?) Flight => (Now!.Kind, Now.From, Now.To);

    private void List(string? from, string? to, string? number = Number) => _session.AirlineSeen(
        new(ListsAt.Ready, false, false, At(_now), from is null ? null : new(from, to, null, null), from is null ? null : new(number, null)) { Whole = true });

    /// <summary>Looks as often as a page does, and finds nothing begun by it: no flight, press, page, reading or command.</summary>
    private void NothingIsDone()
    {
        // What the start of the flight flown left behind; a look may add nothing to it.
        _session.TakeRemembered();
        var before = (Flights: _store.LoadNewest("real", 50).Count, _session.FlightId);
        for (var i = 0; i < 3; i++)
        {
            Assert.NotNull(Snap().Suggestion);
            _session.Tick(At(++_now));
        }
        Assert.Equal(before, (_store.LoadNewest("real", 50).Count, _session.FlightId));
        Assert.Equal((null, null), (_session.OpenPress, _session.StandingDue()));
        Assert.Null(_session.NextOfLook(At(_now)));
        Assert.Null(_session.TakeRemembered());
        Assert.Null(_session.ClientTurn(At(_now), TimeSpan.FromSeconds(_now), true, new WayPoint.Core.Plugins.Contracts.ClientState.None()));
    }

    [Fact]
    public void Risk_1_after_Fly_on_and_after_restarts_the_way_back_stands_there_and_nothing_is_begun()
    {
        var id = Fly();
        // Its debrief stands.
        Assert.Null(Now);
        Assert.Equal(CommandResult.Ok, FlyOn(id));
        Assert.Equal(Back, Flight);
        Assert.Equal((BookingsKnown.NotKnown, Tools.VamsysOffline, "X-EXMP", "XTWN"), (Now!.Bookings, Now.Scenario, Now.Registration, Now.AircraftType));
        NothingIsDone();
        var before = Now;
        for (var i = 0; i < 2; i++)
        {
            Restart();
            Assert.Equal(before, Now);
            NothingIsDone();
        }
        // The next flight begun: nothing is filled in beside it, also after a restart.
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysOffline), At(++_now)));
        Assert.Null(Now);
        Restart();
        Assert.Null(Now);
        Assert.Equal(CommandResult.Ok, _session.Cancel(_session.FlightId!, At(++_now)));
        Assert.Equal(Back, Flight);
    }

    [Fact]
    public void Done_gives_the_same_as_Fly_on()
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
        Assert.Equal(Back, Flight);
        NothingIsDone();
    }

    [Theory]
    [InlineData(Number, Number)]
    [InlineData(null, Number)]
    [InlineData(Number, null)]
    public void Risk_2_the_booking_of_the_flight_just_flown_is_not_the_next_one_and_another_one_is(string? kept, string? listed)
    {
        var id = Fly();
        Restart(change: f => f.State.Booking = new BookingRecord(null, kept, At(_now)));
        Assert.Equal(CommandResult.Ok, _session.Done(id, At(_now), without: true));
        ++_now;
        List("XEXA", "XEXB", listed);
        Assert.Equal((Back, BookingsKnown.MoreMayBeOpen), (Flight, Now!.Bookings));
        NothingIsDone();
        List("XEXB", "XEXC", "900002");
        Assert.Equal((SuggestedKind.Booking, "XEXB", "XEXC"), Flight);
        NothingIsDone();
        // The same route once more, by a number of its own, leaves from elsewhere.
        List("XEXA", "XEXB", "900002");
        Assert.Equal(kept is null ? null : NoSuggestion.BookingElsewhere, Now!.Why);
        NothingIsDone();
        List(null, null);
        Assert.Equal((Back, BookingsKnown.NotOpen), (Flight, Now!.Bookings));
    }

    [Fact]
    public void Risk_3_the_sim_says_where_here_is_also_once_it_is_closed()
    {
        Assert.Equal(CommandResult.Ok, FlyOn(Fly()));
        _parked = _parked with { Latitude = -37, Longitude = -25 };
        _session.Handle(new SimFlightLoaded(At(++_now), false, false));
        SimAgain();
        Assert.Equal((SuggestedKind.None, NoSuggestion.NoWayBack, "XEXC"), (Now!.Kind, Now.Why, Now.From));
        _session.Handle(new SimClosed(At(++_now)));
        Assert.Equal((NoSuggestion.NoWayBack, "XEXC"), (Now!.Why, Now.From));
        NothingIsDone();
    }

    [Fact]
    public void Risk_3_a_jumpseat_pressed_since_takes_the_old_place_away_until_it_is_known_to_have_done_nothing()
    {
        void Seat(JumpseatAt at, bool pressed = true) => _session.JumpseatSeen(new(at, "XEXC"), pressed ? At(_now) : null);
        Assert.Equal(CommandResult.Ok, FlyOn(Fly()));
        ++_now;
        Seat(JumpseatAt.Working, pressed: false);
        Assert.Equal(Back, Flight);
        foreach (var unsure in new[] { JumpseatAt.Reading, JumpseatAt.Unknown, JumpseatAt.NoAirport })
        {
            Seat(unsure);
            Assert.Equal((NoSuggestion.PlaceUnknown, null), (Now!.Why, Now.From));
        }
        Seat(JumpseatAt.NotDone);
        Assert.Equal(Back, Flight);
        // One whose result is not known is said again by its file after a restart, and a reading then does not settle it.
        Restart();
        foreach (var at in new[] { JumpseatAt.Unknown, JumpseatAt.Elsewhere })
        {
            Seat(at);
            Assert.Equal((NoSuggestion.PlaceUnknown, null), (Now!.Why, Now.From));
        }
        Seat(JumpseatAt.Done);
        // Its words go with the next reading, and the pilot is there still.
        _session.JumpseatSeen(null);
        Assert.Equal((NoSuggestion.NoWayBack, "XEXC"), (Now!.Why, Now.From));
        NothingIsDone();
        var moved = _session.LastMoved;
        Restart();
        Assert.Equal((Back, "XEXB"), (Flight, _session.StandsAt(At(_now))));
        _session.MovedBefore(moved);
        Assert.Equal((NoSuggestion.NoWayBack, "XEXC", "XEXC"), (Now!.Why, Now.From, _session.StandsAt(At(_now))));
        Seat(JumpseatAt.Unknown);
        Assert.Null(_session.StandsAt(At(_now)));
        foreach (var at in new[] { JumpseatAt.Done, JumpseatAt.Elsewhere })
        {
            Seat(at);
            Seat(JumpseatAt.Reading);
            _session.AirlineAirportSeen(new("XEXD", At(_now + 1)));
            _session.JumpseatSeen(null);
            Assert.NotNull(_session.LastMoved);
            _session.AirlineAirportSeen(new("XEXD", At(_now + 1)));
            Assert.Equal((Back, "XEXB"), (Flight, _session.StandsAt(At(_now))));
        }
    }

    [Fact]
    public void While_Dispatch_looks_and_with_a_plan_not_flown_nothing_but_the_booking_is_filled_in()
    {
        Assert.Equal(CommandResult.Ok, FlyOn(Fly()));
        ++_now;
        List(null, null);
        _session.LookFirst(Plans.Start(Tools.VamsysOffline), At(_now));
        Assert.Equal((NoSuggestion.OtherPlan, BookingsKnown.NotOpen), (Now!.Why, Now.Bookings));
        List("XEXB", "XEXC", "900002");
        Assert.Equal((SuggestedKind.Booking, "XEXB", "XEXC"), Flight);
        List(null, null);
        _session.LeaveLook();
        Assert.Equal(Back, Flight);
        // The plan of the flight just flown is none to come; one made after it is.
        foreach (var (made, why) in new (int, NoSuggestion?)[] { (30, null), (_now, NoSuggestion.OtherPlan) })
        {
            _session.PlanLooked(null, Plugins.SimBriefPlugged.Plan(Plans.Text("vamsys.json").Replace("2026-01-10T10:00:30Z", $"{At(made):yyyy-MM-ddTHH:mm:ssZ}")));
            Assert.Equal(why, Now!.Why);
        }
    }

    [Fact]
    public void Risk_2_the_booking_of_an_earlier_flight_whose_report_is_out_is_not_the_next_one()
    {
        Fly();
        Restart(change: f => (f.State.Booking, f.State.Report) = (new BookingRecord(null, Number, At(_now)), new(ReportIs.Sent, SaidBy.Pilot, At(_now))));
        var start = _now + 10;
        var second = Fly(start);
        _now += start;
        Assert.Equal(CommandResult.Ok, _session.Done(second, At(_now), without: true));
        ++_now;
        List("XEXB", "XEXC", "900002");
        Assert.Equal((SuggestedKind.Booking, "XEXB", "XEXC"), Flight);
        List("XEXB", "XEXC");
        Assert.Equal((Back, BookingsKnown.MoreMayBeOpen), (Flight, Now!.Bookings));
    }

    [Fact]
    public void A_store_that_fails_is_read_again_once_the_logbook_changed()
    {
        Assert.Equal(CommandResult.Ok, FlyOn(Fly()));
        Restart();
        var store = System.Reflection.DispatchProxy.Create<IFlightStore, FilingStopTests.Unreadable>();
        var fails = (FilingStopTests.Unreadable)store;
        (fails.Inner, fails.What) = (_store, nameof(IFlightStore.LoadImported));
        _session = Open(store);
        Assert.Equal(SuggestedKind.None, Now!.Kind);
        fails.Fails = false;
        _session.RemoveImported();
        Assert.Equal(Back, Flight);
    }

    [Fact]
    public void A_flight_brought_in_later_is_known_at_once()
    {
        Assert.Equal(CommandResult.Ok, FlyOn(Fly()));
        Assert.Equal(Back, Flight);
        Assert.Equal(1, _session.BringIn("Example", [new HistorySession("s1", "XMP9", At(_now + 60), At(_now + 3660), "XEXB", "XEXC")], At(_now)).Added);
        Assert.Equal(NoSuggestion.NoWayBack, Now!.Why);
        Assert.Equal(1, _session.RemoveImported().Removed);
        Assert.Equal(Back, Flight);
    }
}
