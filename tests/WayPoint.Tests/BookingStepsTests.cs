using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The steps as pure looks: what a page says, and what is done about it.</summary>
public sealed class BookingStepsTests
{
    private const string Base = "https://airline.example/phoenix/flight-center/";
    private const string Routes = Base + "routes", Form = Base + "dispatch/1/2", Booking = Base + "booking/900";
    private static readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);

    private static BookingValues Values(bool online = false, string? callsign = null) =>
        new("XEXA", "XEXB", "X-EXMP", callsign, At(3600), online ? "VATSIM" : "Offline");

    private static BookingLook Blank => new(true, 1, "", false, false, false, [], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []);
    private static BookingLook List => Blank with { ListRead = true, Departures = ["XEXA"], Matches = 1 };
    private static BookingLook Filled(BookingValues v) => Blank with
    {
        From = "XEXA", To = "XEXB", Aircraft = "X-EXMP XTWN", Callsign = "XMP900", Time = "11:00", TimeKind = "time", Zones = ["UTC"],
        Network = v.Network, NetworkOffered = true, ReadyToDispatch = true, Buttons = 1,
    };

    private sealed class Driver(BookingValues? values = null, bool pressed = false)
    {
        public BookingSteps Steps { get; } = new(VamsysPages.Paths, values ?? Values(), pressed);
        public List<BookingNext> Asked { get; } = [];
        private double _t;
        private string _address = "";
        private int _document;

        public BookingAt At => Steps.Step.At;

        /// <summary>The page looks like this for that many seconds, one look each half second.</summary>
        public Driver Show(string address, BookingLook look, double seconds = 4)
        {
            if (address != _address) (_address, _document) = (address, _document + 1);
            var uri = new Uri(address);
            for (var end = _t + seconds; _t < end; _t += 0.5)
            {
                var next = Steps.Look(look with { Path = uri.AbsolutePath, Origin = _document }, uri, _document, Support.At(_t));
                if (next is BookingNext.Nothing) continue;
                Asked.Add(next);
                if (next is BookingNext.Act) Steps.Acted(true, Support.At(_t));
                if (next is BookingNext.Press or BookingNext.Finished) break;
            }
            return this;
        }

        public void Press(bool? clicked = true) => Steps.PressMade(clicked, Support.At(_t));
        public IEnumerable<string> Acts => Asked.OfType<BookingNext.Act>().Select(a =>
            System.Text.Json.JsonDocument.Parse(a.Command).RootElement.GetProperty("do").GetString()!);
        public int Presses => Asked.OfType<BookingNext.Press>().Count();
    }

    /// <summary>The site can't be reached: the browser shows a page of its own under the address that was asked for.</summary>
    [Fact]
    public void A_page_of_the_browsers_own_is_no_answer_in_time_and_the_real_page_goes_on()
    {
        var steps = new BookingSteps(VamsysPages.Paths, Values(), false);
        for (var t = 0.0; t < 59; t += 0.5) steps.Look(Blank with { Path = "/" }, new Uri(Routes), 1, Support.At(t));
        Assert.Equal(BookingAt.Opening, steps.Step.At);
        for (var t = 59.0; t <= 61; t += 0.5) steps.Look(Blank with { Path = "/" }, new Uri(Routes), 1, Support.At(t));
        Assert.Equal(BookingAt.NoAnswer, steps.Step.At);
        BookingNext next = new BookingNext.Nothing();
        for (var t = 62.0; t < 68 && next is BookingNext.Nothing; t += 0.5)
            next = steps.Look(List with { Path = new Uri(Routes).AbsolutePath, Origin = 2 }, new Uri(Routes), 2, Support.At(t));
        Assert.IsType<BookingNext.Act>(next);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_whole_way(bool online)
    {
        var v = Values(online);
        var d = new Driver(v);
        d.Show(Routes, List);
        Assert.Equal((BookingAt.FormOpening, "dispatch"), (d.At, Assert.Single(d.Acts)));
        var empty = Filled(v) with { Aircraft = "", Network = "Offline", Time = "10:05" };
        d.Show(Form, empty, 1);
        Assert.Equal((BookingAt.Aircraft, "search"), (d.At, d.Acts.Last()));
        d.Show(Form, empty with { AircraftOptions = 1 }, 3);
        Assert.Equal("aircraft", d.Acts.Last());
        d.Show(Form, empty with { Aircraft = "X-EXMP XTWN" }, 4);
        if (online)
        {
            Assert.Equal("network", d.Acts.Last());
            d.Show(Form, empty with { Aircraft = "X-EXMP XTWN", Network = v.Network }, 4);
        }
        Assert.Equal("time", d.Acts.Last());
        d.Show(Form, Filled(v), 5);
        Assert.Equal(1, d.Presses);
        d.Press();
        d.Show(Form, Filled(v), 5);
        Assert.Equal((1, BookingAt.Pressed), (d.Presses, d.At));
        d.Show(Booking, Blank, 1);
        Assert.Equal((BookingAt.Booked, "900"), (d.At, Assert.IsType<BookingNext.Finished>(d.Asked.Last()).Number));
    }

    [Fact]
    public void Signed_out_then_in()
    {
        var d = new Driver().Show("https://vamsys.io/login", Blank with { SignIn = true }, 30);
        Assert.Equal(BookingAt.SignedOut, d.At);
        d.Show(Routes, List);
        Assert.Equal(BookingAt.FormOpening, d.At);
    }

    [Fact]
    public void Signed_in_to_another_page_opens_the_list_once_more()
    {
        var d = new Driver().Show("https://vamsys.io/login", Blank with { SignIn = true }, 2).Show(Base + "home", Blank, 8);
        Assert.Single(d.Asked.OfType<BookingNext.Reopen>());
        d.Show(Base + "home", Blank, 20);
        Assert.Single(d.Asked);
        Assert.Equal(BookingAt.PageChanged, d.At);
    }

    [Fact]
    public void The_changed_page_stops_without_a_press()
    {
        var v = Values();
        var d = new Driver(v).Show(Routes, List);
        Assert.Equal("dispatch", Assert.Single(d.Acts));
        // The airline was switched elsewhere on the way to the form: nothing more is done, also once the form shows.
        d.Show(Base + "airline-changed", Blank with { Changed = true }, 10);
        Assert.Equal(BookingAt.OtherAirline, d.At);
        d.Show(Form, Filled(v), 10);
        Assert.Equal((BookingAt.OtherAirline, 0, 1), (d.At, d.Presses, d.Asked.Count));
    }

    [Fact]
    public void An_airline_choice_is_the_pilots()
    {
        var d = new Driver().Show("https://vamsys.io/select", Blank, 30);
        Assert.Equal((BookingAt.ChooseAirline, 0), (d.At, d.Asked.Count));
        d.Show(Routes, List);
        Assert.Equal(BookingAt.FormOpening, d.At);
    }

    [Fact]
    public void A_booking_already_open_stops_until_a_list_without_it()
    {
        var d = new Driver().Show(Routes, List with { AdditionalBooking = true }, 20);
        Assert.Equal((BookingAt.BookingOpen, 0), (d.At, d.Asked.Count));
        d.Show(Base + "other", Blank, 20);
        Assert.Equal(BookingAt.BookingOpen, d.At);
        d.Show(Routes, List, 6);
        Assert.Equal(BookingAt.FormOpening, d.At);
    }

    [Fact]
    public void Another_location_stops_and_never_jumpseats()
    {
        var d = new Driver().Show(Routes, List with { Departures = ["XEXC"], Matches = 0 }, 20);
        Assert.Equal((BookingAt.Elsewhere, "XEXC", 0), (d.At, d.Steps.Step.Shown, d.Asked.Count));
    }

    [Theory]
    [InlineData(0, false, BookingAt.NoFlight)]
    [InlineData(2, false, BookingAt.SeveralFlights)]
    [InlineData(1, true, BookingAt.ListUnread)]
    [InlineData(0, true, BookingAt.ListUnread)]
    public void No_one_flight_leaves_the_choice_to_the_pilot(int matches, bool more, BookingAt at)
    {
        var d = new Driver().Show(Routes, List with { Matches = matches, More = more }, 20);
        Assert.Equal((at, 0), (d.At, d.Asked.Count));
        // The pilot opened a form there: it goes on from the aircraft.
        d.Show(Form, Filled(Values()), 6);
        Assert.Equal(1, d.Presses);
    }

    [Fact]
    public void A_list_still_filling_decides_nothing()
    {
        var d = new Driver();
        for (var matches = 0; matches < 8; matches++) d.Show(Routes, List with { Matches = matches % 2 }, 2);
        Assert.Equal((BookingAt.Finding, 0), (d.At, d.Asked.Count));
    }

    [Fact]
    public void A_form_of_another_route_is_not_taken()
    {
        var d = new Driver().Show(Form, Filled(Values()) with { To = "XEXD" }, 20);
        Assert.Equal((BookingAt.Differs, "To", "XEXB", "XEXD", 0),
            (d.At, d.Steps.Step.Label, d.Steps.Step.Flight, d.Steps.Step.Shown, d.Asked.Count));
    }

    [Theory]
    [InlineData(0, BookingAt.NoAircraft)]
    [InlineData(2, BookingAt.SeveralAircraft)]
    public void Aircraft_matches(int options, BookingAt at)
    {
        var d = new Driver().Show(Form, Filled(Values()) with { Aircraft = "", AircraftOptions = options }, 20);
        Assert.Equal((at, "X-EXMP"), (d.At, d.Steps.Step.Flight));
        Assert.Equal(["search"], d.Acts);
    }

    [Fact]
    public void What_wayPoint_typed_to_search_is_not_a_choice()
    {
        var empty = Filled(Values()) with { Aircraft = "" };
        var d = new Driver().Show(Form, empty, 1).Show(Form, empty with { Aircraft = "X-EXMP" }, 20);
        Assert.Equal((BookingAt.NoAircraft, 0), (d.At, d.Presses));
    }

    [Fact]
    public void A_time_that_jumps_back_is_a_stop_and_not_a_second_try()
    {
        var d = new Driver().Show(Form, Filled(Values()) with { Time = "10:05" }, 20);
        Assert.Equal((BookingAt.Differs, "Departure time", "11:00", "10:05"),
            (d.At, d.Steps.Step.Label, d.Steps.Step.Flight, d.Steps.Step.Shown));
        Assert.Equal(["time"], d.Acts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_network_that_cannot_be_set(bool offered)
    {
        var d = new Driver(Values(online: true)).Show(Form, Filled(Values()) with { NetworkOffered = offered }, 20);
        Assert.Equal((BookingAt.Differs, "Network", "VATSIM", "Offline"), (d.At, d.Steps.Step.Label, d.Steps.Step.Flight, d.Steps.Step.Shown));
        Assert.Equal(offered ? 1 : 0, d.Acts.Count());
    }

    [Fact]
    public void No_zone_stops()
    {
        var d = new Driver().Show(Form, Filled(Values()) with { Zones = [] }, 20);
        Assert.Equal((BookingAt.NoTimeZone, 0, 0), (d.At, d.Acts.Count(), d.Presses));
    }

    [Fact]
    public void A_callsign_that_differs()
    {
        var d = new Driver(Values(callsign: "XMP123")).Show(Form, Filled(Values()), 20);
        Assert.Equal((BookingAt.Differs, "Callsign", "XMP900", 0), (d.At, d.Steps.Step.Label, d.Steps.Step.Shown, d.Presses));
        var same = new Driver(Values(callsign: "XMP900")).Show(Form, Filled(Values()), 20);
        Assert.Equal(1, same.Presses);
    }

    [Fact]
    public void Not_ready_no_button_and_a_refusal_stop()
    {
        var ready = Filled(Values());
        Assert.Equal(BookingAt.NotReady, new Driver().Show(Form, ready with { ReadyToDispatch = false }, 20).At);
        Assert.Equal(BookingAt.NoButton, new Driver().Show(Form, ready with { Buttons = 0 }, 20).At);
        var d = new Driver().Show(Form, ready with { Messages = ["<b>No</b>"] }, 20);
        Assert.Equal((BookingAt.Refused, "<b>No</b>", 0), (d.At, d.Steps.Step.Shown, d.Presses));
    }

    [Theory]
    [InlineData("From")]
    [InlineData("To")]
    [InlineData("Aircraft")]
    [InlineData("Network")]
    [InlineData("Departure time")]
    public void Each_missing_field_stops(string label)
    {
        var all = Filled(Values());
        var look = label switch
        {
            "From" => all with { From = null }, "To" => all with { To = null }, "Aircraft" => all with { Aircraft = null },
            "Network" => all with { Network = null }, _ => all with { Time = null },
        };
        var d = new Driver().Show(Form, look, 20);
        Assert.Equal((BookingAt.Missing, label, 0), (d.At, d.Steps.Step.Label, d.Presses));
    }

    [Fact]
    public void After_a_form_stop_nothing_is_touched_until_a_new_form()
    {
        var d = new Driver().Show(Form, Filled(Values()) with { Zones = [] }, 20).Show(Form, Filled(Values()), 20);
        Assert.Empty(d.Asked);
        d.Show(Routes, List, 1).Show(Form, Filled(Values()), 6);
        Assert.Equal(1, d.Presses);
    }

    [Fact]
    public void A_refusal_after_the_press_is_said_and_no_second_press_follows()
    {
        var d = new Driver().Show(Form, Filled(Values()), 6);
        d.Press();
        d.Show(Form, Filled(Values()) with { Messages = ["Not allowed"] }, 6);
        Assert.Equal((BookingAt.Refused, "Not allowed", 1), (d.At, d.Steps.Step.Shown, d.Presses));
        d.Show(Form, Filled(Values()), 20);
        Assert.Equal(1, d.Presses);
    }

    [Fact]
    public void A_refusal_on_the_form_loaded_anew_is_still_said()
    {
        var d = new Driver().Show(Form, Filled(Values()), 6);
        d.Press();
        d.Show(Base + "dispatch/1/2/", Filled(Values()) with { Messages = ["Not allowed"] }, 6);
        Assert.Equal((BookingAt.Refused, 1), (d.At, d.Presses));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void No_answer_after_the_press(bool? clicked)
    {
        var d = new Driver().Show(Form, Filled(Values()), 6);
        d.Press(clicked);
        d.Show(Form, Filled(Values()), 70);
        Assert.Equal((BookingAt.CantTell, 1), (d.At, d.Presses));
    }

    [Theory]
    // The pilot presses after a stop on the form: from the form straight to the booking.
    [InlineData(true, null, null, true)]
    // The page names another route.
    [InlineData(true, "XEXC", "XEXB", false)]
    // Elsewhere first: only labelled airports that agree are taken.
    [InlineData(false, "XEXA", "XEXB", true)]
    [InlineData(false, null, null, false)]
    public void The_pilots_own_press_counts_when_it_matches(bool straight, string? from, string? to, bool booked)
    {
        var d = new Driver().Show(Form, Filled(Values()) with { Zones = [] }, 20);
        if (!straight) d.Show(Base + "home", Blank, 2);
        d.Show(Booking, Blank with { From = from, To = to }, 1);
        Assert.Equal(booked ? BookingAt.Booked : BookingAt.BookingOpen, d.At);
    }

    [Fact]
    public void An_older_booking_of_the_same_route_is_never_taken()
    {
        var older = Blank with { From = "XEXA", To = "XEXB" };
        var d = new Driver().Show(Booking, older, 2).Show(Routes, List, 6).Show(Form, Filled(Values()) with { Zones = [] }, 2)
            .Show(Booking, older, 2);
        Assert.Equal(BookingAt.BookingOpen, d.At);
        Assert.Empty(d.Asked.OfType<BookingNext.Finished>());
    }

    [Fact]
    public void An_open_booking_seen_after_the_press_is_remembered()
    {
        var d = new Driver().Show(Form, Filled(Values()), 6);
        d.Press(false);
        d.Show(Form, Filled(Values()) with { AdditionalBooking = true }, 2).Show(Booking, Blank, 1);
        Assert.NotEqual(BookingAt.Booked, d.At);
        Assert.Empty(d.Asked.OfType<BookingNext.Finished>());
    }

    [Fact]
    public void With_the_press_used_the_steps_only_watch()
    {
        var d = new Driver(pressed: true).Show(Routes, List, 10).Show(Form, Filled(Values()) with { Aircraft = "" }, 10);
        Assert.Equal((BookingAt.CantTell, 0), (d.At, d.Asked.Count));
        d.Show(Booking, Blank with { From = "XEXA", To = "XEXB" }, 1);
        Assert.Equal(BookingAt.Booked, d.At);
    }

    [Fact]
    public void A_robot_check_is_said_after_5_s_and_nothing_is_done_until_it_is_gone()
    {
        var d = new Driver().Show(Routes, List with { Robot = true }, 5);
        Assert.Equal((BookingAt.Opening, 0), (d.At, d.Asked.Count));
        d.Show(Routes, List with { Robot = true }, 20);
        Assert.Equal((BookingAt.RobotCheck, 0), (d.At, d.Asked.Count));
        d.Show(Routes, List);
        Assert.Equal((BookingAt.FormOpening, "dispatch"), (d.At, Assert.Single(d.Acts)));
    }

    [Fact]
    public void A_robot_check_that_goes_at_once_is_never_said()
    {
        var d = new Driver().Show(Routes, List with { Robot = true }, 4).Show(Routes, List, 1);
        d.Show(Routes, List with { Robot = true }, 4);
        Assert.NotEqual(BookingAt.RobotCheck, d.At);
    }

    [Fact]
    public void A_robot_check_that_leaves_the_pilot_elsewhere_opens_the_list_once_more()
    {
        var d = new Driver().Show(Base + "home", Blank with { Robot = true }, 8).Show(Base + "home", Blank, 8);
        Assert.Single(d.Asked.OfType<BookingNext.Reopen>());
    }

    [Fact]
    public void A_robot_check_after_the_press_is_said_and_then_waited_on_afresh_with_no_second_press()
    {
        var v = Values();
        var d = new Driver(v).Show(Form, Filled(v), 5);
        d.Press();
        d.Show(Form, Filled(v) with { Robot = true }, 90);
        Assert.Equal(BookingAt.RobotCheck, d.At);
        d.Show(Form, Filled(v), 50);
        Assert.Equal((BookingAt.Pressed, 1), (d.At, d.Presses));
        d.Show(Form, Filled(v), 15);
        Assert.Equal((BookingAt.CantTell, 1), (d.At, d.Presses));
    }

    [Fact]
    public void The_booking_page_is_known_under_a_robot_check()
    {
        var v = Values();
        var d = new Driver(v).Show(Form, Filled(v), 5);
        d.Press();
        d.Show(Booking, Blank with { Robot = true }, 1);
        Assert.Equal(BookingAt.Booked, d.At);
    }

    [Fact]
    public void Which_steps_wait_for_the_pilot() =>
        Assert.Equal([BookingAt.SignedOut, BookingAt.ChooseAirline, BookingAt.RobotCheck],
            Enum.GetValues<BookingAt>().Where(a => new BookingStep(a).Waits));

    public static TheoryData<string, string, SessionState?> Sessions => new()
    {
        { "https://vamsys.io/login", "signIn", SessionState.SignedOut },
        { Routes, "signIn", SessionState.SignedOut },
        { Routes, "list", SessionState.SignedIn },
        { Routes, "unread", null },
        { Form, "from", SessionState.SignedIn },
        { Form, "unread", null },
        { Booking, "unread", SessionState.SignedIn },
        { Base + "home", "open", SessionState.SignedIn },
        // The choice page never says signed out, nor anything else.
        { "https://airline.example/select", "unread", null },
        { "https://airline.example/select", "signIn", null },
        { Base + "home", "unread", null },
        // A challenge needs the pilot: sign-in needed, never "can't tell".
        { Base + "home", "robot", SessionState.SignedOut },
        { "https://airline.example/two-factor-challenge", "unread", SessionState.SignedOut },
        { Routes, "loading", null },
        { Routes, "moved", null },
    };

    [Theory, MemberData(nameof(Sessions))]
    public void What_a_look_says_about_the_session(string address, string page, SessionState? session)
    {
        var look = page switch
        {
            "signIn" => Blank with { SignIn = true },
            "from" => Blank with { From = "XEXA" },
            "open" => Blank with { AdditionalBooking = true },
            "robot" => Blank with { Robot = true },
            "loading" => List with { Ready = false },
            "list" or "moved" => List,
            _ => Blank,
        };
        var uri = new Uri(address);
        Assert.Equal(session, BookingSteps.Session(look with { Path = page == "moved" ? "/other" : uri.AbsolutePath }, uri, VamsysPages.Paths));
    }
}
