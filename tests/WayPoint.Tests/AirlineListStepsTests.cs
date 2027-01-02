using System.Collections.Immutable;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The reading of the airline's lists on looks of its pages, with a window that says what the test tells it to.</summary>
public sealed class AirlineListStepsTests
{
    private const string Base = "https://airline.example/phoenix/flight-center/";

    /// <summary>A clock that moves only when the test moves it, so the window's own watch never runs.</summary>
    internal sealed class Still : TimeProvider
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
        private string? _own;
        public string Title { get; set => (field, _own) = (value, _own ?? value); } = null!;
        public bool OnlyTurnsPages;
        public bool SignIn, Robot, ListRead = true, Closed;
        /// <summary>The choice page's own look says "sign-in", as the real one may (its search box).</summary>
        public bool ChoiceLooksSignIn;
        public string?[] Rows = ["XEXB"];
        /// <summary>The operator of every row; the header's username; what the choice page says of the airlines; the changed page.</summary>
        public string Operator = "Example Air";
        public string? Pilot;
        public object? Airlines = new { cards = new[] { new { id = "901", name = "Example Air", prefix = "XEXA", pilot = "EXA0000" } } };
        public bool Changed;
        public string[] Aircraft = [];
        /// <summary>What the page tells of notices the pilot must read. They take the place of every page but the choice, also of one asked for.</summary>
        public object? Notices;
        public Action? Hidden;
        public Action<PageEnd> Ended = _ => { };
        /// <summary>The menu says a booking is open, what the list calls its airport, and what the booking page shows.</summary>
        public bool Open;
        public string? ListName, BookedFrom, BookedTo, BookedPlan;
        /// <summary>The site puts the booking's number in the address of its page.</summary>
        public string? BookedNumber;
        /// <summary>Said instead of the list, when the page is of another shape.</summary>
        public string? Raw;
        public List<string> Acts { get; } = [];
        public int Fronts, Behinds, Hides, Goes;

