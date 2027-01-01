using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The runner with a scripted window: one job at a time, one press, and a log of names only.</summary>
public sealed class BookingWindowTests
{
    private sealed class Window(PageRequest request) : IPageWindow
    {
        public PageRequest Request => request;
        public BookingLook Look = new(true, 1, "", false, false, false, [], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []);
        public Uri Address = request.Start;
        public int Fronts, Agains, Hides, Clicks, Acts, Goes;
        public readonly List<string> Commands = [];
        public bool Closed;
        public string? Called;
        public void Name(string? title) => Called = title;

        /// <summary>Whether the page clicks, and what happens while it answers.</summary>
        public bool Does = true;
        public bool NoticesCame;
        public Action OnPress = () => { };

        public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
        {
            using var asked = JsonDocument.Parse(command);
            var what = asked.RootElement.GetProperty("do").GetString();
            Commands.Add(what!);
            if (acts) Acts++;
            if (what == "press") Clicks++;
            var json = what == "look"
                ? JsonSerializer.Serialize(Look with { Path = Address.AbsolutePath }, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                : NoticesCame && acts ? """{"done":false,"notices":true}""" : Does ? """{"done":true}""" : """{"done":false}""";
            PageAnswer? answer = Closed ? null : new(1, Address, json);
            if (what == "press") OnPress();
            return Task.FromResult(answer);
        }

        public void Go(Uri address) { Goes++; Address = address; }
        public void Front() => Fronts++;
        public void Again()
        {
            Agains++;
            Front();
        }
        public void Hide() => Hides++;
        public void Close() => Closed = true;
    }

    private sealed class Pages : IPageWindowHost
    {
        public readonly List<(Window Window, Action<PageEnd> Ended)> Opened = [];
        public bool Unavailable;
        public Window Last => Opened[^1].Window;
        public Func<bool> MayShow { get; set; } = () => true;

        public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
        {
            var window = new Window(request);
            Opened.Add((window, ended));
            if (Unavailable) ended(PageEnd.NotAvailable);
            return window;
        }

        public void Dispose() { }
    }

    private sealed class Told : IBookingJobTold
    {
        public readonly List<string> Airports = [];
        public BookingStep? Last;
        public void At(string icao) => Airports.Add(icao);
        public readonly List<BookingAt> Steps = [];
        public Func<bool> May = () => true;
        /// <summary>While set, the permission to press has not been answered.</summary>
        public TaskCompletionSource<bool>? Held;
        public int Asked, NoWindows;
        public string? Number;
        public void Step(BookingStep step) { Last = step; Steps.Add(step.At); }
        public async Task<DateTimeOffset?> MayPressAsync(BookingValues read) { Asked++; return await (Held?.Task ?? Task.FromResult(May())) ? Recorded : null; }
        public static readonly DateTimeOffset Recorded = Support.At(77);
        public readonly List<(DateTimeOffset, bool)> NotMades = [];
        public void NotMade(DateTimeOffset recorded, bool noPart) => NotMades.Add((recorded, noPart));
        public void Booked(string number) => Number = number;
        public void NoWindow() => NoWindows++;
    }

    private readonly Pages _pages = new();
    private readonly Told _told = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private readonly BookingWindow _window;

    public BookingWindowTests() => _window = new(_pages, _clock, VamsysPages.At, _log.Add);

    private BookingJob Job(string id = "f1") => new(id, BookingSite.For(AirlineSite.Parse("airline.example")!),
        new("XEXA", "XEXB", "X-EXMP", null, Support.At(3600), "Offline"), false, _told);

    private static BookingLook Filled(BookingLook blank) => blank with
    {
        From = "XEXA", To = "XEXB", Aircraft = "X-EXMP", Time = "11:00", TimeKind = "time", Zones = ["UTC"], Network = "Offline",
        NetworkOffered = true, ReadyToDispatch = true, Buttons = 1,
    };

