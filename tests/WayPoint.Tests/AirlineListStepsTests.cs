using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The reading of the airline's lists on looks of its pages, with a window that says what the test tells it to.</summary>
public sealed class AirlineListStepsTests
{
    private const string Base = "https://airline.example/phoenix/flight-center/";

    /// <summary>A clock that moves only when the test moves it, so the window's own watch never runs.</summary>
    private sealed class Still : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Never();

        private sealed class Never : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => default;
        }
    }

    internal sealed class Window(Uri start) : IPageWindow
    {
        private int _document = 1;
        public Uri Address = start;
        public string Title = "";
        public bool SignIn, Robot, ListRead = true, Closed;
        public string?[] Rows = ["XEXB"];
        /// <summary>The operator of every row; the airline pressed on the choice page and how many it offered.</summary>
        public string Operator = "Example Air";
        public string? Chosen;
        public int? Choices;
        public string[] Aircraft = [];
        /// <summary>The menu says a booking is open, what the list calls its airport, and what the booking page shows.</summary>
        public bool Open;
        public string? ListName, BookedFrom, BookedTo;
        /// <summary>Said instead of the list, when the page is of another shape.</summary>
        public string? Raw;
        public List<string> Acts { get; } = [];
        public int Fronts, Hides;

        public void Move(string page) => (Address, _document) = (new(Base + page), _document + 1);

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            using var asked = JsonDocument.Parse(command);
            if (acts) Acts.Add(asked.RootElement.GetProperty("do").GetString()!);
            var answer = JsonSerializer.Serialize(new
            {
                ready = true, origin = _document, path = Address.AbsolutePath, signIn = SignIn, robot = Robot, listRead = ListRead, more = false,
                pageSize = false, mark = string.Join(',', Rows),
                rows = Rows.Select(to => new
                {
                    to, from = Open ? null : "XEXA", flight = "XAMPLE" + to![3..], @operator = Operator, types = "XTWN", departs = "10:05", arrives = "12:05",
                    duration = "2:00", days = "Daily", zones = new[] { "UTC" },
                }),
                from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Aircraft,
                chosen = Chosen, choices = Choices, open = Open, listName = ListName,
                bookedFrom = Address.AbsolutePath.EndsWith("/booking") ? BookedFrom : null, bookedTo = Address.AbsolutePath.EndsWith("/booking") ? BookedTo : null,
            });
            return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, Raw ?? answer));
        }

        public void Go(Uri address) => (Address, _document) = (address, _document + 1);
        public void Front() => Fronts++;
        public void Hide() => Hides++;
        public void Close() => Closed = true;
    }

    internal sealed class Pages : IPageWindowHost
    {
        public List<Window> Opened { get; } = [];
        public Func<bool> MayShow { get; set; } = () => false;

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            var window = new Window(request.Start) { Title = request.Title };
            Opened.Add(window);
            return window;
        }

        /// <summary>Why the booking page may not be opened now.</summary>
        public OutsideHold? Held;
        public OutsideHold? Until(Uri address, int kept = 0) => address.AbsolutePath.EndsWith("/booking") ? Held : null;

        public void Dispose() { }
    }

    private sealed class Reading
    {
        public readonly Pages Pages = new();
        public readonly Still Clock = new();
        public readonly List<SessionState> Sessions = [];
        public readonly List<string> Log = [];
        public readonly AirlineListWindow Lists;
        public readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);

        public Reading() => Lists = new(Pages, Clock, s => s, Log.Add, session: Sessions.Add);

        public Window Window => Pages.Opened[^1];
        public ListsAt At => Lists.View.At;

        public async Task<Reading> Look(int seconds = 6)
        {
            for (var i = 0; i < seconds; i++)
            {
                Clock.Now += TimeSpan.FromSeconds(1);
                await Lists.LookAsync();
            }
            return this;
        }

        public async Task<Reading> Read(bool again = false)
        {
            Lists.Read(Site, again);
            return await Look();
        }
    }

    [Fact]
    public async Task A_read_is_kept_and_not_made_again_until_asked_or_old()
    {
        var reading = await new Reading().Read();
        Assert.Equal((ListsAt.Ready, false), (reading.At, reading.Lists.Busy));
        Assert.True(reading.Window.Closed);
        await reading.Read();
        Assert.Single(reading.Pages.Opened);
        await reading.Read(again: true);
        Assert.Equal(2, reading.Pages.Opened.Count);
        reading.Clock.Now += AirlineListWindow.Kept;
        await reading.Read();
        Assert.Equal(3, reading.Pages.Opened.Count);
    }

    [Fact]
    public async Task An_hour_of_presses_leaves_ten_turns_and_a_booking_still_opens_its_pages()
    {
        var clock = new Still();
        var calls = new OutsideCalls(null, clock, _ => { });
        var pages = new Pages();
        var gated = new OutsidePages(pages, calls, clock);
        var site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        var lists = new AirlineListWindow(gated, clock, s => s);
        int Turns() => calls.Today().GetValueOrDefault(OutsideSite.VamsysPage);
        Assert.Null(lists.Read(site, again: true));
        for (var i = 0; i < 6; i++)
        {
            clock.Now += TimeSpan.FromSeconds(1);
            await lists.LookAsync();
        }
        var read = lists.View;
        Assert.Equal(ListsAt.Ready, read.At);
        // A hundred presses at once open one window.
        for (var i = 0; i < 100; i++) Assert.Null(lists.Read(site, again: true));
        Assert.Equal((2, 2), (pages.Opened.Count, Turns()));
        OutsideHold? held = null;
        for (var i = 0; i < 600; i++)
        {
            lists.Stop();
            clock.Now += TimeSpan.FromSeconds(5);
            held = lists.Read(site, again: true);
        }
        Assert.Equal((50, "wayPoint has read vAMSYS 50 times this hour, which is its own limit. It can read again at 09:00Z."), (Turns(), held?.Words));
        Assert.Equal((ListsAt.Ready, read.ReadAt, read.Flights.Count), (lists.View.At, lists.View.ReadAt, lists.View.Flights.Count));
        // The reading that says where a jumpseat went, and a booking: they may.
        Assert.Null(lists.Read(site, again: true, needed: true));
        Assert.Equal(51, Turns());
        lists.Stop();
        clock.Now += TimeSpan.FromSeconds(5);
        Assert.Null(gated.Until(site.Start));
        gated.Open(new("Booking", site.Start, site.Rules, ""), end => Assert.Fail($"{end}"));
        Assert.Equal((52, 52), (Turns(), pages.Opened.Count));
    }

    [Fact]
    public void A_list_never_read_takes_the_kept_turns_and_past_the_last_says_so()
    {
        var clock = new Still();
        var calls = new OutsideCalls(null, clock, _ => { });
        var site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        for (var i = 0; i < 55; i++)
        {
            calls.Take(OutsideSite.VamsysPage);
            clock.Now += TimeSpan.FromSeconds(2);
        }
        var lists = new AirlineListWindow(new OutsidePages(new Pages(), calls, clock), clock, s => s);
        Assert.Null(lists.Read(site, again: true));
        Assert.Equal(ListsAt.Reading, lists.View.At);
        calls.Answered(OutsideSite.VamsysPage, 429, TimeSpan.FromMinutes(5));
        lists.Stop();
        var closed = 0;
        Assert.Null(lists.Read(site, again: true, () => closed++));
        Assert.Equal((ListsAt.Limited, 300, 0), (lists.View.At, lists.View.LimitSeconds, closed));
        Assert.StartsWith("vAMSYS asked wayPoint to wait. It can ask again at ", lists.View.Limit);
    }

    [Fact]
    public async Task The_read_time_shown_is_of_the_flights_day_and_the_age_is_the_PCs()
    {
        // A replay's day is apart from the PC's clock, and the page shows the replay's.
        var reading = new Reading();
        var day = reading.Clock.Now.AddDays(-300);
        var pages = reading.Pages;
        var lists = new AirlineListWindow(pages, reading.Clock, s => s, today: () => day);
        lists.Read(reading.Site, again: false);
        for (var i = 0; i < 6; i++)
        {
            reading.Clock.Now += TimeSpan.FromSeconds(1);
            await lists.LookAsync();
        }
        Assert.Equal((ListsAt.Ready, (DateTimeOffset?)day), (lists.View.At, lists.View.ReadAt));
        lists.Read(reading.Site, again: false);
        Assert.Single(pages.Opened);
        reading.Clock.Now += AirlineListWindow.Kept;
        lists.Read(reading.Site, again: false);
        Assert.Equal(2, pages.Opened.Count);
    }

    [Fact]
    public async Task A_failed_second_read_keeps_the_old_list_and_its_time()
    {
        var reading = await new Reading().Read();
        var before = reading.Lists.View;
        reading.Lists.Read(reading.Site, again: true);
        reading.Window.ListRead = false;
        await reading.Look(120);
        var after = reading.Lists.View;
        Assert.Equal((ListsAt.Unreadable, before.ReadAt), (after.At, after.ReadAt));
        Assert.Equal(before.Flights.Select(f => f.To), after.Flights.Select(f => f.To));
        // The page wayPoint can't read is shown as it is, for the pilot to see; Fly says why.
        Assert.Equal((false, 1), (reading.Window.Closed, reading.Window.Fronts));
        // "Read again" starts afresh in a new window.
        reading.Lists.Read(reading.Site, again: true);
        Assert.True(reading.Pages.Opened[^2].Closed);
        Assert.Equal(3, reading.Pages.Opened.Count);
    }

    [Fact]
    public async Task Signed_out_the_window_waits_and_goes_on_once_the_pilot_is_in()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Window.SignIn = true;
        await reading.Look(200);
        Assert.Equal((ListsAt.SignedOut, false), (reading.At, reading.Window.Closed));
        Assert.Contains(SessionState.SignedOut, reading.Sessions);
        // A second ask opens no second window, and Show brings this one to the front.
        reading.Lists.Read(reading.Site, again: false);
        Assert.Single(reading.Pages.Opened);
        Assert.True(reading.Lists.Show());
        Assert.Equal(1, reading.Window.Fronts);
        reading.Window.SignIn = false;
        await reading.Look();
        Assert.Equal(ListsAt.Ready, reading.At);
        Assert.Contains(SessionState.SignedIn, reading.Sessions);
    }

    [Theory]
    [InlineData(false, ListsAt.ChooseAirline)]
    [InlineData(true, ListsAt.RobotCheck)]
    public async Task The_pilots_part_is_said_and_the_window_stays(bool robot, ListsAt said)
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        if (robot) reading.Window.Robot = true;
        else reading.Window.Address = new("https://vamsys.io/select");
        await reading.Look(60);
        Assert.Equal((said, false), (reading.At, reading.Window.Closed));
        Assert.Empty(reading.Window.Acts);
    }

    private static async Task<Reading> Opened(string? from, string? to, string? name, int seconds = 12, OutsideHold? held = null)
    {
        var r = new Reading();
        r.Pages.Held = held;
        r.Lists.Airports = WayPoint.Core.Airports.AirportDirectory.Shipped();
        r.Lists.Airports.Learn("XEXA", "Example Field");
        r.Lists.Airports.Learn("XEXC", "Example am Coast Airport");
        r.Lists.Airports.Learn("XEXE", "Invented Isle");
        r.Lists.Airports.Learn("XEXF", "Twin Example");
        r.Lists.Airports.Learn("XEXG", "Twin Example");
        r.Lists.Read(r.Site, false);
        (r.Window.Open, r.Window.ListName, r.Window.BookedFrom, r.Window.BookedTo) = (true, name, from, to);
        return await r.Look(seconds: seconds + 6);
    }

    [Theory]
    // The code only when the name means one of the booking's two airports, or one of all of them.
    [InlineData("XEXA", "XEXC", "Example Coast Airport", "XEXA", "XEXC", "XEXC")]
    [InlineData("XEXA", "XEXC", "Example Airport", "XEXA", "XEXC", null)]
    [InlineData("XEXA", "XEXC", "Invented Isle", "XEXA", "XEXC", null)]
    [InlineData(null, null, "Invented Isle", null, null, "XEXE")]
    [InlineData(null, null, "Twin Example", null, null, null)]
    [InlineData(null, null, null, null, null, null)]
    // Security b: no code, no route; nor when one of them is a word nobody knows as an airport.
    [InlineData("XEXA", "<b>X", "Example Field", null, null, "XEXA")]
    [InlineData("XEXA", "xexc", "Example Field", null, null, "XEXA")]
    [InlineData("XEXA", "XQQ9", "Example Field", null, null, "XEXA")]
    public async Task An_open_booking_is_told_with_what_is_certain(string? from, string? to, string? name, string? saidFrom, string? saidTo, string? code)
    {
        var r = await Opened(from, to, name);
        Assert.Equal((ListsAt.Ready, null, 1), (r.At, r.Lists.View.From, r.Lists.View.Flights.Count));
        Assert.Equal(new OpenBooking(saidFrom, saidTo, name, code), r.Lists.View.Open);
        // Security c: the booking page is only looked at.
        Assert.Empty(r.Window.Acts);
        Assert.True(r.Window.Closed);
    }

    [Fact]
    public async Task Security_b_the_lists_name_of_its_airport_is_cut_and_cleaned()
    {
        var r = await Opened(null, null, "Example\u202e\n" + new string('x', 300));
        Assert.Equal("Example" + new string('x', 51), r.Lists.View.Open!.ListName);
    }

    [Fact]
    public async Task Without_a_turn_left_the_booking_page_is_not_opened_and_the_flights_stand()
    {
        var now = DateTimeOffset.UnixEpoch;
        var r = await Opened("XEXA", "XEXC", "Example Field", 0, new(OutsideWhy.Gap, now, TimeSpan.FromMinutes(1), "Later."));
        Assert.Equal((ListsAt.Ready, 1), (r.At, r.Lists.View.Flights.Count));
        Assert.Equal((null, "XEXA"), (r.Lists.View.Open!.From, r.Lists.View.Open.ListCode));
        Assert.EndsWith("/routes", r.Window.Address.AbsolutePath);
    }

    [Fact]
    public async Task The_next_reading_without_a_booking_takes_it_away()
    {
        var r = await Opened("XEXA", "XEXC", "Example Field");
        Assert.NotNull(r.Lists.View.Open);
        await r.Read(again: true);
        Assert.Null(r.Lists.View.Open);
        Assert.Equal("XEXA", r.Lists.View.From);
    }

    [Fact]
    public async Task An_empty_list_is_read_as_empty()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Window.Rows = [];
        await reading.Look();
        Assert.Equal(ListsAt.Ready, reading.At);
        Assert.Empty(reading.Lists.View.Flights);
    }

    [Fact]
    public async Task Another_airline_forgets_what_was_read()
    {
        var reading = await new Reading().Read();
        reading.Lists.Forget();
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.None, null, 0), (view.At, view.ReadAt, view.Flights.Count));
    }

    private static RowKey First(Reading reading) => new("XEXB", "XAMPLEB", "10:05");

    [Theory]
    [InlineData(false, ListsAt.None)]
    [InlineData(true, ListsAt.Ready)]
    public async Task Aircraft_asked_while_the_flights_are_read_leave_the_flights_settled(bool held, ListsAt said)
    {
        var reading = new Reading();
        if (held) await reading.Read();
        reading.Lists.Read(reading.Site, again: true);
        reading.Lists.ReadAircraft(reading.Site, First(reading));
        Assert.Equal((said, ListsAt.Reading), (reading.At, reading.Lists.View.Fleet!.At));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_aircraft_read_given_up_is_not_left_at_reading(bool stopped)
    {
        var reading = await new Reading().Read();
        reading.Lists.ReadAircraft(reading.Site, First(reading));
        if (stopped) reading.Lists.Stop();
        else reading.Lists.Read(reading.Site, again: true);
        Assert.Equal(ListsAt.None, reading.Lists.View.Fleet!.At);
    }

    [Fact]
    public async Task A_new_list_offers_the_chosen_flights_aircraft_again()
    {
        var reading = await new Reading().Read();
        reading.Lists.ReadAircraft(reading.Site, First(reading));
        await reading.Read(again: true);
        Assert.Equal((ListsAt.Ready, ListsAt.None), (reading.At, reading.Lists.View.Fleet!.At));
    }

    [Fact]
    public async Task A_window_is_told_of_only_when_one_is_opened()
    {
        var reading = new Reading();
        var told = 0;
        reading.Lists.Read(reading.Site, again: false, () => told++);
        reading.Lists.Read(reading.Site, again: false, () => told++);
        await reading.Look();
        reading.Lists.Read(reading.Site, again: false, () => told++);
        Assert.Equal(1, told);
        reading.Lists.ReadAircraft(reading.Site, First(reading), () => told++);
        reading.Lists.ReadAircraft(reading.Site, First(reading), () => told++);
        Assert.Equal(2, told);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"ready":true,"origin":1,"path":"/x","rows":"none"}""")]
    [InlineData("""{"ready":"yes"}""")]
    public async Task An_answer_of_another_shape_is_unreadable(string answer)
    {
        Assert.Null(BookingPageScript.ParseList(answer));
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Window.Raw = answer;
        await reading.Look(120);
        Assert.Contains(reading.At, new[] { ListsAt.Unreadable, ListsAt.NoAnswer });
        Assert.Empty(reading.Lists.View.Flights);
    }

    [Fact]
    public async Task A_held_list_shown_again_leaves_the_pilots_sign_in_window_open()
    {
        var pages = new Pages();
        await using var host = await Host.Start(new PumpedSource(), pages: pages, booksForMe: true);
        await host.SetUp();
        await host.Setup("airline", new { value = "airline.example" });
        await host.Setup("airline/window", new { on = true });
        await host.Post("/api/airline/read", new { again = false });
        var until = DateTime.UtcNow.AddSeconds(30);
        while ((await host.Http.GetFromJsonAsync<JsonElement>("/api/airline/lists")).GetProperty("at").GetString() != "ready")
        {
            Assert.True(DateTime.UtcNow < until, "not read");
            await Task.Delay(100);
        }
        await host.Post("/api/sessions/vamsys/sign-in");
        var signIn = pages.Opened[^1];
        var opened = pages.Opened.Count;
        // What Fly does each time it is opened.
        await host.Post("/api/airline/read", new { again = false });
        Assert.Equal((false, opened), (signIn.Closed, pages.Opened.Count));
        // A reading that does open a window takes the site.
        await host.Post("/api/airline/read", new { again = true });
        Assert.True(signIn.Closed);
    }

    [Fact]
    public async Task A_stopped_reading_leaves_nothing_of_its_own_and_only_step_names_are_logged()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Lists.Stop();
        Assert.Equal((ListsAt.None, false), (reading.At, reading.Lists.Busy));
        Assert.True(reading.Window.Closed);
        await reading.Read(again: true);
        Assert.DoesNotContain(reading.Log, l => l.Contains("XAMPLE") || l.Contains("XEX"));
    }

    [Fact]
    public async Task The_airline_is_named_by_the_operator_when_every_row_names_the_same_one()
    {
        var reading = await new Reading().Read();
        Assert.Equal(new AirlineIdentity("Example Air", "operator", null), reading.Lists.View.Airline);
    }

    [Fact]
    public async Task Rows_without_an_operator_and_no_choice_cant_tell_the_airline_and_another_airline_forgets_it()
    {
        var reading = await new Reading().Read();
        Assert.Equal("Example Air", reading.Lists.View.Airline.Name);
        reading.Lists.Forget();
        Assert.Equal(AirlineIdentity.Unknown, reading.Lists.View.Airline);
        reading.Lists.Read(reading.Site, again: true);
        reading.Window.Operator = "";
        await reading.Look();
        Assert.Equal((ListsAt.Ready, null), (reading.At, reading.Lists.View.Airline.Name));
    }

    [Fact]
    public async Task Change_airline_shows_the_choice_page_and_the_pressed_airline_wins_over_the_operator()
    {
        var reading = await new Reading().Read();
        Assert.Equal(PageTitles.SignInVamsys, reading.Window.Title);
        reading.Lists.Choose(reading.Site);
        var window = reading.Window;
        Assert.Equal(("/select", 1, PageTitles.ChooseAirline), (window.Address.AbsolutePath, window.Fronts, window.Title));
        window.Choices = 2;
        await reading.Look(3);
        Assert.Equal(ListsAt.ChooseAirline, reading.At);
        Assert.Equal(2, reading.Lists.View.Airline.Choices);
        // The pilot presses the second airline: the page keeps its name, and the list follows.
        window.Chosen = "Sample Air";
        window.Move("routes");
        await reading.Look();
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.Ready, "Sample Air", "select", 2), (view.At, view.Airline.Name, view.Airline.From, view.Airline.Choices));
        // Put away again once wayPoint read on by itself, and closed once read.
        Assert.True(window.Hides >= 1);
        Assert.True(window.Closed);
    }

    [Fact]
    public async Task A_flights_aircraft_are_kept_for_the_evening_and_served_without_a_window()
    {
        var reading = await new Reading().Read();
        var flight = reading.Lists.View.Flights[0];
        var key = new RowKey(flight.To, flight.Callsign, flight.Departs);
        reading.Lists.ReadAircraft(reading.Site, key);
        var window = reading.Window;
        await reading.Look(4);
        Assert.Contains("dispatch", window.Acts);
        window.Move("dispatch/12/101");
        window.Aircraft = ["X-AMPA | XTWN", "X-AMPB | XTWN | booked"];
        await reading.Look(10);
        var fleet = reading.Lists.View.Fleet!;
        Assert.Equal(ListsAt.Ready, fleet.At);
        Assert.Equal([("X-AMPA", false), ("X-AMPB", true)], fleet.Aircraft.Select(a => (a.Registration, a.BookedByAnother)));
        var opened = reading.Pages.Opened.Count;
        var told = 0;
        reading.Lists.ReadAircraft(reading.Site, key, () => told++);
        Assert.Equal((opened, 0, ListsAt.Ready), (reading.Pages.Opened.Count, told, reading.Lists.View.Fleet!.At));
        // After the evening it is read again.
        reading.Clock.Now += AirlineListWindow.Kept;
        reading.Lists.ReadAircraft(reading.Site, key, () => told++);
        Assert.Equal((opened + 1, 1), (reading.Pages.Opened.Count, told));
    }

    [Fact]
    public void The_choice_and_its_count_are_optional_in_an_answer()
    {
        var look = BookingPageScript.ParseList("""
            {"ready":true,"origin":1,"path":"/select","signIn":false,"robot":false,"listRead":false,"more":false,"pageSize":false,
             "mark":"","rows":[],"from":null,"passengers":null,"level":null,"alternate":null,"aircraft":[],"chosen":" Sample Air ","choices":2}
            """)!;
        Assert.Equal(("Sample Air", (int?)2), (look.Chosen, look.Choices));
        var older = BookingPageScript.ParseList("""
            {"ready":true,"origin":1,"path":"/x","signIn":false,"robot":false,"listRead":false,"more":false,"pageSize":false,
             "mark":"","rows":[],"from":null,"passengers":null,"level":null,"alternate":null,"aircraft":[]}
            """)!;
        Assert.Equal((null, (int?)null), (older.Chosen, older.Choices));
    }
}