        public void Move(string page) => (Address, _document) = (new(Base + page), _document + 1);

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            using var asked = JsonDocument.Parse(command);
            if (acts) Acts.Add(asked.RootElement.GetProperty("do").GetString()!);
            var answer = JsonSerializer.Serialize(new
            {
                ready = true, origin = _document, path = Address.AbsolutePath, signIn = SignIn || (ChoiceLooksSignIn && Address.AbsolutePath == "/select"), robot = Robot, listRead = ListRead, more = false,
                pageSize = false, mark = string.Join(',', Rows),
                notices = Address.AbsolutePath == "/select" ? null : Notices, rows = Rows.Select(to => new
                {
                    to, from = Open ? null : "XEXA", flight = "XAMPLE" + to![3..], @operator = Operator, types = "XTWN", departs = "10:05", arrives = "12:05",
                    duration = "2:00", days = "Daily", zones = new[] { "UTC" },
                }),
                from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Aircraft,
                airlines = Address.AbsolutePath == "/select" ? Airlines : null, changed = Changed, pilot = Pilot, open = Open, listName = ListName,
                bookedFrom = OnBooking ? BookedFrom : null, bookedTo = OnBooking ? BookedTo : null, bookedPlan = OnBooking ? BookedPlan : null,
            });
            return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, Raw ?? answer));
        }

        private bool OnBooking => Address.AbsolutePath.Contains("/booking");
        public void Go(Uri address) => (Address, _document, Goes) = (BookedNumber is { } number && address.AbsolutePath.EndsWith("/booking") ? new(address + "/" + number) : address, _document + 1, Goes + 1);
        public void Front() => Fronts++;
        public void ShowBehind() => Behinds++;
        public void Hide() => Hides++;
        public void Name(string? title) => Title = title ?? _own;
        public void Close() => Closed = true;
    }

    internal sealed class Pages : IPageWindowHost
    {
        public List<Window> Opened { get; } = [];
        public Func<bool> MayShow { get; set; } = () => false;

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            var window = new Window(request.Start) { Title = request.Title, OnlyTurnsPages = request.OnlyTurnsPages, Hidden = request.Hidden, Ended = ended };
            Opened.Add(window);
            return window;
        }

        /// <summary>Why the booking page may not be opened now.</summary>
        public OutsideHold? Held;
        /// <summary>Why any other page may not be opened now, by the turns asked to be kept.</summary>
        public Func<int, OutsideHold?>? Gate;
        public OutsideHold? Until(Uri start, int keep = 0) => start.AbsolutePath.EndsWith("/booking") ? Held : Gate?.Invoke(keep);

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

        public Reading() => Lists = new(Pages, Clock, VamsysPages.At, Log.Add, session: Sessions.Add);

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
        reading.Clock.Now += AirlineListWindow.Young;
        await reading.Read();
        Assert.Equal(3, reading.Pages.Opened.Count);
    }

    [Fact]
    public async Task An_hour_of_presses_leaves_ten_turns_and_a_booking_still_opens_its_pages()
    {
        var clock = new Still();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        var pages = new Pages();
        var gated = new OutsidePages(pages, calls, clock);
        var site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        var lists = new AirlineListWindow(gated, clock, VamsysPages.At);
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
        // The first reading looked at the choice page too, for the pilot's airlines: one turn more.
        Assert.Equal((2, 3), (pages.Opened.Count, Turns()));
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
        gated.Open(new("Booking", site.Start, new([site.Start]), ""), end => Assert.Fail($"{end}"));
        // One turn was the choice page, in the first window: one window fewer than turns.
        Assert.Equal((52, 51), (Turns(), pages.Opened.Count));
    }

    [Fact]
    public void A_list_never_read_takes_the_kept_turns_and_past_the_last_says_so()
    {
        var clock = new Still();
        var calls = new OutsideCalls(null, clock, _ => { }, OutsideLimits.Sites);
        var site = BookingSite.For(AirlineSite.Parse("airline.example")!);
        for (var i = 0; i < 55; i++)
        {
            calls.Take(OutsideSite.VamsysPage);
            clock.Now += TimeSpan.FromSeconds(2);
        }
        var lists = new AirlineListWindow(new OutsidePages(new Pages(), calls, clock), clock, VamsysPages.At);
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
        var lists = new AirlineListWindow(pages, reading.Clock, VamsysPages.At, today: () => day);
        lists.Read(reading.Site, again: false);
        for (var i = 0; i < 6; i++)
        {
            reading.Clock.Now += TimeSpan.FromSeconds(1);
            await lists.LookAsync();
        }
        Assert.Equal((ListsAt.Ready, (DateTimeOffset?)day), (lists.View.At, lists.View.ReadAt));
        lists.Read(reading.Site, again: false);
        Assert.Single(pages.Opened);
        reading.Clock.Now += AirlineListWindow.Young;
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
        Assert.Equal((false, 0, 1), (reading.Window.Closed, reading.Window.Fronts, reading.Window.Behinds));
        // "Check again" starts afresh in a new window.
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
        Assert.Equal((1, true), (reading.Window.Fronts, reading.Window.OnlyTurnsPages));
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

    private static async Task<Reading> Opened(string? from, string? to, string? name, int seconds = 12, OutsideHold? held = null, string? number = null, string? plan = null)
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
        (r.Window.BookedNumber, r.Window.BookedPlan) = (number, plan);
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
        Assert.Equal("Example" + new string('x', 53), r.Lists.View.Open!.ListName);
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

    /// <summary>The number and the plan are kept beside the view, never in it, and go with the reading.</summary>
    [Theory]
    [InlineData("700123", "900000002", "900000002")]
    [InlineData("700123", "9000 0002<b>", null)]
    [InlineData(null, null, null)]
    public async Task The_bookings_number_and_its_plan_are_kept_and_go_with_it(string? number, string? plan, string? kept)
    {
        var r = await Opened("XEXA", "XEXC", "Example Field", number: number, plan: plan);
        Assert.Equal(new BookingMark(number, kept), r.Lists.Mark);
        Assert.DoesNotContain("700123", JsonSerializer.Serialize(r.Lists.View));
        Assert.DoesNotContain(r.Log, l => l.Contains("700123") || l.Contains("900000002"));
        await r.Read(again: true);
        Assert.Null(r.Lists.Mark);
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
        Assert.Null(VamsysPages.List(answer));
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
        var until = DateTime.UtcNow + Support.Hung;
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
        var airline = reading.Lists.View.Airline;
        // The one card does not carry the header's username, which this page does not show: none is current.
        Assert.Equal(("Example Air", "operator", 1), (airline.Name, airline.From, airline.Choices));
        Assert.False(Assert.Single(airline.List!).Current);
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

    internal static object Cards(params (string Id, string Name, string Prefix, string Pilot)[] cards) =>
        new { cards = cards.Select(c => new { id = c.Id, name = c.Name, prefix = c.Prefix, pilot = c.Pilot }).ToArray() };

    internal static readonly object Two = Cards(("901", "Example Air", "XEXA", "EXA0000"), ("902", "Sample Air", "XEXB", "EXB0001"));

    private static async Task<Reading> ReadWith(string? pilot, object? airlines)
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        (reading.Window.Pilot, reading.Window.Airlines) = (pilot, airlines);
        return await reading.Look(8);
    }

    [Fact]
    public async Task Change_airline_shows_the_choice_page_and_the_card_with_the_headers_username_names_the_airline()
    {
        var reading = await new Reading().Read();
        Assert.Equal(VamsysPages.Title, reading.Window.Title);
        reading.Lists.Choose(reading.Site);
        var window = reading.Window;
        Assert.Equal(("/select", 1, PageTitles.ChooseAirline), (window.Address.AbsolutePath, window.Fronts, window.Title));
        (window.Pilot, window.Airlines) = ("EXB0001", Two);
        await reading.Look(3);
        // The pilot's own choice: wayPoint presses nothing there.
        Assert.Equal(ListsAt.ChooseAirline, reading.At);
        window.Move("routes");
        await reading.Look(8);
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.Ready, "Sample Air", "select", 2), (view.At, view.Airline.Name, view.Airline.From, view.Airline.Choices));
        Assert.Empty(window.Acts);
        // Put away again once wayPoint read on by itself, and closed once read.
        Assert.True(window.Hides >= 1);
        Assert.True(window.Closed);
    }

    [Fact]
    public async Task A_list_with_one_airline_names_it_and_offers_no_choice()
    {
        var reading = await ReadWith("EXA0000", Cards(("901", "Example Air", "XEXA", "EXA0000")));
        var airline = reading.Lists.View.Airline;
        Assert.Equal((ListsAt.Ready, "Example Air", "select", 1, null), (reading.At, airline.Name, airline.From, airline.Choices, airline.Why));
        Assert.Equal([new AirlineChoice("901", "Example Air", "XEXA", true)], airline.List!);
        // The choice page was only looked at.
        Assert.Equal(("/select", true), (reading.Window.Address.AbsolutePath, reading.Window.Closed));
        Assert.Empty(reading.Window.Acts);
    }

    [Theory]
    [InlineData("noCards")]
    [InlineData("badCard")]
    [InlineData("noPick")]
    [InlineData("notShown")]
    public async Task An_airline_page_wayPoint_cant_read_says_what_is_missing_and_presses_nothing(string why)
    {
        // Not shown: the page answers without its airlines, as a page that is not the choice page.
        var reading = await ReadWith("EXA0000", why == "notShown" ? null : new { why });
        var airline = reading.Lists.View.Airline;
        Assert.Equal((ListsAt.Ready, why, null, null), (reading.At, airline.Why, airline.List, airline.Choices));
        // The operator still names the airline; nothing was pressed and the window went.
        Assert.Equal(("Example Air", "operator"), (airline.Name, airline.From));
        Assert.Empty(reading.Window.Acts);
        Assert.True(reading.Window.Closed);
        Assert.Equal(why, System.Text.Json.JsonSerializer.SerializeToElement(reading.Lists.View, Snapshot.Json).GetProperty("airline").GetProperty("why").GetString());
    }

    [Fact]
    public async Task The_current_airline_is_the_card_with_the_headers_username()
    {
        var reading = await ReadWith("EXB0001", Two);
        var airline = reading.Lists.View.Airline;
        Assert.Equal(("Sample Air", "select", 2), (airline.Name, airline.From, airline.Choices));
        Assert.Equal([false, true], airline.List!.Select(c => c.Current));
        // Held, and the header names one of them: the next reading does not look at the choice page.
        reading.Lists.Read(reading.Site, again: true);
        (reading.Window.Pilot, reading.Window.Airlines) = ("EXB0001", null);
        await reading.Look(8);
        Assert.Equal(("/phoenix/flight-center/routes", "Sample Air"), (reading.Window.Address.AbsolutePath, reading.Lists.View.Airline.Name));
    }

    [Fact]
    public async Task No_card_with_the_headers_username_marks_none()
    {
        var reading = await ReadWith("EXC0002", Two);
        var airline = reading.Lists.View.Airline;
        Assert.Equal(("Example Air", "operator", 2), (airline.Name, airline.From, airline.Choices));
        Assert.All(airline.List!, c => Assert.False(c.Current));
        // The header names none of the held airlines: the choice page is looked at again.
        reading.Lists.Read(reading.Site, again: true);
        (reading.Window.Pilot, reading.Window.Airlines) = ("EXC0002", Two);
        await reading.Look(8);
        Assert.Equal("/select", reading.Window.Address.AbsolutePath);
    }

    [Fact]
    public async Task A_switch_held_back_by_the_turns_kept_for_a_booking_says_no_answer_and_keeps_the_flights()
    {
        var reading = await ReadWith("EXA0000", Two);
        var before = reading.Lists.View;
        var opened = reading.Pages.Opened.Count;
        // Turns are left, but only those kept for a booking.
        reading.Pages.Gate = keep => keep >= WayPoint.Core.Events.AirlineEventsWindow.KeptForBooking
            ? new OutsideHold(OutsideWhy.Count, reading.Clock.Now.AddHours(1), TimeSpan.FromHours(1), "Invented limit.") : null;
        List<AirlineSwitchAt> told = [];
        var freed = 0;
        reading.Lists.Switch(reading.Site, "902", () => freed++, told.Add);
        var after = reading.Lists.View;
        Assert.Equal([AirlineSwitchAt.NoAnswer], told);
        Assert.Equal((0, opened), (freed, reading.Pages.Opened.Count));
        Assert.Equal(new AirlineSwitch(AirlineSwitchAt.NoAnswer, "Sample Air"), after.Airline.Switch);
        // The flights held stay as they were, not limited.
        Assert.Equal((ListsAt.Ready, before.ReadAt, before.Flights.Count, (string?)null), (after.At, after.ReadAt, after.Flights.Count, after.Limit));
        Assert.Equal([true, false], after.Airline.List!.Select(c => c.Current));
        Assert.False(reading.Lists.Busy);
    }

    [Fact]
    public async Task The_choice_page_never_says_signed_out()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        (reading.Window.Pilot, reading.Window.Airlines, reading.Window.ChoiceLooksSignIn) = ("EXA0000", Two, true);
        await reading.Look(8);
        Assert.Equal("/select", reading.Window.Address.AbsolutePath);
        Assert.Equal(ListsAt.Ready, reading.At);
        Assert.Contains(SessionState.SignedIn, reading.Sessions);
        Assert.DoesNotContain(SessionState.SignedOut, reading.Sessions);
    }

    [Fact]
    public async Task The_changed_page_is_not_signed_out_and_not_unreadable()
    {
        var reading = await ReadWith("EXA0000", Two);
        reading.Lists.Read(reading.Site, again: true);
        (reading.Window.Changed, reading.Window.Pilot, reading.Window.Airlines) = (true, "EXA0000", Two);
        await reading.Look(1);
        Assert.Equal((ListsAt.Reading, true, 1), (reading.At, reading.Lists.View.Airline.Changed, reading.Window.Goes));
        Assert.Null(reading.Lists.View.Airline.Name);
        Assert.DoesNotContain(SessionState.SignedOut, reading.Sessions);
        reading.Window.Changed = false;
        await reading.Look(8);
        var airline = reading.Lists.View.Airline;
        Assert.Equal((ListsAt.Ready, false, "Example Air", "select"), (reading.At, airline.Changed, airline.Name, airline.From));
        Assert.Empty(reading.Window.Acts);
    }

    private static readonly object Three = new { said = true, listed = true, unread = 3 };

    private static void Blocked(Window window, object notices, string? pilot = null) { window.Move("../notams"); (window.Notices, window.Rows, window.ListRead, window.Pilot) = (notices, [], false, pilot); }

    [Fact]
    public async Task Notices_to_read_end_the_reading_as_what_they_are_and_nothing_more_is_opened()
    {
        var reading = await ReadWith("EXA0000", Two);
        var before = reading.Lists.View;
        reading.Lists.Read(reading.Site, again: true);
        Blocked(reading.Window, Three, "EXA0000");
        reading.Sessions.Clear();
        await reading.Look(40);
        var view = reading.Lists.View;
        // Not signed out, not unreadable and no empty list: the old one stays with its time.
        Assert.Equal((ListsAt.NoticesFirst, 3, before.ReadAt, before.Flights.Count), (view.At, view.Notices, view.ReadAt, view.Flights.Count));
        Assert.Equal([SessionState.SignedIn], reading.Sessions);
        Assert.Equal((0, 0, true, false, ListsAt.NoticesFirst), (reading.Window.Goes, reading.Window.Acts.Count, reading.Window.Closed, reading.Lists.Busy, reading.Lists.Ended));
        Assert.Equal(2, reading.Pages.Opened.Count);
        Assert.Equal(("Example Air", 1), (view.Airline.Name, view.Airline.List!.Count(c => c.Current)));
        Assert.Equal(3, System.Text.Json.JsonSerializer.SerializeToElement(view, Snapshot.Json).GetProperty("notices").GetInt32());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_pilots_press_shows_the_notices_and_the_flights_are_read_once_they_are_read_or_put_away(bool there)
    {
        var reading = await ReadWith("EXA0000", Two);
        reading.Lists.Read(reading.Site, again: true);
        Blocked(reading.Window, Three, "EXA0000");
        await reading.Look(40);
        reading.Lists.ShowNotices(reading.Site);
        var window = reading.Window;
        var flights = window.Address;
        Blocked(window, Three, "EXA0000");
        await reading.Look(600);
        // Shown, by its own name, and left to the pilot: nothing opened, turned or pressed in it.
        Assert.Equal((3, "NOTAMs at vAMSYS · wayPoint", 1, 0, 0, 0, false), (reading.Pages.Opened.Count, window.Title, window.Fronts, window.Goes, window.Hides, window.Acts.Count, window.Closed));
        Assert.Equal((ListsAt.NoticesFirst, 3), (reading.At, reading.Lists.View.Notices));
        // Pressed once more it is the same window.
        reading.Lists.ShowNotices(reading.Site);
        Assert.Equal(3, reading.Pages.Opened.Count);
        if (there)
        {
            window.Move("");
            (window.Address, window.Notices, window.Rows, window.ListRead) = (flights, null, ["XEXB"], true);
        }
        else window.Hidden!();
        await reading.Look(8);
        Assert.Equal((ListsAt.Ready, true, there ? 3 : 4, there ? 2 : 0), (reading.At, window.Closed, reading.Pages.Opened.Count, reading.Window.Fronts));
    }

    [Fact]
    public async Task A_window_opened_for_the_notices_has_the_sign_ins_name_while_the_site_asks_for_that()
    {
        var reading = await ReadWith("EXA0000", Two);
        var own = reading.Window.Title;
        reading.Lists.ShowNotices(reading.Site);
        var window = reading.Window;
        (window.SignIn, window.Rows, window.ListRead) = (true, [], false);
        await reading.Look(8);
        Assert.Equal((ListsAt.SignedOut, own, false), (reading.At, window.Title, window.Closed));
        window.SignIn = false;
        Blocked(window, Three, "EXA0000");
        await reading.Look(8);
        Assert.Equal((ListsAt.NoticesFirst, "NOTAMs at vAMSYS · wayPoint"), (reading.At, window.Title));
    }

    [Theory]
    [InlineData("EXB0001", "Sample Air", 1)]
    [InlineData("EXC0002", null, 0)]
    public async Task The_header_beside_the_notices_names_the_airline_and_the_other_ones_flights_go(string header, string? name, int current)
    {
        var reading = await ReadWith("EXA0000", Two);
        reading.Lists.Read(reading.Site, again: true);
        Blocked(reading.Window, new { said = true, listed = false, unread = (int?)null }, header);
        await reading.Look();
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.NoticesFirst, null, 0, null), (view.At, view.Notices, view.Flights.Count, view.ReadAt));
        Assert.Equal((name, current), (view.Airline.Name, view.Airline.List!.Count(c => c.Current)));
    }

    [Fact]
    public async Task Aircraft_read_before_another_airlines_notices_take_the_old_airline_with_them()
    {
        var reading = await ReadWith("EXA0000", Two);
        var flight = reading.Lists.View.Flights[0];
        reading.Lists.ReadAircraft(reading.Site, new(flight.To, flight.Callsign, flight.Departs));
        Blocked(reading.Window, Three, "EXB0001");
        await reading.Look();
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.NoticesFirst, 3, 0, null, "Sample Air"), (view.At, view.Notices, view.Flights.Count, view.Fleet, view.Airline.Name));
    }

    [Fact]
    public async Task A_window_the_pilot_sees_stays_on_the_notices_until_the_flights_are_there()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        Blocked(reading.Window, Three);
        reading.Lists.Show();
        await reading.Look();
        reading.Window.Notices = null;
        reading.Window.Move("../notams/12");
        await reading.Look(60);
        Assert.Equal((ListsAt.NoticesFirst, false, 0, 0), (reading.At, reading.Window.Closed, reading.Window.Goes, reading.Window.Hides));
        // The pilot is on the flights, with the sentence still said beside them: they are read.
        (reading.Window.Notices, reading.Window.Rows, reading.Window.ListRead) = (Three, ["XEXB"], true);
        reading.Window.Move("routes");
        await reading.Look(40);
        Assert.Equal((ListsAt.Ready, 1, true), (reading.At, reading.Lists.View.Flights.Count, reading.Window.Closed));
        reading.Lists.Choose(reading.Site);
        Blocked(reading.Window, Three);
        await reading.Look();
        reading.Window.Hidden!();
        await reading.Look(1);
        Assert.Equal((true, false), (reading.Window.Closed, reading.Lists.Busy));
    }

    [Fact]
    public async Task After_a_sign_in_the_list_of_notices_alone_says_nothing_until_the_flights_were_asked_for_once()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Window.SignIn = true;
        await reading.Look(3);
        Assert.Equal(ListsAt.SignedOut, reading.At);
        Blocked(reading.Window, new { said = false, listed = true, unread = 2 });
        reading.Window.SignIn = false;
        await reading.Look(60);
        // The flights, and then the choice page for the airlines.
        Assert.Equal((ListsAt.NoticesFirst, 2, 2, 0), (reading.At, reading.Lists.View.Notices, reading.Window.Goes, reading.Window.Acts.Count));
    }

    [Theory]
    [InlineData("EXA0000", "Example Air")]
    [InlineData(null, null)]
    public async Task With_no_airlines_held_the_choice_page_is_looked_at_once_before_the_notices_end_the_reading(string? header, string? name)
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        (reading.Window.Airlines, reading.Window.Pilot) = (Two, header);
        Blocked(reading.Window, Three, header);
        await reading.Look(60);
        var view = reading.Lists.View;
        Assert.Equal((ListsAt.NoticesFirst, 3, name, 2), (view.At, view.Notices, view.Airline.Name, view.Airline.List?.Count));
        Assert.Equal((1, 0, true), (reading.Window.Goes, reading.Window.Acts.Count, reading.Window.Closed));
        reading.Lists.Read(reading.Site, again: true);
        Blocked(reading.Window, Three, header);
        await reading.Look(60);
        Assert.Equal((0, true), (reading.Window.Goes, reading.Window.Closed));
    }

    [Fact]
    public async Task A_window_that_ends_on_the_choice_page_before_the_notices_says_no_empty_list()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        Blocked(reading.Window, Three);
        for (var i = 0; i < 20 && reading.Window.Goes == 0; i++) await reading.Look(1);
        Assert.Equal("/select", reading.Window.Address.AbsolutePath);
        reading.Window.Ended(PageEnd.Crashed);
        Assert.Equal((ListsAt.NoAnswer, null), (reading.At, reading.Lists.View.ReadAt));
    }

    [Fact]
    public async Task A_notice_the_pilot_opened_after_a_sign_in_is_not_taken_away_by_a_reading()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Lists.Show();
        reading.Window.SignIn = true;
        await reading.Look(3);
        (reading.Window.SignIn, reading.Window.Rows, reading.Window.ListRead) = (false, [], false);
        reading.Window.Move("../notams/12");
        await reading.Look(600);
        Assert.Equal((ListsAt.NoticesFirst, 0, false), (reading.At, reading.Window.Goes, reading.Window.Closed));
    }

    [Fact]
    public async Task The_changed_page_reopens_the_routes_twice_at_most()
    {
        var reading = new Reading();
        reading.Lists.Read(reading.Site, again: false);
        reading.Window.Changed = true;
        await reading.Look(30);
        // Twice to the route list, then the page is shown to the pilot as it is, behind the sim; "Take me back" is never pressed.
        Assert.Equal((ListsAt.Unreadable, 2, false, 0, 1), (reading.At, reading.Window.Goes, reading.Window.Closed, reading.Window.Fronts, reading.Window.Behinds));
        Assert.Empty(reading.Window.Acts);
    }

    private static AirlineLook Routes(int origin, string mark, bool more, params string[] to) =>
        new(true, origin, "/phoenix/flight-center/routes", false, false, true, more, false, mark,
            to.Select(t => new AirlineRow(t, "XEXA", "XAMPLE" + t[3..], "Example Air", "XTWN", "10:05", "12:05", "2:00", "Daily", ["UTC"])).ToImmutableList(),
            null, null, null, null, []) { Page = AirlinePage.Flights };

    [Fact]
    public void Rows_read_before_the_airline_changed_are_dropped()
    {
        var steps = new AirlineListSteps(new BookingLimits(), null);
        var routes = new Uri(Base + "routes");
        var now = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        ListNext Look(AirlineLook look, int document, Uri? at = null) => steps.Look(look, at ?? routes, document, now += TimeSpan.FromSeconds(1));
        var first = Routes(1, "a", true, "XEXB");
        for (var i = 0; i < 3; i++) Look(first, 1);
        Assert.IsType<ListNext.Act>(Look(first, 1));
        Assert.Single(steps.Rows);
        var changed = new Uri("https://airline.example/phoenix/airline-changed");
        Assert.IsType<ListNext.Reopen>(Look(first with { Path = changed.AbsolutePath, Page = AirlinePage.Other, Changed = true, Rows = [] }, 2, changed));
        Assert.Empty(steps.Rows);
        var after = Routes(3, "b", false, "XEXD");
        ListNext next = new ListNext.Nothing();
        for (var i = 0; i < 5 && next is ListNext.Nothing; i++) next = Look(after, 3);
        // After the changed page the airlines are read again too.
        Assert.IsType<ListNext.OpenChoice>(next);
        Assert.Equal(["XEXD"], steps.Rows.Select(r => r.To));
        Assert.True(steps.ChangedElsewhere);
    }

    // The flight's page was an error, and the pilot's button opened the list again long after.
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void The_flight_is_opened_once_more_on_a_list_the_pilots_button_opened_again(bool button, bool stood)
    {
        var steps = new AirlineListSteps(new BookingLimits(), new("XEXB", "XAMPLEB", "10:05"));
        var routes = new Uri(Base + "routes");
        var now = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);
        int Opened(int document) => Enumerable.Range(0, 10).Count(_ =>
            steps.Look(Routes(document, "a", false, "XEXB"), routes, document, now += TimeSpan.FromSeconds(1)) is ListNext.Act);
        Assert.Equal(1, Opened(1));
        now += TimeSpan.FromMinutes(5);
        if (button) steps.Again();
        // The list still stood, so that press opened nothing again.
        if (stood) Assert.Equal(0, Opened(1));
        Assert.Equal(button && !stood ? 1 : 0, Opened(2));
        Assert.Equal(button && !stood ? ListsAt.Reading : ListsAt.NoAnswer, steps.At);
    }

    private static string ListAnswer(string airlines) => $$"""
        {"ready":true,"origin":1,"path":"/select","signIn":false,"robot":false,"listRead":false,"more":false,"pageSize":false,
         "mark":"","rows":[],"from":null,"passengers":null,"level":null,"alternate":null,"aircraft":[],"airlines":{{airlines}}}
        """;

    [Fact]
    public void Card_texts_are_cut_and_cleaned()
    {
        var look = VamsysPages.List(ListAnswer($$"""{"cards":[{"id":"901","name":"Example\u202e\u0007 Air<b>{{new string('x', 100)}}","prefix":" XEXA\u200b ","pilot":"EXA0000"}]}"""))!;
        var card = Assert.Single(look.Airlines!);
        Assert.Equal(("901", "Example Air<b>" + new string('x', 46), "XEXA", "EXA0000"), (card.Id, card.Name, card.Prefix, card.Pilot));
        // The username is in no text of the card.
        Assert.DoesNotContain("EXA0000", card.ToString());
        // Whole or nothing: a card wayPoint can't read, the same id twice or more than fifty, and there is no list.
        foreach (var bad in new[]
        {
            """{"cards":[{"id":"9 01","name":"Example Air","prefix":"XEXA","pilot":"EXA0000"}]}""",
            """{"cards":[{"id":"901","name":" ","prefix":"XEXA","pilot":"EXA0000"}]}""",
            """{"cards":[{"id":"901","name":"Example Air","prefix":"XEXA","pilot":"Example"}]}""",
            """{"cards":[{"id":"901","name":"Example Air","prefix":"XEXA","pilot":"EXA0000"},{"id":"901","name":"Sample Air","prefix":"XEXB","pilot":"EXB0001"}]}""",
            // The same username at two airlines: neither Done nor Already could be told.
            """{"cards":[{"id":"901","name":"Example Air","prefix":"XEXA","pilot":"EXA0000"},{"id":"902","name":"Sample Air","prefix":"XEXB","pilot":"EXA0000"}]}""",
            $$"""{"cards":[{{string.Join(',', Enumerable.Range(0, 51).Select(i => $$"""{"id":"{{i}}","name":"Example Air","prefix":"XEXA","pilot":"EXA0000"}"""))}}]}""",
            """{"why":"<b>"}""",
        })
            Assert.Equal((null, "badCard"), (VamsysPages.List(ListAnswer(bad))!.Airlines, VamsysPages.List(ListAnswer(bad))!.AirlinesWhy));
        Assert.Equal("noCards", VamsysPages.List(ListAnswer("""{"cards":[]}"""))!.AirlinesWhy);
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
    public async Task The_button_on_the_error_page_of_a_flight_opens_the_flight_again_from_the_list()
    {
        var reading = await new Reading().Read();
        reading.Lists.ReadAircraft(reading.Site, First(reading));
        var window = reading.Window;
        var list = window.Address;
        await reading.Look();
        window.Move("an-error");
        await reading.Look(90);
        Assert.True(reading.Lists.Show());
        window.Move("");
        window.Address = list;
        await reading.Look();
        Assert.Equal(["dispatch", "dispatch"], window.Acts);
        Assert.Equal(ListsAt.Reading, reading.Lists.View.Fleet!.At);
    }

    [Fact]
    public void The_airlines_and_the_changed_page_are_optional_in_an_answer()
    {
        var look = VamsysPages.List(ListAnswer("""{"why":"noPick"}""").Replace("\"airlines\"", "\"changed\":true,\"airlines\""))!;
        Assert.Equal((null, "noPick", true), (look.Airlines, look.AirlinesWhy, look.Changed));
        var older = VamsysPages.List("""
            {"ready":true,"origin":1,"path":"/x","signIn":false,"robot":false,"listRead":false,"more":false,"pageSize":false,
             "mark":"","rows":[],"from":null,"passengers":null,"level":null,"alternate":null,"aircraft":[]}
            """)!;
        Assert.Equal((null, null, false), (older.Airlines, older.AirlinesWhy, older.Changed));
    }
}