    private async Task Look(int seconds)
    {
        for (var i = 0; i < seconds * 2; i++)
        {
            await _window.LookAsync();
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }
    }

    private void OnForm()
    {
        _pages.Last.Address = new("https://airline.example/phoenix/flight-center/dispatch/12/34");
        _pages.Last.Look = Filled(_pages.Last.Look);
    }

    [Fact]
    public async Task A_record_call_that_throws_gives_no_click_and_is_told()
    {
        _told.May = () => throw new InvalidOperationException();
        _window.Book(Job());
        OnForm();
        await Look(20);
        Assert.Equal(0, _pages.Last.Clicks);
        Assert.Equal(BookingAt.NotRecorded, _told.Steps[^1]);
    }

    [Fact]
    public async Task A_second_press_of_Open_opens_no_second_window_and_another_flight_replaces_it()
    {
        _window.Book(Job());
        _window.Book(Job());
        Assert.Equal((1, 0), (_pages.Opened.Count, _pages.Last.Fronts));
        Assert.Equal("vAMSYS · wayPoint", _pages.Last.Request.Title);
        var first = _pages.Last;
        _window.Book(Job("f2"));
        Assert.True(first.Closed);
        Assert.Equal(2, _pages.Opened.Count);
        _window.Stop();
        Assert.True(_pages.Last.Closed);
        await Look(1);
    }

    [Fact]
    public async Task One_press_and_the_booking_page_closes_the_window()
    {
        _window.Book(Job());
        OnForm();
        await Look(20);
        Assert.Equal((1, 1), (_told.Asked, _pages.Last.Clicks));
        _pages.Last.Address = new("https://airline.example/phoenix/flight-center/booking/424242");
        _pages.Last.Look = _pages.Last.Look with { Origin = 2 };
        await Look(1);
        Assert.Equal("424242", _told.Number);
        Assert.True(_pages.Last.Closed);
        Assert.Contains("vAMSYS window: page /phoenix/flight-center/booking/…", _log);
        Assert.DoesNotContain(_log, l => l.Contains("424242") || l.Contains("XEXA") || l.Contains("airline.example"));
    }

    [Fact]
    public async Task A_refused_press_is_no_click_and_is_never_asked_again()
    {
        _told.May = () => false;
        _window.Book(Job());
        OnForm();
        await Look(30);
        Assert.Equal((1, 0), (_told.Asked, _pages.Last.Clicks));
    }

    [Fact]
    public async Task A_job_stopped_while_the_press_is_recorded_gets_no_click()
    {
        _told.May = () => { _window.Stop(); return true; };
        _window.Book(Job());
        OnForm();
        await Look(20);
        Assert.Equal((1, 0), (_told.Asked, _pages.Last.Clicks));
    }

    [Theory]
    [InlineData(PageEnd.Crashed, true)]
    public void The_window_ending_is_said(PageEnd end, bool closed)
    {
        _window.Book(Job());
        _pages.Opened[0].Ended(end);
        Assert.Equal(BookingAt.Closed, _told.Steps[^1]);
        Assert.Equal(closed, _pages.Last.Closed);
    }

    [Fact]
    public void Without_a_runtime_the_flight_is_told()
    {
        _pages.Unavailable = true;
        _window.Book(Job());
        Assert.Equal(1, _told.NoWindows);
    }

    [Fact]
    public async Task A_window_stopped_while_the_permission_is_awaited_gets_no_press()
    {
        _told.Held = new();
        _window.Book(Job());
        OnForm();
        var looks = Look(20);
        while (_told.Asked == 0 && !looks.IsCompleted) await Task.Delay(10);
        _window.Stop();
        _told.Held.SetResult(true);
        await looks;
        Assert.Equal((1, 0), (_told.Asked, _pages.Last.Clicks));
        // The yes was given and nothing went to the page: that is told, or the flight would hold a press nobody made. No step is said.
        Assert.Equal([(Told.Recorded, true)], _told.NotMades);
        Assert.Equal(BookingAt.Checking, _told.Steps[^1]);
    }

