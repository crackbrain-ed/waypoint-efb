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

    private sealed class Driver(BookingValues? values = null, bool lookOnly = false, bool checkFirst = false)
    {
        public BookingSteps Steps { get; } = new(VamsysPages.Paths, values ?? Values(), lookOnly, checkFirst: checkFirst);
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

        /// <summary>A page that was loaded, be it at the same address.</summary>
        public Driver Came(string address, BookingLook look, double seconds = 4)
        {
            _address = "";
            return Show(address, look, seconds);
        }

        public void Press(bool? clicked = true, bool notices = false) => Steps.PressMade(clicked, Support.At(_t), Support.At(_t), notices: notices);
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

    private static BookingValues Soon => Values() with { Departure = default, Soon = true };
    private static DateTimeOffset Pressed(Driver d) => Assert.Single(d.Asked.OfType<BookingNext.Press>()).Values.Departure;

    /// <summary>The looks begin at 10:00 UTC. The form's own time may be hours ahead, or in another zone: nothing is typed over it.</summary>
    [Theory]
    [InlineData("10:08", "time", "UTC", 8)]
    [InlineData("18:30", "time", "UTC", 510)]
    [InlineData("12:08", "time", "UTC+2", 8)]
    [InlineData("2026-01-11T00:30", "datetime-local", "UTC", 870)]
    public void Without_a_chosen_time_the_form_keeps_its_own_and_it_is_the_one_booked(string shown, string kind, string zone, int minutes)
    {
        var d = new Driver(Soon).Show(Form, Filled(Soon) with { Time = shown, TimeKind = kind, Zones = [zone] }, 30);
        Assert.Empty(d.Acts);
        Assert.Equal(At(minutes * 60), Pressed(d));
    }

    [Fact]
    public void An_empty_time_gets_ten_minutes_from_then_and_not_from_the_start()
    {
        var empty = Filled(Soon) with { Time = "" };
        // Half an hour before the sign-in and the form.
        var d = new Driver(Soon).Show("https://vamsys.io/login", Blank with { SignIn = true }, 1800).Show(Routes, List).Show(Form, empty, 4);
        Assert.Equal(["dispatch", "time"], d.Acts);
        Assert.Contains("\"10:40\"", d.Asked.OfType<BookingNext.Act>().Last().Command);
        d.Show(Form, empty with { Time = "10:40" }, 10);
        Assert.Equal((2, At(2400)), (d.Acts.Count(), Pressed(d)));
    }

    [Theory]
    // It stays empty, or what it shows is no time: typed once, then the pilot's.
    [InlineData("", BookingAt.Differs, 1)]
    [InlineData("ten past", BookingAt.Differs, 1)]
    // A time that is gone, without a day.
    [InlineData("08:00", BookingAt.DayUnclear, 0)]
    [InlineData(null, BookingAt.Missing, 0)]
    public void Without_a_time_to_book_it_stops_and_presses_nothing(string? shown, BookingAt at, int acts)
    {
        var d = new Driver(Soon).Show(Form, Filled(Soon) with { Time = shown }, 40);
        Assert.Equal((at, acts, 0), (d.At, d.Acts.Count(), d.Presses));
    }

    [Fact]
    public void A_chosen_time_is_typed_with_its_day_over_the_forms_own()
    {
        var v = Values() with { Departure = At(14.5 * 3600) };
        var form = Filled(v) with { Time = "2026-01-10T10:10", TimeKind = "datetime-local" };
        var d = new Driver(v).Show(Form, form, 4);
        Assert.Contains("\"2026-01-11T00:30\"", d.Asked.OfType<BookingNext.Act>().Single().Command);
        d.Show(Form, form with { Time = "2026-01-11T00:30" }, 10);
        Assert.Equal(v.Departure, Pressed(d));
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
    public void A_look_with_an_open_press_only_watches()
    {
        var d = new Driver(lookOnly: true).Show(Routes, List, 10).Show(Form, Filled(Values()) with { Aircraft = "" }, 10);
        Assert.Equal((new BookingStep(BookingAt.CantTell) { Looked = true }, 0), (d.Steps.Step, d.Asked.Count));
        d.Show(Booking, Blank with { From = "XEXA", To = "XEXB" }, 1);
        Assert.Equal(BookingAt.Booked, d.At);
    }

    /// <summary>The sign of an open booking does not say whose it is, and does not hide this flight's own.</summary>
    [Fact]
    public void A_look_takes_only_a_booking_page_with_both_codes_for_the_booking()
    {
        var d = new Driver(lookOnly: true).Show(Routes, List with { AdditionalBooking = true }, 2);
        Assert.Equal(BookingAt.Opening, d.At);
        d.Show(Routes, List with { AdditionalBooking = true }, 2);
        Assert.Equal(BookingAt.AlreadyBooked, d.At);
        foreach (var (from, to) in new (string?, string?)[] { (null, null), ("XEXA", null), (null, "XEXB"), ("", ""), ("XEXA", "XEXC"), ("XEXB", "XEXA") })
            d.Show(Booking, Blank with { From = from, To = to }, 5);
        // The sign stays said once, also where it is gone: the plan is read once for it.
        d.Show(Routes, List, 10);
        Assert.Equal((BookingAt.AlreadyBooked, 0), (d.At, d.Asked.Count));
        d.Show(Booking, Blank with { From = "XEXA", To = "XEXB" }, 1);
        Assert.Equal("900", Assert.IsType<BookingNext.Finished>(Assert.Single(d.Asked)).Number);
    }

    /// <summary>A1-R4: what stands in the way of a look is said, and the look goes on after it.</summary>
    [Fact]
    public void A_look_signed_out_says_so_and_goes_on_after_the_sign_in()
    {
        var d = new Driver(lookOnly: true).Show("https://vamsys.io/login", Blank with { SignIn = true }, 30);
        Assert.Equal((BookingAt.SignedOut, 0), (d.At, d.Asked.Count));
        d.Show("https://airline.example/two-factor-challenge", Blank, 20);
        Assert.Equal((BookingAt.SignedOut, 0), (d.At, d.Asked.Count));
        d.Show(Base + "home", Blank, 8);
        Assert.IsType<BookingNext.Reopen>(Assert.Single(d.Asked));
        d.Show("https://airline.example/select", Blank, 5);
        Assert.Equal(BookingAt.ChooseAirline, d.At);
        d.Show(Routes, List with { Robot = true }, 8);
        Assert.Equal(BookingAt.RobotCheck, d.At);
        d.Show(Routes, List, 1);
        Assert.Equal(BookingAt.Finding, d.At);
        d.Show(Routes, List);
        Assert.Equal((new BookingStep(BookingAt.CantTell) { Looked = true }, 1), (d.Steps.Step, d.Asked.Count));
        // The pilot goes on looking in that window: what the look read stays said.
        d.Show(Base + "home", Blank, 30).Show(Routes, Blank, 30);
        Assert.Equal(new BookingStep(BookingAt.CantTell) { Looked = true }, d.Steps.Step);
    }

    [Theory]
    [InlineData("unread", BookingAt.ListUnread)]
    [InlineData("other", BookingAt.PageChanged)]
    [InlineData("loading", BookingAt.NoAnswer)]
    [InlineData("changed", BookingAt.OtherAirline)]
    public void A_look_that_could_not_be_made_is_not_taken_for_no_booking(string page, BookingAt at)
    {
        var d = new Driver(lookOnly: true);
        if (page == "unread") d.Show(Routes, Blank, 12);
        else if (page == "other") d.Show(Base + "overview", Blank, 12);
        else if (page == "loading") d.Show(Routes, Blank with { Ready = false }, 62);
        else d.Show(Base + "changed", Blank with { Changed = true }, 1).Show(Routes, List, 10);
        Assert.Equal((at, false, 0), (d.At, d.Steps.Step.Looked, d.Asked.Count));
    }

    /// <summary>A2a-R5: only a booking page with both airports of the press ends it. A look without airports, of a changed file, never does.</summary>
    [Theory]
    [InlineData("XEXA", "XEXC")]
    [InlineData("XEXC", "XEXB")]
    [InlineData(null, "XEXB")]
    [InlineData("XEXA", null)]
    [InlineData("XEXA", "XEXB", false)]
    [InlineData("", "", false)]
    public void A_booking_page_with_other_airports_or_one_unread_ends_no_look(string? from, string? to, bool known = true)
    {
        var d = new Driver(known ? null : BookingValues.None, lookOnly: true).Show(Booking, Blank with { From = from, To = to }, 20);
        Assert.Equal((BookingAt.AlreadyBooked, 0), (d.At, d.Asked.Count));
    }

    /// <summary>A1-R5: whatever a page shows, a look acts on none and asks for no press.</summary>
    [Fact]
    public void A_look_acts_on_no_page()
    {
        var v = Values();
        BookingLook[] looks = [Blank, List, Filled(v), List with { Matches = 0, More = true }, List with { PageSizeOffered = true }, List with { Matches = 3 }, List with { Departures = ["XEXC"] },
            Filled(v) with { Aircraft = null }, Filled(v) with { Network = "Another", Time = "09:00" }, Filled(v) with { Messages = ["No."] }, List with { AdditionalBooking = true }];
        foreach (var address in new[] { Routes, Form, Booking, Base + "home", "https://airline.example/select" })
            foreach (var look in looks)
            {
                var d = new Driver(v, lookOnly: true).Show(address, look, 40);
                Assert.Equal((0, 0), (d.Acts.Count(), d.Presses));
                d.Show(Form, Filled(v), 40).Show(Routes, List, 40).Show(Form, Filled(v), 40);
                Assert.Equal((0, 0), (d.Acts.Count(), d.Presses));
            }
    }

    /// <summary>Only the job that was to press can say that it did not.</summary>
    [Fact]
    public void Only_a_press_that_was_not_clicked_is_said_not_to_be_made()
    {
        foreach (var (clicked, notMade) in new (bool?, bool)[] { (true, false), (null, false), (false, true) })
        {
            var d = new Driver().Show(Form, Filled(Values()), 6);
            Assert.Null(d.Steps.Step.NotMade);
            d.Press(clicked);
            Assert.Equal(notMade, d.Steps.Step.NotMade is not null);
        }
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

    private const string NoticeList = "https://airline.example/phoenix/notams", OneNotice = NoticeList + "/12";

    /// <summary>The airline's page of notices, or one of them.</summary>
    private static BookingLook Notices(int? unread = null, bool said = false) => Blank with { Notices = new(said, true, unread) };
    /// <summary>Unread ones are marked, and a next page may hold more.</summary>
    private static readonly BookingLook Marked = Blank with { Notices = new(false, true, null) { Marked = true } };
    private static readonly BookingLook Read = Blank with { Notices = new(false, false, null) { Reading = true } };

    private static BookingStep First(int? unread) => new(BookingAt.NoticesFirst) { Notices = unread };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Notices_are_waited_for_with_one_load_after_a_move_of_the_pilots_and_the_booking_then_goes_on_to_one_press(bool checkFirst)
    {
        var v = Values();
        var d = new Driver(v, checkFirst: checkFirst).Show(NoticeList, Notices(3, said: true), 600);
        Assert.Equal((First(3), 0), (d.Steps.Step, d.Asked.Count));
        // One is read after the other. The list still marks the rest, so nothing is opened.
        d.Show(OneNotice, Read, 600).Show(NoticeList, Notices(2), 600).Show(OneNotice, Read, 600);
        Assert.Equal((First(2), 0), (d.Steps.Step, d.Asked.Count));
        d.Show(NoticeList, Marked, 600);
        Assert.Equal((First(null), 0), (d.Steps.Step, d.Asked.Count));
        // The list says nothing any more: one look at the flights. Sent back, the address alone tells that they still stand.
        d.Show(NoticeList, Notices(), 600);
        Assert.IsType<BookingNext.Reopen>(Assert.Single(d.Asked));
        d.Came(NoticeList, Notices(), 600);
        Assert.Equal((First(null), 1), (d.Steps.Step, d.Asked.Count));
        d.Show(OneNotice, Read, 600).Show(Base + "home", Blank, 600);
        Assert.Equal((BookingAt.NoticesFirst, 2), (d.At, d.Asked.OfType<BookingNext.Reopen>().Count()));
        d.Came(Routes, List);
        Assert.Equal((BookingAt.FormOpening, "dispatch"), (d.At, Assert.Single(d.Acts)));
        d.Show(Form, Filled(v), 5);
        d.Press();
        Assert.Equal((1, BookingAt.Pressed), (d.Presses, d.At));
    }

    [Fact]
    public void Notices_after_the_press_bring_no_second_press_and_no_load()
    {
        var v = Values();
        var d = new Driver(v).Show(Form, Filled(v), 5);
        d.Press();
        var asked = d.Asked.Count;
        d.Show(NoticeList, Notices(2), 600);
        Assert.Equal(First(2), d.Steps.Step);
        d.Show(OneNotice, Read, 600);
        Assert.Equal(First(2), d.Steps.Step);
        d.Show(NoticeList, Notices(), 50);
        Assert.Equal(BookingAt.Pressed, d.At);
        d.Show(Routes, List, 50).Show(Form, Filled(v), 50);
        Assert.Equal((BookingAt.CantTell, 1, asked), (d.At, d.Presses, d.Asked.Count));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Notices_that_come_up_before_the_click_are_waited_for_and_the_list_then_shows_first_that_none_is_open(bool open)
    {
        var v = Values();
        var d = new Driver(v).Show(Form, Filled(v), 5);
        d.Press(clicked: false, notices: true);
        Assert.Equal(BookingAt.NoticesFirst, d.At);
        Assert.NotNull(d.Steps.Step.NotMade);
        var asked = d.Asked.Count;
        d.Show(Form, Filled(v) with { Notices = new(true, false, 2) }, 600).Show(OneNotice, Read, 600);
        Assert.Equal((First(2), asked), (d.Steps.Step, d.Asked.Count));
        d.Show(Base + "home", Blank, 60);
        Assert.IsType<BookingNext.Reopen>(d.Asked[^1]);
        d.Came(Routes, List with { AdditionalBooking = open });
        d.Show(Form, Filled(v) with { AdditionalBooking = open }, 5);
        Assert.Equal((open ? BookingAt.AlreadyBooked : BookingAt.Checking, open ? 1 : 2), (d.At, d.Presses));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_notice_the_pilot_has_open_is_never_taken_away(bool lookOnly)
    {
        // After a sign-in, after a security check and after the list: each of them else opens the flights from any other page.
        foreach (var before in new[] { Blank with { SignIn = true }, Blank with { Robot = true }, Notices(1, said: true) })
        {
            var d = new Driver(lookOnly: lookOnly).Show(NoticeList, before, 8).Show(OneNotice, Read, 1200);
            // What the page opens in its place, such as a document, can't be looked at.
            d.Show(OneNotice, Read with { Ready = false }, 600);
            Assert.Equal((BookingAt.NoticesFirst, 0), (d.At, d.Asked.Count));
        }
    }

    [Fact]
    public void A_security_check_before_the_notices_makes_no_row_of_loads()
    {
        var d = new Driver().Came(NoticeList, Blank with { Robot = true }, 2).Came(NoticeList, Notices(), 600);
        Assert.Equal((BookingAt.NoticesFirst, 0), (d.At, d.Asked.Count));
        d.Show(Base + "home", Blank, 20);
        for (var i = 0; i < 3; i++) d.Came(NoticeList, Blank with { Robot = true }, 8);
        d.Came(NoticeList, Notices(), 600);
        Assert.Equal((BookingAt.NoticesFirst, 1), (d.At, d.Asked.Count));
    }

    [Fact]
    public void Signed_in_to_a_list_of_notices_that_marks_none_the_flights_are_asked_for_once()
    {
        var d = new Driver().Show("https://vamsys.io/login", Blank with { SignIn = true }, 5).Show(NoticeList, Notices(), 20);
        Assert.IsType<BookingNext.Reopen>(Assert.Single(d.Asked));
        d.Came(NoticeList, Notices(), 600);
        Assert.Equal((BookingAt.NoticesFirst, 1), (d.At, d.Asked.Count));
    }

    [Fact]
    public void A_look_before_the_notices_finds_neither_a_booking_nor_none()
    {
        var d = new Driver(lookOnly: true).Show(NoticeList, Notices(1), 120);
        Assert.Equal((First(1), 0), (d.Steps.Step, d.Asked.Count));
        d.Show(Base + "home", Blank, 60);
        Assert.IsType<BookingNext.Reopen>(Assert.Single(d.Asked));
        d.Came(Routes, List);
        Assert.Equal(new BookingStep(BookingAt.CantTell) { Looked = true }, d.Steps.Step);
        // What it read stays, also where the pilot opens the notices after it.
        d.Show(NoticeList, Notices(1), 60).Show(OneNotice, Read, 60);
        Assert.Equal((true, 1), (d.Steps.Step.Looked, d.Asked.Count));
        // Also where the pilot had to sign in before the look.
        d = new Driver(lookOnly: true).Show("https://vamsys.io/login", Blank with { SignIn = true }, 5).Show(Routes, List).Show(NoticeList, Notices(1), 60).Show(OneNotice, Read, 60);
        Assert.Equal((true, 0), (d.Steps.Step.Looked, d.Asked.Count));
    }

    [Fact]
    public void An_open_booking_is_said_before_the_notices() =>
        Assert.Equal(BookingAt.BookingOpen, new Driver().Show(NoticeList, Notices(2) with { AdditionalBooking = true }, 20).At);

    [Fact]
    public void Which_steps_wait_for_the_pilot() =>
        Assert.Equal([BookingAt.SignedOut, BookingAt.ChooseAirline, BookingAt.RobotCheck, BookingAt.NoticesFirst],
            Enum.GetValues<BookingAt>().Where(a => new BookingStep(a).Waits));

    public static TheoryData<string, string, SessionState?> Sessions => new()
    {
        { "https://vamsys.io/login", "signIn", SessionState.SignedOut },
        { Routes, "signIn", SessionState.SignedOut },
        { Routes, "list", SessionState.SignedIn },
        { Routes, "unread", null },
        { Form, "from", SessionState.SignedIn },
        { NoticeList, "notices", SessionState.SignedIn },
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
            "notices" => Notices(2),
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