    /// <summary>The page says that it did not click, and the window goes before that is told: it is told all the same.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task What_the_page_did_not_click_is_told_also_when_the_window_goes(bool goes)
    {
        _window.Book(Job());
        OnForm();
        _pages.Last.Does = false;
        // The answer is there, and the window goes before it is read.
        if (goes) _pages.Last.OnPress = () => _window.Stop();
        await Look(20);
        Assert.Equal(1, _pages.Last.Clicks);
        if (goes) Assert.Equal(((Told.Recorded, false), BookingAt.Checking), (Assert.Single(_told.NotMades), _told.Steps[^1]));
        else Assert.Equal((0, Told.Recorded, BookingAt.NotPressed), (_told.NotMades.Count, _told.Last!.NotMade, _told.Last.At));
    }

    [Fact]
    public async Task Notices_that_come_up_before_the_click_give_the_press_back_and_are_said()
    {
        _window.Book(Job());
        OnForm();
        _pages.Last.NoticesCame = true;
        for (var i = 0; i < 40 && _pages.Last.Clicks == 0; i++) await Look(1);
        Assert.Equal((BookingAt.NoticesFirst, Told.Recorded, 1), (_told.Last!.At, _told.Last.NotMade, _pages.Last.Clicks));
        Assert.DoesNotContain(BookingAt.NotPressed, _told.Steps);
    }

    [Fact]
    public async Task A_booking_still_open_stops_the_next_flight_with_no_press()
    {
        _window.Book(Job());
        OnForm();
        await Look(20);
        Assert.Equal(1, _pages.Last.Clicks);
        // Cancel this flight, then Start: another flight's job, and vAMSYS still shows the booking.
        _window.Stop();
        _window.Book(Job("f2"));
        _pages.Last.Look = _pages.Last.Look with { AdditionalBooking = true };
        await Look(20);
        Assert.Equal((BookingAt.BookingOpen, 0), (_told.Steps[^1], _pages.Last.Clicks));
    }

    private void SignedOut()
    {
        _pages.Last.Address = new("https://vamsys.io/login");
        _pages.Last.Look = _pages.Last.Look with { SignIn = true };
    }

    private void Routes(BookingLook look)
    {
        _pages.Last.Address = new("https://airline.example/phoenix/flight-center/routes");
        _pages.Last.Look = look with { SignIn = false, ListRead = true, Departures = ["XEXA"] };
    }

    [Fact]
    public async Task The_window_is_hidden_while_wayPoint_works_shown_when_asked_for_and_put_away_again()
    {
        _window.Book(Job());
        Assert.Equal(0, _pages.Last.Fronts);
        SignedOut();
        await Look(2);
        // Said in the ask; its button shows the window.
        Assert.Equal((BookingAt.SignedOut, 0), (_told.Steps[^1], _pages.Last.Fronts));
        _window.Book(Job());
        Assert.Equal((1, 1, 0), (_pages.Last.Fronts, _pages.Last.Agains, _pages.Last.Hides));
        Assert.True(_window.Front(Job().FlightId));
        Assert.Equal((2, 2), (_pages.Last.Fronts, _pages.Last.Agains));
        Routes(_pages.Last.Look with { Matches = 1 });
        await Look(14);
        Assert.Equal((2, 1), (_pages.Last.Fronts, _pages.Last.Hides));
    }

    [Fact]
    public void The_window_without_a_flight_comes_to_the_front_and_off_an_error()
    {
        Assert.False(_window.FrontByHand());
        _window.Book(Job("") with { ByHand = true });
        Assert.True(_window.FrontByHand());
        Assert.Equal((1, 2, 1), (_pages.Opened.Count, _pages.Last.Fronts, _pages.Last.Agains));
    }

    [Fact]
    public void The_window_is_in_front_from_the_start_when_the_pilot_books()
    {
        _window.Book(Job() with { ByHand = true });
        Assert.Equal(1, _pages.Last.Fronts);
        _window.Book(Job() with { ByHand = true });
        Assert.Equal((2, 0), (_pages.Last.Fronts, _pages.Last.Hides));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_the_window_ends_the_job_with_nothing_pressed_after_it(bool onForm)
    {
        _window.Book(Job());
        if (onForm) OnForm();
        await Look(1);
        _pages.Last.Request.Hidden!();
        Assert.Equal((BookingAt.Closed, true, false), (_told.Steps[^1], _pages.Last.Closed, ((IBookingHandOver)_window).Busy));
        await Look(30);
        Assert.Equal((BookingAt.Closed, 0, 0), (_told.Steps[^1], _told.Asked, _pages.Last.Clicks));
    }

    [Fact]
    public async Task Nothing_is_looked_at_or_pressed_while_wayPoint_is_locked()
    {
        _pages.MayShow = () => false;
        _window.Book(Job());
        OnForm();
        await Look(30);
        Assert.Equal((0, 0), (_pages.Last.Commands.Count, _told.Asked));
    }

    /// <summary>A look has a window of its own: hidden after "Try again", and in front to its end where the pilot asked for the page.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_look_never_goes_on_in_the_window_that_pressed(bool show)
    {
        var look = Job() with { LookOnly = true, Show = show };
        _window.Book(Job());
        OnForm();
        await Look(20);
        var pressed = _pages.Last;
        Assert.Equal(1, pressed.Clicks);
        Assert.True(_window.Front("f1"));
        Assert.False(_window.Front("f2"));
        await Look(60);
        Assert.Equal(BookingAt.CantTell, _told.Steps[^1]);
        Assert.False(_window.Front("f1"));
        _window.Book(look);
        Assert.Equal((2, true), (_pages.Opened.Count, pressed.Closed));
        // The job that ended is heard no more, and a look is not one that pressed.
        Assert.False(_window.Front("f1"));
        Routes(_pages.Last.Look with { Matches = 1 });
        await Look(30);
        Assert.Equal((true, 0, show ? 1 : 0, 0), (_told.Last!.Looked, _pages.Last.Acts, _pages.Last.Fronts, _pages.Last.Hides));
        // Its answer is as old as its page: asked for once more it looks anew.
        _window.Book(look);
        Assert.Equal((3, BookingAt.Opening), (_pages.Opened.Count, _told.Steps[^1]));
        _window.Stop();
    }

    // The pilot books.

    private void ByHand() => _window.Book(new("f1", BookingSite.For(AirlineSite.Parse("airline.example")!), BookingValues.None, false, _told) { ByHand = true });

    private void On(string path, BookingLook look)
    {
        _pages.Last.Address = new("https://airline.example/phoenix/flight-center/" + path);
        _pages.Last.Look = look;
    }

    [Fact]
    public async Task By_hand_wayPoint_only_looks_and_sees_the_booking_the_pilot_makes()
    {
        ByHand();
        var blank = _pages.Last.Look;
        Assert.Equal([BookingAt.Yours], _told.Steps);
        Routes(blank with { Matches = 1 });
        await Look(10);
        Assert.Equal(["XEXA"], _told.Airports);
        // An older booking, looked at on the way, is not this one.
        On("booking/111111", blank with { From = "XEXA", To = "XEXB" });
        await Look(5);
        Assert.Null(_told.Number);
        On("dispatch/12/34", Filled(blank) with { Callsign = "XMP12" });
        await Look(60);
        On("booking/111111", blank with { From = "XEXA", To = "XEXB" });
        await Look(2);
        Assert.Null(_told.Number);
        On("booking/222222", blank with { From = "XEXA", To = "XEXB" });
        await Look(1);
        Assert.Equal("222222", _told.Number);
        Assert.Equal((BookingAt.Booked, "XEXA to XEXB, XMP12"), (_told.Last!.At, _told.Last.Flight));
        Assert.True(_pages.Last.Closed);
        // Looks, and nothing else: no click, no typing, no other page and no question whether it may press.
        Assert.Equal(["look"], _pages.Last.Commands.Distinct());
        Assert.Equal((0, 0, 0), (_pages.Last.Acts, _pages.Last.Goes, _told.Asked));
    }

    [Fact]
    public async Task The_window_the_pilot_reads_the_notices_in_stays_and_loads_nothing()
    {
        _window.Book(Job());
        var window = _pages.Last;
        (window.Address, window.Look) = (new("https://airline.example/phoenix/notams"), window.Look with { Notices = new(true, true, 2) });
        await Look(5);
        Assert.Equal((BookingAt.NoticesFirst, 2), (_told.Last!.At, _told.Last.Notices));
        Assert.Equal("NOTAMs at vAMSYS · wayPoint", window.Called);
        // The pilot's button: the same window, and no other.
        _window.Book(Job());
        (window.Address, window.Look) = (new("https://airline.example/phoenix/notams/12"), window.Look with { Notices = null });
        await Look(600);
        Assert.Equal((false, 0, 0, 0), (window.Closed, window.Goes, window.Hides, window.Acts));
        Assert.Same(window, _pages.Last);
        Assert.DoesNotContain(BookingAt.SignedOut, _told.Steps);
    }

    [Fact]
    public async Task By_hand_a_sign_in_and_a_robot_check_are_the_pilots()
    {
        ByHand();
        var blank = _pages.Last.Look;
        SignedOut();
        await Look(2);
        Assert.Equal(BookingAt.SignedOut, _told.Steps[^1]);
        Routes(blank with { Robot = true });
        await Look(10);
        Assert.Equal(BookingAt.RobotCheck, _told.Steps[^1]);
        Routes(blank with { Notices = new(true, false, 2) });
        await Look(1);
        Assert.Equal((BookingAt.NoticesFirst, 2), (_told.Last!.At, _told.Last.Notices));
        Assert.NotNull(_pages.Last.Called);
        Routes(blank);
        await Look(1);
        Assert.Equal((BookingAt.Yours, null), (_told.Steps[^1], _pages.Last.Called));
        _pages.Last.Request.Hidden!();
        Assert.Equal(BookingAt.Closed, _told.Steps[^1]);
        Assert.Equal((0, 0), (_pages.Last.Acts, _pages.Last.Goes));
    }

    [Fact]
    public async Task The_airport_is_read_only_where_the_list_names_one()
    {
        ByHand();
        Routes(_pages.Last.Look with { });
        foreach (var departures in new string[][] { [], ["XEXA", "XEXB"], ["Example Bay"], ["12AB"] })
        {
            _pages.Last.Look = _pages.Last.Look with { Departures = [.. departures] };
            await Look(1);
        }
        Assert.Empty(_told.Airports);
        _pages.Last.Look = _pages.Last.Look with { Departures = ["XEXC"] };
        await Look(2);
        Assert.Equal(["XEXC"], _told.Airports);
    }

    [Fact]
    public async Task What_a_look_says_about_the_session_is_told_once_per_change_and_before_the_step()
    {
        List<string> said = [];
        var window = new BookingWindow(_pages, _clock, VamsysPages.At, session: (_, s) => said.Add($"{s} after {_told.Steps.Count}"));
        window.Book(Job());
        var steps = _told.Steps.Count;
        SignedOut();
        await window.LookAsync();
        await window.LookAsync();
        Assert.Equal([$"SignedOut after {steps}"], said);
        Routes(_pages.Last.Look with { Matches = 1 });
        await window.LookAsync();
        Assert.Equal(2, said.Count);
        Assert.StartsWith("SignedIn", said[^1]);
        window.Stop();
    }
}
